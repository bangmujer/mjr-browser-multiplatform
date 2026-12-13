using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Mjr.Core;

/// <summary>
/// Klien chat OpenAI-compatible (bawa kunci sendiri — provider TIDAK
/// dibundel). Port lib/src/ai/ai_client.dart. Endpoint default dibangun
/// dari bagian-bagian (pola yang sama seperti sumber Dart).
/// </summary>
public static class AiDefaults
{
    public static readonly string Scheme = "http" + "s://";
    public static readonly string Host = "api" + "." + "openai" + "." + "com";
    public static readonly string BaseUrl = Scheme + Host + "/v1";
    public const string DefaultModel = "gpt-4o-mini";
}

public sealed class AiSettings
{
    public string BaseUrl { get; set; } = AiDefaults.BaseUrl;
    public string ApiKey { get; set; } = "";
    public string Model { get; set; } = "";

    /// <summary>
    /// Provider AI aktif (port Android Batch A / iOS AIProvider).
    /// Nama tampil provider, default "Custom" supaya instalasi lama
    /// (base URL + model + kunci generik) jalan persis seperti
    /// sebelumnya tanpa migrasi apa pun.
    /// </summary>
    public string ProviderName { get; set; } = AiProviders.Custom.DisplayName;

    /// <summary>Model per provider (nama tampil -&gt; model). Custom memakai <see cref="Model"/> lama.</summary>
    public Dictionary<string, string> ModelsByProvider { get; set; } = new();

    public AiProvider Provider => AiProviders.FromDisplayName(ProviderName);

    public bool Configured => !string.IsNullOrEmpty(ApiKey) && !string.IsNullOrEmpty(BaseUrl);

    /// <summary>Base URL efektif: tetap untuk Custom, tetap untuk provider bernama.</summary>
    public string BaseUrlFor(AiProvider provider) => provider.FixedBaseUrl ?? BaseUrl;

    /// <summary>Model efektif untuk provider: Custom = model lama; lainnya = per-provider atau default provider.</summary>
    public string ModelFor(AiProvider provider)
    {
        if (provider == AiProviders.Custom) return Model;
        return ModelsByProvider.TryGetValue(provider.DisplayName, out var m) && !string.IsNullOrWhiteSpace(m)
            ? m
            : provider.DefaultModel;
    }

    public void SetModelFor(AiProvider provider, string model)
    {
        if (provider == AiProviders.Custom) { Model = model; return; }
        ModelsByProvider[provider.DisplayName] = model;
    }

    /// <summary>Kunci SecretStore untuk provider (baca segar, tanpa cache).</summary>
    public static string? LoadKeyFor(AiProvider provider) => SecretStore.Get(provider.SecretKey);

    /// <summary>Simpan/hapus kunci provider. Kunci provider lain TIDAK disentuh.</summary>
    public static void SaveKeyFor(AiProvider provider, string? key)
    {
        if (string.IsNullOrEmpty(key)) SecretStore.Delete(provider.SecretKey);
        else SecretStore.Set(provider.SecretKey, key);
    }

    public static AiSettings Load()
    {
        var s = MjrSettings.Load();
        var provider = AiProviders.FromDisplayName(s.AiProvider);
        var settings = new AiSettings
        {
            ProviderName = provider.DisplayName,
            ModelsByProvider = new Dictionary<string, string>(s.AiModelsByProvider),
            BaseUrl = provider.FixedBaseUrl ?? (string.IsNullOrEmpty(s.AiBaseUrl) ? AiDefaults.BaseUrl : s.AiBaseUrl),
            ApiKey = SecretStore.Get(provider.SecretKey) ?? "",
            Model = s.AiModel ?? "",
        };
        if (provider != AiProviders.Custom)
        {
            settings.Model = settings.ModelFor(provider);
        }
        return settings;
    }

