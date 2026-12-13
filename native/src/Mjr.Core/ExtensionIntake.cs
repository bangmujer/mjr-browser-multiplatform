using System.Text.Json;
using System.Text.Json.Serialization;

namespace Mjr.Core;

/// <summary>
/// Konteks request per-job dari ekstensi browser (bagian intake, aditif).
/// Dibawa secara transient di <see cref="DownloadJob.RequestContext"/> dan
/// TIDAK pernah diserialisasi ke file antrean (cookie/post body tidak
/// tersimpan di disk oleh antrean). Referrer/user-agent juga dicerminkan
/// ke field <see cref="DownloadJob.Referrer"/>/<see cref="DownloadJob.UserAgent"/>.
/// </summary>
public sealed class ExtensionRequestContext
{
    public string? Referrer { get; set; }
    public string? UserAgent { get; set; }

    /// <summary>Nilai mentah header Cookie ("a=1; b=2"). Bukan secret di kode — nilai runtime per-job.</summary>
    public string? Cookies { get; set; }

    /// <summary>Header tambahan per-job (nama -&gt; nilai). "Cookie" di sini mengalahkan <see cref="Cookies"/>.</summary>
    public Dictionary<string, string> Headers { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Body POST mentah, atau null bila job ini GET. Hanya dipakai jalur single-connection (tanpa resume/Range).</summary>
    public byte[]? PostBody { get; set; }

    public bool HasPostBody => PostBody != null;
}

/// <summary>
/// Skema JSON job yang DITULIS host (Mjr.NativeHost JobQueue.ExtensionJob).
/// Field-fieldnya berbeda dari <see cref="ExtensionJobRequest"/> (host memakai
/// <c>userAgent</c>/<c>mime</c>/<c>post</c>/<c>postType</c> dan membungkus
/// jenis job di <c>kind</c>); <see cref="ExtensionIntake"/> menerjemahkan
/// skema ini ke <see cref="ExtensionJobRequest"/> sebelum enqueue.
/// Field <c>cookies</c> dipetakan bila host mengirimnya (host v1 tidak
/// mengirim cookie — lihat keputusan handoff cookie).
/// </summary>
internal sealed class HostJobJson
{
    [JsonPropertyName("kind")]
    public string? Kind { get; set; }

    [JsonPropertyName("url")]
    public string? Url { get; set; }

    [JsonPropertyName("finalUrl")]
    public string? FinalUrl { get; set; }

    [JsonPropertyName("filename")]
    public string? Filename { get; set; }

    [JsonPropertyName("referrer")]
    public string? Referrer { get; set; }

    [JsonPropertyName("fetchedReferer")]
    public string? FetchedReferer { get; set; }

    [JsonPropertyName("size")]
    public long? Size { get; set; }

    [JsonPropertyName("mime")]
    public string? Mime { get; set; }

    [JsonPropertyName("post")]
    public string? Post { get; set; }

    [JsonPropertyName("postType")]
    public string? PostType { get; set; }

    [JsonPropertyName("userAgent")]
    public string? UserAgent { get; set; }

    [JsonPropertyName("cookies")]
    public string? Cookies { get; set; }

    [JsonPropertyName("browser")]
    public string? Browser { get; set; }

    [JsonPropertyName("src")]
    public string? Src { get; set; }

    [JsonPropertyName("direct")]
    public bool Direct { get; set; }
}

/// <summary>
/// Satu job unduhan dari host ekstensi browser (native messaging host,
/// bagian 1). Kontrak JSON INTERNAL intake ini dipenuhi lewat terjemahan
/// dari skema host (<see cref="HostJobJson"/>) di
/// <see cref="ExtensionIntake.TryParseJson"/> — nama field di bawah ini
/// adalah nama kontrak intake, BUKAN nama field mentah file job:
/// <code>
/// { "url": "...", "referrer": "...", "cookies": "a=1; b=2",
///   "user-agent": "...", "filename": "video.mp4", "size": 123,
///   "type": "mp4", "post_body": "...", "post_body_base64": "...",
///   "headers": { "X-Foo": "bar" }, "browser": "Google Chrome" }
/// </code>
/// <c>type</c> boleh ekstensi ("mp4") atau MIME ("video/mp4"); ekstensi
/// dari <c>filename</c> menang atas <c>type</c>. <c>post_body</c> adalah
/// string mentah; <c>post_body_base64</c> (bila ada) menang atasnya.
/// <c>size</c> negatif dibaca sebagai 0 (ukuran tidak diketahui).
/// </summary>
public sealed class ExtensionJobRequest
{
    [JsonPropertyName("url")]
    public string? Url { get; set; }

