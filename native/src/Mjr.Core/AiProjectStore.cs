using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;

namespace Mjr.Core;

/// <summary>
/// Satu proyek AI (port AIChatProject iOS, AIChatSessions.swift:70):
/// pengelompok sesi chat ala ChatGPT. Sesi tanpa proyek tampil di
/// "Tanpa proyek". Menghapus proyek hanya melepas pengelompokan —
/// sesinya tetap hidup (aturan iOS).
/// </summary>
public sealed class AiProject
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "Proyek";
    public DateTime CreatedAt { get; set; } = DateTime.Now;

    public JsonObject ToJson() => new()
    {
        ["id"] = Id,
        ["name"] = Name,
        ["createdAt"] = CreatedAt.ToString("o"),
    };

    public static AiProject FromJson(JsonObject j) => new()
    {
        Id = j["id"]?.GetValue<string>() ?? "",
        Name = j["name"]?.GetValue<string>() ?? "Proyek",
        CreatedAt = DateTime.TryParse(j["createdAt"]?.GetValue<string>(), out var d) ? d : DateTime.Now,
    };
}

/// <summary>
/// Penyimpanan proyek AI + pemetaan sesi→proyek
/// (mjr_ai_projects.json di folder data aplikasi).
///
/// Kenapa file terpisah, bukan field di AiSession: AiSession/
/// AiSessionStore yang sudah ada tidak disentuh sama sekali, jadi
/// file sesi lama tetap terbaca apa adanya dan fitur ini bisa
/// dicabut tanpa migrasi. Pemetaan yang menunjuk sesi/proyek yang
/// sudah tidak ada dibersihkan saat Load berikutnya (Prune).
/// </summary>
public sealed class AiProjectStore
{
    private static string StorePath => Path.Combine(DownloadPaths.AppDataFolder, "mjr_ai_projects.json");

    public List<AiProject> Projects { get; private set; } = new();

    /// <summary>sessionId → projectId. Sesi yang tidak ada di sini = tanpa proyek.</summary>
    private readonly Dictionary<string, string> _sessionProject = new();