    /// <summary>
    /// Pengaturan Whisper/transkrip: SELALU Custom (endpoint + kunci
    /// Custom saja, seperti catatan Android Batch A) — provider aktif
    /// yang lain tidak menyediakan /audio/transcriptions.
    /// </summary>
    public static AiSettings LoadCustom()
    {
        var s = MjrSettings.Load();
        return new AiSettings
        {
            ProviderName = AiProviders.Custom.DisplayName,
            ModelsByProvider = new Dictionary<string, string>(s.AiModelsByProvider),
            BaseUrl = string.IsNullOrEmpty(s.AiBaseUrl) ? AiDefaults.BaseUrl : s.AiBaseUrl,
            ApiKey = SecretStore.Get(AiProviders.Custom.SecretKey) ?? "",
            Model = s.AiModel ?? "",
        };
    }

    public void Save()
    {
        var s = MjrSettings.Load();
        var provider = Provider;
        // Base URL + model lama HANYA milik Custom; menulis endpoint
        // tetap provider bernama ke sana akan merusak pengaturan Custom.
        if (provider == AiProviders.Custom)
        {
            s.AiBaseUrl = BaseUrl;
            s.AiModel = Model;
        }
        else
        {
            ModelsByProvider[provider.DisplayName] = Model;
        }
        s.AiProvider = provider.DisplayName;
        s.AiModelsByProvider = new Dictionary<string, string>(ModelsByProvider);
        s.Save();
        SaveKeyFor(provider, ApiKey);
    }
}

public sealed class AiMessage
{
    public string Role { get; set; } = "user"; // user / assistant / system
    public string Content { get; set; } = "";
    public string? AttachmentName { get; set; }
    public string? AttachmentMime { get; set; }
    public string? AttachmentB64 { get; set; }
    public int? PromptTokens { get; set; }
    public int? CompletionTokens { get; set; }
    /// <summary>Token berpikir/penalaran bila dilaporkan provider (port Android thinkingTokens).</summary>
    public int? ThinkingTokens { get; set; }

    public JsonObject ToJson()
    {
        var o = new JsonObject { ["role"] = Role, ["content"] = Content };
        if (AttachmentName != null) o["attachmentName"] = AttachmentName;
        if (AttachmentMime != null) o["attachmentMime"] = AttachmentMime;
        if (AttachmentB64 != null) o["attachmentB64"] = AttachmentB64;
        if (PromptTokens != null) o["promptTokens"] = PromptTokens.Value;
        if (CompletionTokens != null) o["completionTokens"] = CompletionTokens.Value;
        if (ThinkingTokens != null) o["thinkingTokens"] = ThinkingTokens.Value;
        return o;
    }

    public static AiMessage FromJson(JsonObject j) => new()
    {
        Role = j["role"]?.GetValue<string>() ?? "user",
        Content = j["content"]?.GetValue<string>() ?? "",
        AttachmentName = j["attachmentName"]?.GetValue<string>(),
        AttachmentMime = j["attachmentMime"]?.GetValue<string>(),
        AttachmentB64 = j["attachmentB64"]?.GetValue<string>(),
        PromptTokens = j["promptTokens"]?.GetValue<int>(),
        CompletionTokens = j["completionTokens"]?.GetValue<int>(),
        ThinkingTokens = j["thinkingTokens"]?.GetValue<int>(),
    };

    /// Bentuk OpenAI: teks + (bila ada gambar) bagian image_url.
    public JsonObject ToApiJson()
    {
        if (AttachmentB64 != null && AttachmentMime != null)
        {
            return new JsonObject
            {
                ["role"] = Role,
                ["content"] = new JsonArray
                {
                    new JsonObject { ["type"] = "text", ["text"] = Content },
                    new JsonObject
                    {
                        ["type"] = "image_url",
                        ["image_url"] = new JsonObject
                        {
                            ["url"] = $"data:{AttachmentMime};base64,{AttachmentB64}",
                        },
                    },
                },
            };
        }
        return new JsonObject { ["role"] = Role, ["content"] = Content };
    }
}

public sealed class AiSession
{
    public string Id { get; set; } = "";
    public string Title { get; set; } = "Percakapan";
    public List<AiMessage> Messages { get; } = new();
    public DateTime UpdatedAt { get; set; } = DateTime.Now;