    [JsonPropertyName("referrer")]
    public string? Referrer { get; set; }

    [JsonPropertyName("cookies")]
    public string? Cookies { get; set; }

    [JsonPropertyName("user-agent")]
    public string? UserAgent { get; set; }

    [JsonPropertyName("filename")]
    public string? Filename { get; set; }

    [JsonPropertyName("size")]
    public long Size { get; set; }

    [JsonPropertyName("type")]
    public string? Type { get; set; }

    [JsonPropertyName("post_body")]
    public string? PostBody { get; set; }

    [JsonPropertyName("post_body_base64")]
    public string? PostBodyBase64 { get; set; }

    [JsonPropertyName("headers")]
    public Dictionary<string, string>? Headers { get; set; }

    /// <summary>Nama browser pengirim (mis. "Google Chrome"), hanya untuk log/aturan capture; boleh kosong.</summary>
    [JsonPropertyName("browser")]
    public string? Browser { get; set; }

    /// <summary>Body POST yang sudah di-decode; diisi <see cref="ExtensionIntake.TryParseJson"/>.</summary>
    [JsonIgnore]
    public byte[]? PostBodyBytes { get; private set; }

    internal bool ResolvePostBody(out string? error)
    {
        error = null;
        PostBodyBytes = null;
        try
        {
            if (!string.IsNullOrEmpty(PostBodyBase64))
                PostBodyBytes = Convert.FromBase64String(PostBodyBase64.Trim());
            else if (PostBody != null)
                PostBodyBytes = System.Text.Encoding.UTF8.GetBytes(PostBody);
        }
        catch (Exception ex)
        {
            error = "post_body_base64 tidak valid: " + ex.Message;
            return false;
        }
        return true;
    }
}

/// <summary>Hasil intake satu job: diterima (dengan Id job antrean) atau ditolak dengan alasan. Tidak pernah melempar untuk job invalid.</summary>
public sealed record ExtensionIntakeResult(bool Accepted, string? JobId, string? Reason)
{
    public static ExtensionIntakeResult Ok(string jobId) => new(true, jobId, null);
    public static ExtensionIntakeResult Rejected(string reason) => new(false, null, reason);
}

/// <summary>
/// Lokasi folder antrean file-job ekstensi (ditulis host bagian 1, dibaca
/// <see cref="Mjr.Windows.ExtensionJobWatcher"/> di Mjr.Windows).
/// Windows: %LocalAppData%\MJR Browser\extension-jobs\ (sesuai tugas).
/// Linux: ~/.config/MJR Browser/extension-jobs/ (provisional — host Linux
/// bagian 1 harus memakai path yang sama; lihat laporan bagian 3).
/// </summary>
public static class ExtensionJobPaths
{
    public static string QueueFolder
    {
        get
        {
            if (OperatingSystem.IsWindows())
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "MJR Browser", "extension-jobs");
            return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                ".config", "MJR Browser", "extension-jobs");
        }
    }

    public static string DoneFolder => Path.Combine(QueueFolder, "done");
    public static string FailedFolder => Path.Combine(QueueFolder, "failed");

    /// <summary>Buat folder antrean + done + failed (best effort). False bila gagal.</summary>
    public static bool EnsureFolders()
    {
        try
        {
            Directory.CreateDirectory(QueueFolder);
            Directory.CreateDirectory(DoneFolder);
            Directory.CreateDirectory(FailedFolder);
            return true;
        }
        catch
        {
            return false;
        }
    }
}