    public static AiProjectStore Load()
    {
        var store = new AiProjectStore();
        try
        {
            if (!File.Exists(StorePath)) return store;
            var root = JsonNode.Parse(File.ReadAllText(StorePath)) as JsonObject;
            if (root == null) return store;
            if (root["projects"] is JsonArray arr)
            {
                foreach (var n in arr)
                {
                    if (n is JsonObject o)
                    {
                        var p = AiProject.FromJson(o);
                        if (!string.IsNullOrEmpty(p.Id)) store.Projects.Add(p);
                    }
                }
            }
            if (root["sessionProject"] is JsonObject map)
            {
                foreach (var (sessionId, node) in map)
                {
                    var projectId = node?.GetValue<string>();
                    if (!string.IsNullOrEmpty(projectId)
                        && store.Projects.Any(p => p.Id == projectId))
                    {
                        store._sessionProject[sessionId] = projectId;
                    }
                }
            }
        }
        catch
        {
            // File rusak = mulai dari kosong, sesi chat tidak ikut hilang
            // (file sesi terpisah). Sama seperti AiSessionStore.Load.
            return new AiProjectStore();
        }
        return store;
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(DownloadPaths.AppDataFolder);
            var projects = new JsonArray();
            foreach (var p in Projects) projects.Add(p.ToJson());
            var map = new JsonObject();
            foreach (var (sessionId, projectId) in _sessionProject) map[sessionId] = projectId;
            var root = new JsonObject
            {
                ["projects"] = projects,
                ["sessionProject"] = map,
            };
            File.WriteAllText(StorePath, root.ToJsonString());
        }
        catch { }
    }

    public AiProject CreateProject(string name)
    {
        var p = new AiProject
        {
            Id = Guid.NewGuid().ToString("N"),
            Name = string.IsNullOrWhiteSpace(name) ? "Proyek baru" : name.Trim(),
            CreatedAt = DateTime.Now,
        };
        Projects.Add(p);
        Save();
        return p;
    }

    public void RenameProject(string projectId, string name)
    {
        var p = Projects.FirstOrDefault(x => x.Id == projectId);
        if (p == null || string.IsNullOrWhiteSpace(name)) return;
        p.Name = name.Trim();
        Save();
    }

    /// <summary>Hapus proyek; sesi di dalamnya jadi tanpa proyek (tidak ikut terhapus).</summary>
    public void DeleteProject(string projectId)
    {
        Projects.RemoveAll(p => p.Id == projectId);
        foreach (var sessionId in _sessionProject
                     .Where(kv => kv.Value == projectId).Select(kv => kv.Key).ToList())
        {
            _sessionProject.Remove(sessionId);
        }
        Save();
    }

    /// <summary>Proyek sesi ini, atau null bila tanpa proyek.</summary>
    public string? ProjectIdFor(string sessionId) =>
        _sessionProject.TryGetValue(sessionId, out var id) ? id : null;

    /// <summary>Pindah sesi ke proyek (projectId null/kosong = tanpa proyek).</summary>
    public void SetSessionProject(string sessionId, string? projectId)
    {
        if (string.IsNullOrEmpty(sessionId)) return;
        if (string.IsNullOrEmpty(projectId) || Projects.All(p => p.Id != projectId))
            _sessionProject.Remove(sessionId);
        else
            _sessionProject[sessionId] = projectId;
        Save();
    }

    /// <summary>
    /// Sesi dalam satu kelompok, terbaru dulu (port sessions(in:) iOS).
    /// projectId null = sesi tanpa proyek.
    /// </summary>
    public List<AiSession> SessionsIn(string? projectId, IEnumerable<AiSession> sessions) =>
        sessions
            .Where(s => ProjectIdFor(s.Id) == projectId)
            .OrderByDescending(s => s.UpdatedAt)
            .ToList();

    public int SessionCount(string? projectId, IEnumerable<AiSession> sessions) =>
        sessions.Count(s => ProjectIdFor(s.Id) == projectId);

    /// <summary>Buang pemetaan untuk sesi yang sudah tidak ada lagi.</summary>
    public void Prune(IEnumerable<string> existingSessionIds)
    {
        var keep = new HashSet<string>(existingSessionIds);
        var stale = _sessionProject.Keys.Where(id => !keep.Contains(id)).ToList();
        if (stale.Count == 0) return;
        foreach (var id in stale) _sessionProject.Remove(id);
        Save();
    }
}

/// <summary>
/// Buat gambar lewat endpoint OpenAI-compatible
/// POST {base}/images/generations (port AIClient.generateImage iOS,
/// BrowserAI.swift:866 — di iOS hanya provider ChatGPT; di sini
/// semua provider bentuk-OpenAI memakai base URL + kunci yang sudah
/// dikonfigurasi user, jadi gateway Custom yang mendukung Images
/// API juga jalan). Gemini/Claude memakai API aslinya yang tidak
/// punya endpoint ini → ditolak dengan pesan jelas, bukan diam-diam
/// diarahkan ke OpenAI.
/// </summary>
public static class AiImageClient
{
    /// <summary>Katalog model gambar (disalin dari katalog iOS, diverifikasi 2026-11-24 di iOS).</summary>
    public static readonly IReadOnlyList<AiCatalogModel> ImageModels = new[]
    {
        new AiCatalogModel("gpt-image-2.6-sunburst", "GPT Image 2.6 Sunburst"),
        new AiCatalogModel("gpt-image-2.6-flare", "GPT Image 2.6 Flare"),
        new AiCatalogModel("gpt-image-2.5-sunburst", "GPT Image 2.5 Sunburst"),
        new AiCatalogModel("gpt-image-2.5-flare", "GPT Image 2.5 Flare"),
    };