    public JsonObject ToJson()
    {
        var msgs = new JsonArray();
        foreach (var m in Messages) msgs.Add(m.ToJson());
        return new JsonObject
        {
            ["id"] = Id,
            ["title"] = Title,
            ["updatedAt"] = UpdatedAt.ToString("o"),
            ["messages"] = msgs,
        };
    }

    public static AiSession FromJson(JsonObject j)
    {
        var s = new AiSession
        {
            Id = j["id"]?.GetValue<string>() ?? "",
            Title = j["title"]?.GetValue<string>() ?? "Percakapan",
            UpdatedAt = DateTime.TryParse(j["updatedAt"]?.GetValue<string>(), out var d) ? d : DateTime.Now,
        };
        if (j["messages"] is JsonArray arr)
        {
            foreach (var n in arr)
            {
                if (n is JsonObject o) s.Messages.Add(AiMessage.FromJson(o));
            }
        }
        return s;
    }
}

/// Satu lampiran per pertanyaan (port AiAttachment iOS/Flutter):
/// gambar -> base64 apa adanya (tanpa resize di .NET — tidak ada
/// pustaka gambar ringan lintas platform; API menerima ukuran asli);
/// file teks kecil -> isinya ikut sebagai teks; video/lainnya -> nama.
public sealed class AiAttachment
{
    public string Name { get; set; } = "";
    public string? Mime { get; set; }
    public string? B64 { get; set; }
    public string? TextContent { get; set; }

    public static AiAttachment Prepare(string path)
    {
        var name = Path.GetFileName(path);
        var lower = name.ToLowerInvariant();
        var isImage = lower.EndsWith(".jpg") || lower.EndsWith(".jpeg") || lower.EndsWith(".png")
            || lower.EndsWith(".webp") || lower.EndsWith(".heic");
        if (isImage)
        {
            var bytes = File.ReadAllBytes(path);
            var mime = lower.EndsWith(".png") ? "image/png"
                : lower.EndsWith(".webp") ? "image/webp"
                : lower.EndsWith(".heic") ? "image/heic" : "image/jpeg";
            return new AiAttachment { Name = name, Mime = mime, B64 = Convert.ToBase64String(bytes) };
        }
        var size = new FileInfo(path).Length;
        var isText = lower.EndsWith(".txt") || lower.EndsWith(".md") || lower.EndsWith(".json")
            || lower.EndsWith(".csv") || lower.EndsWith(".log") || lower.EndsWith(".dart")
            || lower.EndsWith(".swift") || lower.EndsWith(".py") || lower.EndsWith(".js");
        if (isText && size <= 200 * 1024)
        {
            return new AiAttachment { Name = name, TextContent = File.ReadAllText(path) };
        }
        return new AiAttachment { Name = name };
    }

    /// <summary>Lampiran gambar dari byte di memori (mis. foto meter) — byte asli tidak diubah, tidak ditulis ke file.</summary>
    public static AiAttachment FromImageBytes(string name, string mime, byte[] bytes) =>
        new() { Name = name, Mime = mime, B64 = Convert.ToBase64String(bytes) };
}

public sealed class AiChatResult
{
    public AiChatResult(string text, int? promptTokens, int? completionTokens, int? thinkingTokens = null)
    {
        Text = text;
        PromptTokens = promptTokens;
        CompletionTokens = completionTokens;
        ThinkingTokens = thinkingTokens;
    }
    public string Text { get; }
    public int? PromptTokens { get; }
    public int? CompletionTokens { get; }
    public int? ThinkingTokens { get; }
}

public sealed class AiClient : IDisposable
{
    private readonly AiSettings _settings;
    private readonly HttpClient _http;

    /// <summary>
    /// Klien chat per provider (port Android AiClient Batch A): Gemini
    /// lewat generateContent aslinya, Claude lewat Messages API
    /// aslinya, ChatGPT/Balitech/Meta API/Custom lewat bentuk
    /// OpenAI chat/completions. Kunci sendiri per provider, tidak
    /// dibundel. Proxy HTTP dari pengaturan dipakai (SOCKS ditolak
    /// keras, tanpa fallback diam-diam — lihat MjrProxyHttp).
    /// </summary>
    public AiClient(AiSettings settings, HttpClient? http = null)
    {
        _settings = settings;
        _http = http ?? MjrProxyHttp.CreateClient(TimeSpan.FromSeconds(120));
    }