/// <summary>
/// Intake job ekstensi (bagian 3a, aditif): parse + validasi job JSON dari
/// host, teruskan ke <see cref="DownloadManager"/> yang sudah ada lewat
/// overload BARU <see cref="DownloadManager.EnqueueWithRequestContext"/>.
/// Overload/signature <see cref="DownloadManager.Enqueue"/> yang lama tidak
/// diubah. Job dengan url kosong/invalid ditolak aman (log + status,
/// bukan crash). Aturan capture TIDAK diterapkan di sini — host (bagian 1)
/// yang menerapkannya lewat <see cref="CaptureRules"/> sebelum menulis
/// file job; intake mempercayai file job lokal dari host yang terdaftar.
/// </summary>
public static class ExtensionIntake
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
    };

    private static readonly Dictionary<string, string> MimeToExt = new(StringComparer.OrdinalIgnoreCase)
    {
        ["video/mp4"] = "mp4",
        ["video/webm"] = "webm",
        ["video/x-matroska"] = "mkv",
        ["audio/mpeg"] = "mp3",
        ["audio/mp4"] = "m4a",
        ["audio/x-m4a"] = "m4a",
        ["audio/webm"] = "webm",
        ["audio/ogg"] = "ogg",
        ["audio/flac"] = "flac",
        ["image/jpeg"] = "jpg",
        ["image/png"] = "png",
        ["image/gif"] = "gif",
        ["image/webp"] = "webp",
        ["application/pdf"] = "pdf",
        ["application/zip"] = "zip",
        ["application/x-7z-compressed"] = "7z",
        ["application/x-rar-compressed"] = "rar",
        ["application/x-bittorrent"] = "torrent",
        ["application/octet-stream"] = "bin",
        ["text/plain"] = "txt",
    };

    /// <summary>Parse JSON job; false + error bila JSON rusak atau body base64 invalid. Tidak melempar.</summary>
    public static bool TryParseJson(string json, out ExtensionJobRequest? request, out string? error)
    {
        request = null;
        error = null;
        try
        {
            // File job host selalu membawa "kind": terjemahkan dulu dari
            // skema host (HostJobJson). Tanpa cabang ini, field userAgent/
            // mime/post host diam-diam hilang karena nama field-nya beda.
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind == JsonValueKind.Object
                && doc.RootElement.TryGetProperty("kind", out _))
            {
                var host = JsonSerializer.Deserialize<HostJobJson>(json, JsonOptions);
                if (host == null)
                {
                    error = "JSON job kosong.";
                    return false;
                }
                request = MapHostJob(host, out error);
                if (request == null) return false;
                if (!request.ResolvePostBody(out error)) return false;
                return true;
            }

            request = JsonSerializer.Deserialize<ExtensionJobRequest>(json, JsonOptions);
        }
        catch (Exception ex)
        {
            error = "JSON job tidak bisa diparse: " + ex.Message;
            return false;
        }
        if (request == null)
        {
            error = "JSON job kosong.";
            return false;
        }
        if (!request.ResolvePostBody(out error)) return false;
        return true;
    }

    /// <summary>
    /// Terjemahkan skema host ke kontrak intake. Hanya kind download dan
    /// video-langsung (src + direct) yang bisa masuk antrean unduhan;
    /// kind links/menu dan video HLS/DASH (pilih kualitas) ditolak dengan
    /// alasan — host v1 harus menolaknya juga sebelum menulis file job,
    /// supaya unduhan tidak hilang/dimasukkan sebagai URL halaman.
    /// </summary>
    internal static ExtensionJobRequest? MapHostJob(HostJobJson host, out string? error)
    {
        error = null;
        var kind = (host.Kind ?? "").Trim().ToLowerInvariant();
        if (kind == "links" || kind == "menu")
        {
            error = "kind '" + kind + "' belum didukung intake v1.";
            return null;
        }
        if (kind == "video")
        {
            if (!host.Direct || string.IsNullOrWhiteSpace(host.Src))
            {
                error = "video HLS/DASH (pilih kualitas) belum didukung intake v1.";
                return null;
            }
            var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (!string.IsNullOrWhiteSpace(host.PostType))
                headers["Content-Type"] = host.PostType;
            return new ExtensionJobRequest
            {
                Url = host.Src!.Trim(),
                Referrer = string.IsNullOrWhiteSpace(host.FetchedReferer) ? host.Referrer : host.FetchedReferer,
                Cookies = host.Cookies,
                UserAgent = host.UserAgent,
                Filename = null,
                Size = host.Size ?? 0,
                Type = host.Mime,
                PostBody = host.Post,
                Headers = headers.Count == 0 ? null : headers,
                Browser = host.Browser,
            };
        }
        if (kind != "" && kind != "download")
        {
            error = "kind '" + kind + "' tidak dikenal.";
            return null;
        }
        var downloadHeaders = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (host.Post != null && !string.IsNullOrWhiteSpace(host.PostType))
            downloadHeaders["Content-Type"] = host.PostType;
        return new ExtensionJobRequest
        {
            Url = string.IsNullOrWhiteSpace(host.FinalUrl) ? host.Url : host.FinalUrl,
            Referrer = host.Referrer,
            Cookies = host.Cookies,
            UserAgent = host.UserAgent,
            Filename = host.Filename,
            Size = host.Size ?? 0,
            Type = host.Mime,
            PostBody = host.Post,
            Headers = downloadHeaders.Count == 0 ? null : downloadHeaders,
            Browser = host.Browser,
        };
    }

    /// <summary>Validasi + enqueue dari teks JSON. Job invalid ditolak dengan alasan, tanpa exception ke pemanggil.</summary>
    public static ExtensionIntakeResult EnqueueJson(DownloadManager manager, string json)
    {
        if (!TryParseJson(json, out var request, out var error) || request == null)
            return ExtensionIntakeResult.Rejected(error ?? "JSON job tidak valid.");
        return Enqueue(manager, request);
    }

    /// <summary>Validasi + enqueue satu job ter-parse. Url wajib absolut http/https; header dengan CR/LF ditolak (injeksi header).</summary>
    public static ExtensionIntakeResult Enqueue(DownloadManager manager, ExtensionJobRequest request)
    {
        var (ok, reason) = Validate(request);
        if (!ok) return ExtensionIntakeResult.Rejected(reason!);

        var url = request.Url!.Trim();
        var filename = DeriveFilename(request, url);
        var ext = DeriveExtension(request, filename);
        var title = string.IsNullOrEmpty(filename) ? "file" : filename;
        var size = request.Size < 0 ? 0 : request.Size;

        var context = new ExtensionRequestContext
        {
            Referrer = string.IsNullOrWhiteSpace(request.Referrer) ? null : request.Referrer.Trim(),
            UserAgent = string.IsNullOrWhiteSpace(request.UserAgent) ? null : request.UserAgent.Trim(),
            Cookies = string.IsNullOrWhiteSpace(request.Cookies) ? null : request.Cookies,
            PostBody = request.PostBodyBytes,
        };
        if (request.Headers != null)
        {
            foreach (var (k, v) in request.Headers)
            {
                if (string.IsNullOrWhiteSpace(k)) continue;
                context.Headers[k.Trim()] = v ?? "";
            }
        }

        DownloadJob job;
        try
        {
            job = manager.EnqueueWithRequestContext(
                title, url, ext, size, "Ekstensi Browser", "", context);
        }
        catch (Exception ex)
        {
            MjrDebug.Log("ExtensionIntake: enqueue gagal (" + ex.Message + ")");
            return ExtensionIntakeResult.Rejected("Gagal masuk antrean: " + ex.Message);
        }
        MjrDebug.Log("ExtensionIntake: diterima job " + job.Id + " url=" + SafeLogUrl(url));
        return ExtensionIntakeResult.Ok(job.Id);
    }

    private static (bool Ok, string? Reason) Validate(ExtensionJobRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Url))
            return (false, "url kosong.");
        var url = request.Url.Trim();
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            return (false, "url bukan http/https absolut.");
        foreach (var value in new[] { request.Referrer, request.UserAgent, request.Cookies })
        {
            if (value != null && (value.Contains('\r') || value.Contains('\n')))
                return (false, "header job mengandung CR/LF.");
        }
        if (request.Headers != null)
        {
            foreach (var (k, v) in request.Headers)
            {
                if (k.Contains('\r') || k.Contains('\n') || (v != null && (v.Contains('\r') || v.Contains('\n'))))
                    return (false, "header job mengandung CR/LF.");
            }
        }
        if (!string.IsNullOrWhiteSpace(request.Referrer)
            && !Uri.TryCreate(request.Referrer.Trim(), UriKind.Absolute, out _))
            return (false, "referrer bukan URL absolut.");
        return (true, null);
    }

    /// <summary>Nama file: filename (disanitasi) atau segmen terakhir path URL, atau "file".</summary>
    public static string DeriveFilename(ExtensionJobRequest request, string url)
    {
        if (!string.IsNullOrWhiteSpace(request.Filename))
            return DownloadPaths.SanitizeName(request.Filename.Trim());
        try
        {
            var uri = new Uri(url);
            var last = uri.AbsolutePath.TrimEnd('/').Split('/').LastOrDefault() ?? "";
            last = Uri.UnescapeDataString(last);
            if (!string.IsNullOrWhiteSpace(last)) return DownloadPaths.SanitizeName(last);
        }
        catch { }
        return "file";
    }

    /// <summary>Ekstensi (tanpa titik): dari filename dulu, lalu field type (ekstensi mentah atau MIME).</summary>
    public static string DeriveExtension(ExtensionJobRequest request, string filename)
    {
        var fromName = Path.GetExtension(filename);
        if (!string.IsNullOrEmpty(fromName) && fromName.Length > 1)
            return fromName[1..].ToLowerInvariant();
        var type = request.Type?.Trim();
        if (string.IsNullOrEmpty(type)) return "";
        if (type.Contains('/'))
            return MimeToExt.TryGetValue(type.Split(';')[0].Trim(), out var ext) ? ext : "";
        return type.TrimStart('.').ToLowerInvariant();
    }

    /// <summary>URL untuk log: hanya skema + host + path, tanpa query (query bisa berisi token).</summary>
    internal static string SafeLogUrl(string url)
    {
        try
        {
            var uri = new Uri(url);
            return uri.Scheme + "://" + uri.Host + uri.AbsolutePath;
        }
        catch
        {
            return "(url tidak valid)";
        }
    }
}