    public static readonly string[] Sizes = { "1024x1024", "1536x1024", "1024x1536" };

    /// <summary>True bila provider aktif bisa memakai endpoint Images API.</summary>
    public static bool IsSupported(AiSettings settings) => settings.Provider.IsOpenAiShape;

    /// <summary>
    /// Hasilkan satu gambar (byte PNG/JPEG apa adanya dari provider).
    /// Gagal = InvalidOperationException berbahasa Indonesia yang
    /// siap ditampilkan (kunci kosong, provider tidak mendukung,
    /// HTTP error + cuplikan badan, respons tanpa gambar).
    /// </summary>
    public static async Task<byte[]> GenerateAsync(
        AiSettings settings,
        string prompt,
        string model,
        string size,
        CancellationToken token = default)
    {
        var provider = settings.Provider;
        if (!provider.IsOpenAiShape)
        {
            throw new InvalidOperationException(
                $"Buat gambar hanya didukung provider bentuk OpenAI (ChatGPT/Custom/Balitech/Meta API). "
                + $"Provider {provider.DisplayName} tidak punya endpoint /images/generations. "
                + "Ganti provider di tab AI → Pengaturan.");
        }
        if (string.IsNullOrEmpty(settings.ApiKey))
        {
            throw new InvalidOperationException(
                $"Kunci API {provider.DisplayName} belum diisi. Buka tab AI → Pengaturan, lalu isi kunci API Anda.");
        }
        if (string.IsNullOrWhiteSpace(prompt))
            throw new InvalidOperationException("Prompt gambar masih kosong.");
        if (string.IsNullOrWhiteSpace(model))
            throw new InvalidOperationException("Model gambar belum dipilih.");

        MjrProxyHttp.EnsureHttpClientSupported();
        var baseUrl = settings.BaseUrlFor(provider).TrimEnd('/');
        var body = new JsonObject
        {
            ["model"] = model.Trim(),
            ["prompt"] = prompt.Trim(),
            ["size"] = string.IsNullOrWhiteSpace(size) ? Sizes[0] : size,
            ["n"] = 1,
            ["response_format"] = "b64_json",
        };
        using var http = MjrProxyHttp.CreateClient(TimeSpan.FromSeconds(180));
        using var req = new HttpRequestMessage(HttpMethod.Post, baseUrl + "/images/generations")
        {
            Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json"),
        };
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", settings.ApiKey);
        using var res = await http.SendAsync(req, token);
        var text = await res.Content.ReadAsStringAsync(token);
        if (!res.IsSuccessStatusCode)
        {
            var hint = (int)res.StatusCode is 404 or 405
                ? " Endpoint ini tampaknya tidak mendukung /images/generations."
                : "";
            throw new InvalidOperationException(
                $"Buat gambar error ({(int)res.StatusCode}) dari {provider.DisplayName}: "
                + text[..Math.Min(300, text.Length)] + hint);
        }
        JsonObject? data;
        try { data = JsonNode.Parse(text) as JsonObject; }
        catch { data = null; }
        var first = (data?["data"] as JsonArray)?.FirstOrDefault() as JsonObject;
        var b64 = first?["b64_json"]?.GetValue<string>();
        if (!string.IsNullOrEmpty(b64))
        {
            try { return Convert.FromBase64String(b64); }
            catch
            {
                throw new InvalidOperationException(
                    $"{provider.DisplayName} mengembalikan gambar yang tidak bisa dibaca (base64 rusak).");
            }
        }
        // Sebagian gateway mengabaikan response_format dan memberi URL.
        var url = first?["url"]?.GetValue<string>();
        if (!string.IsNullOrEmpty(url)
            && Uri.TryCreate(url, UriKind.Absolute, out var uri)
            && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp))
        {
            return await http.GetByteArrayAsync(uri, token);
        }
        throw new InvalidOperationException(
            $"{provider.DisplayName} tidak mengembalikan gambar.");
    }
}