    public bool Configured => _settings.Configured;
    public AiProvider Provider => _settings.Provider;
    public string Model => string.IsNullOrEmpty(_settings.Model) ? Provider.DefaultModel : _settings.Model;
    private string Base => _settings.BaseUrlFor(Provider).TrimEnd('/');

    public async Task<List<string>> ListModelsAsync(CancellationToken token = default)
    {
        if (!Configured) return new List<string>();
        try
        {
            MjrProxyHttp.EnsureHttpClientSupported();
            var key = _settings.ApiKey;
            HttpRequestMessage req;
            if (Provider == AiProviders.Gemini)
            {
                req = new HttpRequestMessage(HttpMethod.Get,
                    Base + "/models?key=" + Uri.EscapeDataString(key) + "&pageSize=100");
            }
            else if (Provider == AiProviders.Claude)
            {
                req = new HttpRequestMessage(HttpMethod.Get, "https://api.anthropic.com/v1/models");
                req.Headers.TryAddWithoutValidation("x-api-key", key);
                req.Headers.TryAddWithoutValidation("anthropic-version", "2023-06-01");
            }
            else
            {
                req = new HttpRequestMessage(HttpMethod.Get, Base + "/models");
                req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
            }
            using (req)
            {
                using var res = await _http.SendAsync(req, token);
                if (!res.IsSuccessStatusCode) return new List<string>();
                var doc = await res.Content.ReadFromJsonAsync<JsonObject>(cancellationToken: token);
                var list = new List<string>();
                if (Provider == AiProviders.Gemini)
                {
                    if (doc?["models"] is JsonArray models)
                    {
                        foreach (var n in models)
                        {
                            var name = (n as JsonObject)?["name"]?.GetValue<string>() ?? "";
                            if (name.StartsWith("models/", StringComparison.Ordinal)) name = name["models/".Length..];
                            if (!string.IsNullOrEmpty(name)) list.Add(name);
                        }
                    }
                }
                else if (doc?["data"] is JsonArray arr)
                {
                    foreach (var n in arr)
                    {
                        var id = (n as JsonObject)?["id"]?.GetValue<string>();
                        if (!string.IsNullOrEmpty(id)) list.Add(id);
                    }
                }
                list.Sort(StringComparer.Ordinal);
                return list;
            }
        }
        catch
        {
            return new List<string>();
        }
    }

    public async Task<AiChatResult> ChatAsync(
        IReadOnlyList<AiMessage> history,
        string? systemPrompt = null,
        AiAttachment? attachment = null,
        CancellationToken token = default)
    {
        if (!Configured)
        {
            throw new InvalidOperationException(
                $"Kunci API {Provider.DisplayName} belum diisi. Buka tab AI → Pengaturan, lalu isi kunci API Anda.");
        }
        MjrProxyHttp.EnsureHttpClientSupported();
        var model = Model;
        var messages = new JsonArray();
        if (!string.IsNullOrEmpty(systemPrompt))
        {
            messages.Add(new JsonObject { ["role"] = "system", ["content"] = systemPrompt });
        }
        foreach (var m in history) messages.Add(m.ToApiJson());
        if (attachment != null)
        {
            var last = messages.Count > 0 ? messages[messages.Count - 1] as JsonObject : null;
            if (attachment.B64 != null && attachment.Mime != null)
            {
                var imgPart = new JsonObject
                {
                    ["type"] = "image_url",
                    ["image_url"] = new JsonObject
                    {
                        ["url"] = $"data:{attachment.Mime};base64,{attachment.B64}",
                    },
                };
                if (last != null && last["role"]?.GetValue<string>() == "user"
                    && last["content"] is JsonValue cv && cv.TryGetValue<string>(out var userText))
                {
                    last["content"] = new JsonArray
                    {
                        new JsonObject { ["type"] = "text", ["text"] = userText },
                        imgPart,
                    };
                }
                else
                {
                    messages.Add(new JsonObject
                    {
                        ["role"] = "user",
                        ["content"] = new JsonArray
                        {
                            new JsonObject { ["type"] = "text", ["text"] = "Gambar: " + attachment.Name },
                            imgPart,
                        },
                    });
                }
            }
            else if (attachment.TextContent != null)
            {
                messages.Add(new JsonObject
                {
                    ["role"] = "user",
                    ["content"] = $"Isi file {attachment.Name}:\n```\n{attachment.TextContent}\n```",
                });
            }
            else
            {
                messages.Add(new JsonObject { ["role"] = "user", ["content"] = "Lampiran: " + attachment.Name });
            }
        }
        // Pesan dalam bentuk OpenAI dulu (perilaku lama): system sebagai
        // string, sisanya parts text + image_url. Dipakai langsung oleh
        // provider OpenAI-shape, dikonversi oleh Gemini/Claude (port
        // Android buildOpenAiMessages + buildGeminiBody/buildClaudeBody).
        var key = _settings.ApiKey;
        JsonObject data;
        if (Provider == AiProviders.Gemini)
        {
            var body = BuildGeminiBody(messages);
            using var req = new HttpRequestMessage(HttpMethod.Post,
                Base + "/models/" + Uri.EscapeDataString(model) + ":generateContent?key=" + Uri.EscapeDataString(key))
            {
                Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json"),
            };
            data = await SendAndReadJsonAsync(req, token);
            return ParseGeminiResponse(data);
        }
        if (Provider == AiProviders.Claude)
        {
            var body = BuildClaudeBody(messages, model);
            using var req = new HttpRequestMessage(HttpMethod.Post, "https://api.anthropic.com/v1/messages")
            {
                Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json"),
            };
            req.Headers.TryAddWithoutValidation("x-api-key", key);
            req.Headers.TryAddWithoutValidation("anthropic-version", "2023-06-01");
            data = await SendAndReadJsonAsync(req, token);
            return ParseClaudeResponse(data);
        }
        var openAiBody = new JsonObject { ["model"] = model, ["messages"] = messages };
        using (var req = new HttpRequestMessage(HttpMethod.Post, Base + "/chat/completions")
        {
            Content = new StringContent(openAiBody.ToJsonString(), Encoding.UTF8, "application/json"),
        })
        {
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
            data = await SendAndReadJsonAsync(req, token);
        }
        return ParseOpenAiResponse(data);
    }

    /// <summary>Kirim request JSON; gagal HTTP = InvalidOperationException berisi kode + cuplikan badan (port Android).</summary>
    private async Task<JsonObject> SendAndReadJsonAsync(HttpRequestMessage req, CancellationToken token)
    {
        using var res = await _http.SendAsync(req, token);
        var text = await res.Content.ReadAsStringAsync(token);
        if (!res.IsSuccessStatusCode)
        {
            throw new InvalidOperationException(
                $"AI error ({(int)res.StatusCode}) dari {Provider.DisplayName}: {text[..Math.Min(200, text.Length)]}");
        }
        return JsonNode.Parse(text) as JsonObject ?? new JsonObject();
    }

    /// <summary>Teks dari content pesan OpenAI: string, atau array part text (gabungan).</summary>
    private static string ContentText(JsonNode? content)
    {
        if (content is JsonValue v && v.TryGetValue<string>(out var s)) return s;
        if (content is JsonArray arr)
        {
            var sb = new StringBuilder();
            foreach (var n in arr)
            {
                if (n is JsonObject part && part["type"]?.GetValue<string>() == "text")
                    sb.Append(part["text"]?.GetValue<string>() ?? "");
            }
            return sb.ToString();
        }
        return "";
    }

    /// <summary>Gemini generateContent: systemInstruction + contents (user/model). Port Android buildGeminiBody.</summary>
    private static JsonObject BuildGeminiBody(JsonArray messages)
    {
        var contents = new JsonArray();
        string? systemText = null;
        foreach (var n in messages)
        {
            if (n is not JsonObject m) continue;
            var role = m["role"]?.GetValue<string>() ?? "user";
            if (role == "system")
            {
                systemText = ContentText(m["content"]);
                continue;
            }
            var parts = new JsonArray();
            AppendGeminiParts(parts, m["content"]);
            if (parts.Count == 0) continue;
            contents.Add(new JsonObject
            {
                ["role"] = role == "assistant" ? "model" : "user",
                ["parts"] = parts,
            });
        }
        var body = new JsonObject { ["contents"] = contents };
        if (!string.IsNullOrWhiteSpace(systemText))
        {
            body["systemInstruction"] = new JsonObject
            {
                ["parts"] = new JsonArray { new JsonObject { ["text"] = systemText } },
            };
        }
        return body;
    }

    private static void AppendGeminiParts(JsonArray parts, JsonNode? content)
    {
        if (content is JsonValue v && v.TryGetValue<string>(out var s))
        {
            parts.Add(new JsonObject { ["text"] = s });
            return;
        }
        if (content is not JsonArray arr) return;
        foreach (var n in arr)
        {
            if (n is not JsonObject part) continue;
            if (part["type"]?.GetValue<string>() == "text")
            {
                parts.Add(new JsonObject { ["text"] = part["text"]?.GetValue<string>() ?? "" });
            }
            else if (part["type"]?.GetValue<string>() == "image_url")
            {
                var url = part["image_url"]?["url"]?.GetValue<string>() ?? "";
                var comma = url.IndexOf(',');
                var semi = url.IndexOf(';');
                if (url.StartsWith("data:", StringComparison.Ordinal) && comma > 0 && semi > 5)
                {
                    var mime = url[5..semi];
                    var data = url[(comma + 1)..];
                    parts.Add(new JsonObject
                    {
                        ["inline_data"] = new JsonObject { ["mime_type"] = mime, ["data"] = data },
                    });
                }
            }
        }
    }

    /// <summary>Claude Messages API: system terpisah, max_tokens 2048 (seperti iOS/Android).</summary>
    private static JsonObject BuildClaudeBody(JsonArray messages, string model)
    {
        var msgs = new JsonArray();
        string? systemText = null;
        foreach (var n in messages)
        {
            if (n is not JsonObject m) continue;
            var role = m["role"]?.GetValue<string>() ?? "user";
            if (role == "system")
            {
                systemText = ContentText(m["content"]);
                continue;
            }
            var blocks = new JsonArray();
            var content = m["content"];
            if (content is JsonValue v && v.TryGetValue<string>(out var s))
            {
                blocks.Add(new JsonObject { ["type"] = "text", ["text"] = s });
            }
            else if (content is JsonArray arr)
            {
                foreach (var p in arr)
                {
                    if (p is not JsonObject part) continue;
                    if (part["type"]?.GetValue<string>() == "text")
                    {
                        blocks.Add(new JsonObject { ["type"] = "text", ["text"] = part["text"]?.GetValue<string>() ?? "" });
                    }
                    else if (part["type"]?.GetValue<string>() == "image_url")
                    {
                        var url = part["image_url"]?["url"]?.GetValue<string>() ?? "";
                        var comma = url.IndexOf(',');
                        var semi = url.IndexOf(';');
                        if (url.StartsWith("data:", StringComparison.Ordinal) && comma > 0 && semi > 5)
                        {
                            var mime = url[5..semi];
                            var data = url[(comma + 1)..];
                            blocks.Add(new JsonObject
                            {
                                ["type"] = "image",
                                ["source"] = new JsonObject { ["type"] = "base64", ["media_type"] = mime, ["data"] = data },
                            });
                        }
                    }
                }
            }
            msgs.Add(new JsonObject
            {
                ["role"] = role == "assistant" ? "assistant" : "user",
                ["content"] = blocks,
            });
        }
        return new JsonObject
        {
            ["model"] = model,
            ["max_tokens"] = 2048,
            ["system"] = systemText ?? "",
            ["messages"] = msgs,
        };
    }

    private static AiChatResult ParseOpenAiResponse(JsonObject data)
    {
        string text = "";
        int? promptTokens = null, completionTokens = null, thinkingTokens = null;
        if (data["choices"] is JsonArray choices && choices.Count > 0
            && choices[0] is JsonObject first
            && first["message"] is JsonObject msg)
        {
            text = ContentText(msg["content"]);
        }
        if (data["usage"] is JsonObject usage)
        {
            promptTokens = usage["prompt_tokens"]?.GetValue<int>();
            completionTokens = usage["completion_tokens"]?.GetValue<int>();
            thinkingTokens = (usage["completion_tokens_details"] as JsonObject)?["reasoning_tokens"]?.GetValue<int>();
        }
        return new AiChatResult(text, promptTokens, completionTokens, thinkingTokens);
    }

    private static AiChatResult ParseGeminiResponse(JsonObject data)
    {
        var sb = new StringBuilder();
        if (data["candidates"] is JsonArray candidates && candidates.Count > 0
            && candidates[0] is JsonObject first
            && first["content"] is JsonObject content
            && content["parts"] is JsonArray parts)
        {
            foreach (var n in parts)
            {
                if (n is JsonObject part) sb.Append(part["text"]?.GetValue<string>() ?? "");
            }
        }
        int? promptTokens = null, completionTokens = null, thinkingTokens = null;
        if (data["usageMetadata"] is JsonObject usage)
        {
            promptTokens = usage["promptTokenCount"]?.GetValue<int>();
            completionTokens = usage["candidatesTokenCount"]?.GetValue<int>();
            thinkingTokens = usage["thoughtsTokenCount"]?.GetValue<int>();
        }
        return new AiChatResult(sb.ToString(), promptTokens, completionTokens, thinkingTokens);
    }

    private static AiChatResult ParseClaudeResponse(JsonObject data)
    {
        var sb = new StringBuilder();
        if (data["content"] is JsonArray blocks)
        {
            foreach (var n in blocks)
            {
                if (n is JsonObject b && b["type"]?.GetValue<string>() == "text")
                    sb.Append(b["text"]?.GetValue<string>() ?? "");
            }
        }
        int? promptTokens = null, completionTokens = null;
        if (data["usage"] is JsonObject usage)
        {
            promptTokens = usage["input_tokens"]?.GetValue<int>();
            completionTokens = usage["output_tokens"]?.GetValue<int>();
        }
        return new AiChatResult(sb.ToString(), promptTokens, completionTokens);
    }

    public void Dispose() => _http.Dispose();
}

/// Penyimpanan sesi AI lokal (mjr_ai_sessions.json di folder data aplikasi).
public static class AiSessionStore
{
    private static string SessionsPath => Path.Combine(DownloadPaths.AppDataFolder, "mjr_ai_sessions.json");

    public static List<AiSession> Load()
    {
        try
        {
            var path = DownloadPaths.ResolveDataPath("mjr_ai_sessions.json", "mdm_ai_sessions.json");
            var migrated = !string.Equals(path, SessionsPath, StringComparison.Ordinal);
            if (!File.Exists(path)) return new List<AiSession>();
            var raw = File.ReadAllText(path);
            var arr = JsonNode.Parse(raw) as JsonArray;
            if (arr == null) return new List<AiSession>();
            var list = new List<AiSession>();
            foreach (var n in arr)
            {
                if (n is JsonObject o) list.Add(AiSession.FromJson(o));
            }
            list.Sort((a, b) => b.UpdatedAt.CompareTo(a.UpdatedAt));
            if (migrated)
            {
                // Migrasi sekali jalan dari nama lama (v0.8.0) ke nama baru.
                Save(list);
                DownloadPaths.DeleteLegacyDataFile("mdm_ai_sessions.json");
            }
            return list;
        }
        catch
        {
            return new List<AiSession>();
        }
    }

    public static void Save(List<AiSession> sessions)
    {
        try
        {
            Directory.CreateDirectory(DownloadPaths.AppDataFolder);
            var arr = new JsonArray();
            foreach (var s in sessions) arr.Add(s.ToJson());
            File.WriteAllText(SessionsPath, arr.ToJsonString());
        }
        catch { }
    }
}
