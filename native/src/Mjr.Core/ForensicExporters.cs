using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Mjr.Core;

/// <summary>
/// Exporter forensik lanjutan (port gap iOS: Postman/OpenAPI/Insomnia/
/// cURL penuh/PHP/JSBeautifier/AutoDecoder/TokenRecipe/GraphQL/
/// UserscriptGenerator). Murni logika, tanpa UI.
///
/// BATAS JUJUR (dari perekam forensic-recorder.js): request header
/// TIDAK direkam — hanya nama cookie, pratinjau body maks 500
/// karakter, dan header respons. Exporter ini tidak mengarang header;
/// Content-Type hanya ditebak dari bentuk body dan ditandai sebagai
/// tebakan di output. Pemanggil boleh menyuntik header tambahan yang
/// ia ketahui lewat parameter extraHeaders.
/// </summary>
public static class ForensicExporters
{
    // ---------- ekstraksi bersama ----------
    internal sealed record Req(
        string Method, string Url, string Body, int Status,
        List<string> CookieNames, Dictionary<string, string> ResponseHeaders);

    internal static Req Of(ForensicEvent e)
    {
        var cookies = new List<string>();
        if (e.Detail["cookieNames"] is JsonArray cn)
            foreach (var n in cn)
            {
                var s = n?.GetValue<string>() ?? "";
                if (s.Length > 0) cookies.Add(s);
            }
        var resp = new Dictionary<string, string>();
        if (e.Detail["responseHeaders"] is JsonObject rh)
            foreach (var kv in rh)
                resp[kv.Key] = kv.Value?.GetValue<string>() ?? "";
        return new Req(
            string.IsNullOrEmpty(e.Method) ? "GET" : e.Method.ToUpperInvariant(),
            e.Url,
            e.Detail["body"]?.GetValue<string>() ?? "",
            e.Status, cookies, resp);
    }

    internal static List<Req> NetReqs(IEnumerable<ForensicEvent> events) =>
        events.Where(e => e.Kind == "net" && e.Url.Length > 0).Select(Of).ToList();

    internal static List<Req> Deduped(IEnumerable<ForensicEvent> events)
    {
        var seen = new HashSet<string>();
        var out_ = new List<Req>();
        foreach (var r in NetReqs(events))
            if (seen.Add(r.Method + " " + r.Url)) out_.Add(r);
        return out_;
    }

    /// Tebakan Content-Type dari bentuk body (null bila tak yakin).
    internal static string? GuessContentType(string body)
    {
        var t = body.TrimStart();
        if (t.Length == 0) return null;
        if (t[0] == '{' || t[0] == '[') return "application/json";
        if (Regex.IsMatch(t, @"^[\w.\-]+=[^&]*(&[\w.\-]+=[^&]*)*$"))
            return "application/x-www-form-urlencoded";
        if (t[0] == '<') return "application/xml";
        return null;
    }

    private static string ShellQuote(string s) =>
        "'" + s.Replace("'", "'\\''") + "'";

    // ---------- Copy as cURL (penuh: body + cookie names note) ----------
    public static string Curl(ForensicEvent e,
        IReadOnlyDictionary<string, string>? extraHeaders = null)
    {
        var r = Of(e);
        var sb = new StringBuilder("curl -X ").Append(r.Method)
            .Append(' ').Append(ShellQuote(r.Url));
        var ct = GuessContentType(r.Body);
        if (ct != null)
            sb.Append(" \\\n  -H ").Append(ShellQuote("Content-Type: " + ct));
        if (extraHeaders != null)
            foreach (var kv in extraHeaders)
                sb.Append(" \\\n  -H ").Append(ShellQuote(kv.Key + ": " + kv.Value));
        if (r.Body.Length > 0)
            sb.Append(" \\\n  --data-raw ").Append(ShellQuote(r.Body));
        if (r.CookieNames.Count > 0)
            sb.Append("\n# Cookie yang dipakai halaman (nilai tidak direkam): ")
              .Append(string.Join(", ", r.CookieNames));
        return sb.ToString();
    }

    // ---------- PHP script ----------
    public static string PhpScript(ForensicEvent e,
        IReadOnlyDictionary<string, string>? extraHeaders = null)
    {
        var r = Of(e);
        static string PhpQuote(string s) =>
            "'" + s.Replace("\\", "\\\\").Replace("'", "\\'") + "'";
        var sb = new StringBuilder();
        sb.AppendLine("<?php");
        sb.AppendLine("// Dihasilkan MJR Browser dari rekaman forensik.");
        sb.AppendLine("$ch = curl_init(" + PhpQuote(r.Url) + ");");
        sb.AppendLine("curl_setopt_array($ch, [");
        sb.AppendLine("    CURLOPT_RETURNTRANSFER => true,");
        sb.AppendLine("    CURLOPT_CUSTOMREQUEST => " + PhpQuote(r.Method) + ",");
        var headers = new List<string>();
        var ct = GuessContentType(r.Body);
        if (ct != null) headers.Add("Content-Type: " + ct);
        if (extraHeaders != null)
            foreach (var kv in extraHeaders) headers.Add(kv.Key + ": " + kv.Value);
        if (headers.Count > 0)
            sb.AppendLine("    CURLOPT_HTTPHEADER => ["
                + string.Join(", ", headers.Select(PhpQuote)) + "],");
        if (r.Body.Length > 0)
            sb.AppendLine("    CURLOPT_POSTFIELDS => " + PhpQuote(r.Body) + ",");
        sb.AppendLine("]);");
        if (r.CookieNames.Count > 0)
            sb.AppendLine("// Cookie halaman (nilai tidak direkam): "
                + string.Join(", ", r.CookieNames));
        sb.AppendLine("$response = curl_exec($ch);");
        sb.AppendLine("$status = curl_getinfo($ch, CURLINFO_RESPONSE_CODE);");
        sb.AppendLine("curl_close($ch);");
        sb.AppendLine("echo $status . PHP_EOL . $response;");
        return sb.ToString();
    }

    // ---------- Postman Collection v2.1 ----------
    public static string PostmanCollection(string name,
        IEnumerable<ForensicEvent> events)
    {
        var items = new JsonArray();
        foreach (var r in Deduped(events))
        {
            Uri.TryCreate(r.Url, UriKind.Absolute, out var uri);
            var header = new JsonArray();
            var ct = GuessContentType(r.Body);
            if (ct != null)
                header.Add(new JsonObject
                {
                    ["key"] = "Content-Type", ["value"] = ct,
                    ["description"] = "Tebakan dari bentuk body (header asli tidak direkam)",
                });
            var query = new JsonArray();
            if (uri != null)
                foreach (var pair in ParseQuery(uri.Query))
                    query.Add(new JsonObject { ["key"] = pair.Key, ["value"] = pair.Value });
            var request = new JsonObject
            {
                ["method"] = r.Method,
                ["header"] = header,
                ["url"] = new JsonObject
                {
                    ["raw"] = r.Url,
                    ["protocol"] = uri?.Scheme ?? "https",
                    ["host"] = new JsonArray((uri?.Host ?? "").Split('.')
                        .Select(h => (JsonNode?)JsonValue.Create(h)).ToArray()),
                    ["path"] = new JsonArray((uri?.AbsolutePath ?? "/")
                        .Split('/', StringSplitOptions.RemoveEmptyEntries)
                        .Select(p => (JsonNode?)JsonValue.Create(p)).ToArray()),
                    ["query"] = query,
                },
            };
            if (r.Body.Length > 0)
                request["body"] = new JsonObject
                {
                    ["mode"] = "raw",
                    ["raw"] = r.Body,
                    ["options"] = new JsonObject
                    {
                        ["raw"] = new JsonObject
                        {
                            ["language"] = ct == "application/json" ? "json" : "text",
                        },
                    },
                };
            items.Add(new JsonObject
            {
                ["name"] = r.Method + " " + (uri?.AbsolutePath ?? r.Url),
                ["request"] = request,
                ["response"] = new JsonArray(),
            });
        }
        var root = new JsonObject
        {
            ["info"] = new JsonObject
            {
                ["name"] = name,
                ["schema"] = "https://schema.getpostman.com/json/collection/v2.1.0/collection.json",
                ["description"] = "Diekspor MJR Browser. Request header asli tidak direkam; body pratinjau maks 500 karakter.",
            },
            ["item"] = items,
        };
        return root.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
    }

    // ---------- OpenAPI 3.0 ----------
    public static string OpenApi(string title, IEnumerable<ForensicEvent> events)
    {
        var paths = new JsonObject();
        string? server = null;
        foreach (var r in Deduped(events))
        {
            if (!Uri.TryCreate(r.Url, UriKind.Absolute, out var uri)) continue;
            server ??= uri.Scheme + "://" + uri.Host
                + (uri.IsDefaultPort ? "" : ":" + uri.Port);
            var path = uri.AbsolutePath.Length == 0 ? "/" : uri.AbsolutePath;
            if (paths[path] is not JsonObject pathItem)
                paths[path] = pathItem = new JsonObject();
            var op = new JsonObject
            {
                ["summary"] = r.Method + " " + path,
                ["responses"] = new JsonObject
                {
                    [(r.Status > 0 ? r.Status : 200).ToString()] = new JsonObject
                    {
                        ["description"] = "Respons terekam",
                    },
                },
            };
            var parameters = new JsonArray();
            foreach (var pair in ParseQuery(uri.Query))
                parameters.Add(new JsonObject
                {
                    ["name"] = pair.Key, ["in"] = "query",
                    ["schema"] = new JsonObject { ["type"] = "string" },
                    ["example"] = pair.Value,
                });
            if (parameters.Count > 0) op["parameters"] = parameters;
            if (r.Body.Length > 0)
            {
                var ct = GuessContentType(r.Body) ?? "text/plain";
                JsonNode? example = null;
                if (ct == "application/json")
                {
                    try { example = JsonNode.Parse(r.Body); } catch { }
                }
                var media = new JsonObject();
                if (example != null) media["example"] = example;
                else media["example"] = r.Body;
                op["requestBody"] = new JsonObject
                {
                    ["content"] = new JsonObject { [ct] = media },
                };
            }
            pathItem[r.Method.ToLowerInvariant()] = op;
        }
        var root = new JsonObject
        {
            ["openapi"] = "3.0.3",
            ["info"] = new JsonObject
            {
                ["title"] = title, ["version"] = "1.0.0",
                ["description"] = "Diekspor MJR Browser dari rekaman forensik. Header asli tidak direkam; body pratinjau maks 500 karakter.",
            },
            ["servers"] = new JsonArray
            {
                new JsonObject { ["url"] = server ?? "https://example.com" },
            },
            ["paths"] = paths,
        };
        return root.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
    }

    // ---------- Insomnia export v4 ----------
    public static string Insomnia(string name, IEnumerable<ForensicEvent> events)
    {
        var resources = new JsonArray
        {
            new JsonObject
            {
                ["_id"] = "wrk_mjr", ["_type"] = "workspace", ["name"] = name,
            },
        };
        var i = 0;
        foreach (var r in Deduped(events))
        {
            i++;
            Uri.TryCreate(r.Url, UriKind.Absolute, out var uri);
            var headers = new JsonArray();
            var ct = GuessContentType(r.Body);
            if (ct != null)
                headers.Add(new JsonObject
                {
                    ["name"] = "Content-Type", ["value"] = ct,
                });
            var parameters = new JsonArray();
            if (uri != null)
                foreach (var pair in ParseQuery(uri.Query))
                    parameters.Add(new JsonObject
                    {
                        ["name"] = pair.Key, ["value"] = pair.Value,
                    });
            var req = new JsonObject
            {
                ["_id"] = "req_mjr_" + i,
                ["_type"] = "request",
                ["parentId"] = "wrk_mjr",
                ["name"] = r.Method + " " + (uri?.AbsolutePath ?? r.Url),
                ["method"] = r.Method,
                ["url"] = r.Url,
                ["headers"] = headers,
                ["parameters"] = parameters,
            };
            if (r.Body.Length > 0)
                req["body"] = new JsonObject
                {
                    ["mimeType"] = ct ?? "text/plain",
                    ["text"] = r.Body,
                };
            resources.Add(req);
        }
        var root = new JsonObject
        {
            ["_type"] = "export",
            ["__export_format"] = 4,
            ["__export_source"] = "mjr-browser",
            ["resources"] = resources,
        };
        return root.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
    }

    internal static List<KeyValuePair<string, string>> ParseQuery(string query)
    {
        var out_ = new List<KeyValuePair<string, string>>();
        foreach (var part in query.TrimStart('?')
                     .Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var idx = part.IndexOf('=');
            if (idx < 0)
                out_.Add(new(WebUtility.UrlDecode(part), ""));
            else
                out_.Add(new(WebUtility.UrlDecode(part[..idx]),
                    WebUtility.UrlDecode(part[(idx + 1)..])));
        }
        return out_;
    }

    // ---------- UserscriptGenerator ----------
    /// Userscript yang memutar ulang satu request terekam dari halaman
    /// asal (fetch same-origin, cookie ikut). Nilai cookie/header asli
    /// tidak direkam, jadi script mengandalkan sesi halaman.
    public static string Userscript(ForensicEvent e)
    {
        var r = Of(e);
        Uri.TryCreate(r.Url, UriKind.Absolute, out var uri);
        var origin = uri != null ? uri.Scheme + "://" + uri.Host + "/*" : "*://*/*";
        var name = "MJR replay " + r.Method + " " + (uri?.AbsolutePath ?? r.Url);
        var jsBody = JsonSerializer.Serialize(r.Body);
        var jsUrl = JsonSerializer.Serialize(r.Url);
        var ct = GuessContentType(r.Body);
        var headersJs = ct != null
            ? "\n      headers: { 'Content-Type': '" + ct + "' },"
            : "";
        var bodyJs = r.Body.Length > 0 && r.Method != "GET" && r.Method != "HEAD"
            ? "\n      body: " + jsBody + ","
            : "";
        return $$"""
            // ==UserScript==
            // @name         {{name}}
            // @namespace    mjr-browser
            // @version      1.0
            // @description  Putar ulang request terekam forensik MJR Browser
            // @match        {{origin}}
            // @grant        none
            // ==/UserScript==
            (function () {
              'use strict';
              var btn = document.createElement('button');
              btn.textContent = 'MJR: {{r.Method}} {{uri?.AbsolutePath ?? ""}}';
              btn.style.cssText = 'position:fixed;right:12px;bottom:12px;z-index:2147483647;padding:8px 12px;border-radius:8px;';
              btn.onclick = async function () {
                btn.disabled = true;
                try {
                  var res = await fetch({{jsUrl}}, {
                    method: '{{r.Method}}',
                    credentials: 'include',{{headersJs}}{{bodyJs}}
                  });
                  var text = await res.text();
                  console.log('[MJR replay]', res.status, text.slice(0, 2000));
                  btn.textContent = 'MJR: ' + res.status;
                } catch (err) {
                  console.error('[MJR replay]', err);
                  btn.textContent = 'MJR: gagal';
                } finally {
                  btn.disabled = false;
                }
              };
              document.body.appendChild(btn);
            })();
            """;
    }
}

/// <summary>GraphQL detection dari body request terekam.</summary>
public sealed record GraphQlInfo(
    bool IsGraphQl, string OperationType, string OperationName,
    List<string> VariableNames, string QueryPreview);

public static class GraphQlDetector
{
    public static GraphQlInfo Detect(ForensicEvent e)
    {
        var body = e.Detail["body"]?.GetValue<string>() ?? "";
        return DetectBody(body);
    }

    public static GraphQlInfo DetectBody(string body)
    {
        var none = new GraphQlInfo(false, "", "", new List<string>(), "");
        if (string.IsNullOrWhiteSpace(body)) return none;
        string? query = null;
        var vars = new List<string>();
        var opName = "";
        try
        {
            if (JsonNode.Parse(body) is JsonObject obj)
            {
                query = obj["query"]?.GetValue<string>();
                opName = obj["operationName"]?.GetValue<string>() ?? "";
                if (obj["variables"] is JsonObject v)
                    vars.AddRange(v.Select(kv => kv.Key));
            }
        }
        catch { }
        if (query == null)
        {
            // form-encoded: query=...&variables=...
            foreach (var pair in ForensicExporters.ParseQuery(body))
                if (pair.Key == "query") query = pair.Value;
        }
        if (string.IsNullOrWhiteSpace(query)) return none;
        var q = query.TrimStart();
        string type;
        if (q.StartsWith("mutation", StringComparison.Ordinal)) type = "mutation";
        else if (q.StartsWith("subscription", StringComparison.Ordinal)) type = "subscription";
        else if (q.StartsWith("query", StringComparison.Ordinal) || q.StartsWith("{")) type = "query";
        else return none;
        if (opName.Length == 0)
        {
            var m = Regex.Match(q, @"^(?:query|mutation|subscription)\s+([A-Za-z_][A-Za-z0-9_]*)");
            if (m.Success) opName = m.Groups[1].Value;
        }
        // Variabel dari deklarasi ($id: ID!) bila variables kosong.
        if (vars.Count == 0)
            foreach (Match m in Regex.Matches(q, @"\$([A-Za-z_][A-Za-z0-9_]*)\s*:"))
                if (!vars.Contains(m.Groups[1].Value)) vars.Add(m.Groups[1].Value);
        var preview = q.Length > 200 ? q[..200] + "…" : q;
        return new GraphQlInfo(true, type, opName, vars, preview);
    }
}

/// <summary>Satu temuan token (nilai selalu dimasking).</summary>
public sealed record TokenFinding(string Source, string Name, string Masked, string Recipe);

/// <summary>
/// TokenRecipe: ekstrak token dari rekaman (event jwt, body JSON,
/// header respons set-cookie) + resep pemakaiannya. Nilai penuh tidak
/// pernah dikeluarkan — hanya masking, sama seperti SecretScanner.
/// </summary>
public static class TokenRecipe
{
    private static string Mask(string v) =>
        v.Length <= 8 ? v[..Math.Min(2, v.Length)] + "…"
        : v[..6] + "…" + v[^2..];

    private static readonly string[] TokenKeys =
        ["access_token", "refresh_token", "id_token", "token",
         "api_key", "apikey", "auth_token", "session_token", "jwt"];

    public static List<TokenFinding> Extract(IEnumerable<ForensicEvent> events)
    {
        var out_ = new List<TokenFinding>();
        foreach (var e in events)
        {
            if (e.Kind == "jwt")
            {
                var token = e.Detail["token"]?.GetValue<string>() ?? "";
                if (token.Length > 0)
                    out_.Add(new TokenFinding(
                        "Authorization (sniff JWT)", "Bearer JWT", Mask(token),
                        "Pakai sebagai header: Authorization: Bearer <token> pada request ke "
                        + HostOf(e.Url) + ". Token penuh tidak diekspor — ambil dari sesi halaman."));
                continue;
            }
            if (e.Kind != "net") continue;
            var body = e.Detail["body"]?.GetValue<string>() ?? "";
            try
            {
                if (JsonNode.Parse(body) is JsonObject obj)
                    ScanObject(obj, "Body request " + e.Method + " " + PathOf(e.Url), out_);
            }
            catch { }
            if (e.Detail["responseHeaders"] is JsonObject rh)
                foreach (var kv in rh)
                {
                    if (!kv.Key.Equals("set-cookie", StringComparison.OrdinalIgnoreCase))
                        continue;
                    var first = (kv.Value?.GetValue<string>() ?? "").Split(';')[0];
                    var idx = first.IndexOf('=');
                    if (idx <= 0) continue;
                    out_.Add(new TokenFinding(
                        "Set-Cookie respons", first[..idx].Trim(),
                        Mask(first[(idx + 1)..].Trim()),
                        "Cookie sesi dari " + HostOf(e.Url)
                        + " — browser mengirimnya otomatis; untuk cURL pakai -b '"
                        + first[..idx].Trim() + "=<nilai>'."));
                }
            if (e.Detail["cookieNames"] is JsonArray cn)
                foreach (var n in cn)
                {
                    var name = n?.GetValue<string>() ?? "";
                    if (name.Length == 0) continue;
                    if (out_.Any(f => f.Name == name && f.Source.StartsWith("Cookie request")))
                        continue;
                    out_.Add(new TokenFinding(
                        "Cookie request (nama saja)", name, "(nilai tidak direkam)",
                        "Halaman mengirim cookie ini ke " + HostOf(e.Url)
                        + "; nilainya tidak direkam perekam."));
                }
        }
        return out_;
    }

    private static void ScanObject(JsonObject obj, string source,
        List<TokenFinding> out_)
    {
        foreach (var kv in obj)
        {
            if (kv.Value is JsonObject child)
            {
                ScanObject(child, source, out_);
                continue;
            }
            if (!TokenKeys.Contains(kv.Key.ToLowerInvariant())) continue;
            var v = kv.Value?.GetValue<string>() ?? "";
            if (v.Length < 8) continue;
            out_.Add(new TokenFinding(source, kv.Key, Mask(v),
                "Field " + kv.Key + " di body — kemungkinan kredensial; "
                + "jangan bagikan ekspor ini."));
        }
    }

    private static string HostOf(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var u) ? u.Host : url;

    private static string PathOf(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var u) ? u.AbsolutePath : url;
}

/// <summary>Satu hasil decode AutoDecoder.</summary>
public sealed record DecodeResult(string Kind, string Output);

/// <summary>
/// AutoDecoder satu klik: coba JWT, base64/base64url, hex, URL,
/// HTML entity, unicode escape, dan JSON pretty. Hanya hasil yang
/// masuk akal (teks terbaca) yang dikembalikan.
/// </summary>
public static class AutoDecoder
{
    public static List<DecodeResult> TryAll(string input)
    {
        var results = new List<DecodeResult>();
        var s = (input ?? "").Trim();
        if (s.Length == 0) return results;

        // JWT: tiga segmen base64url.
        var parts = s.Split('.');
        if (parts.Length == 3 && parts.All(p => p.Length > 0))
        {
            var header = TryBase64UrlText(parts[0]);
            var payload = TryBase64UrlText(parts[1]);
            if (header != null && payload != null
                && header.TrimStart().StartsWith("{"))
            {
                results.Add(new DecodeResult("JWT header", PrettyJson(header)));
                results.Add(new DecodeResult("JWT payload", PrettyJson(payload)));
            }
        }

        // JSON pretty.
        if (s.StartsWith("{") || s.StartsWith("["))
        {
            var pretty = PrettyJson(s);
            if (pretty != s) results.Add(new DecodeResult("JSON", pretty));
        }

        // Base64 / base64url utuh.
        if (Regex.IsMatch(s, @"^[A-Za-z0-9+/=_-]+$") && s.Length % 4 != 1
            && s.Length >= 8)
        {
            var text = TryBase64UrlText(s);
            if (text != null && IsReadable(text) && text != s)
                results.Add(new DecodeResult("Base64", text));
        }

        // Hex.
        var hex = s.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? s[2..] : s;
        if (hex.Length >= 8 && hex.Length % 2 == 0
            && Regex.IsMatch(hex, @"^[0-9a-fA-F]+$"))
        {
            try
            {
                var bytes = Convert.FromHexString(hex);
                var text = Encoding.UTF8.GetString(bytes);
                if (IsReadable(text))
                    results.Add(new DecodeResult("Hex", text));
            }
            catch { }
        }

        // URL encoding.
        if (s.Contains('%'))
        {
            var decoded = WebUtility.UrlDecode(s);
            if (decoded != s) results.Add(new DecodeResult("URL", decoded));
        }

        // HTML entity.
        if (s.Contains('&') && s.Contains(';'))
        {
            var decoded = WebUtility.HtmlDecode(s);
            if (decoded != s) results.Add(new DecodeResult("HTML entity", decoded));
        }

        // Unicode escape \uXXXX.
        if (s.Contains("\\u"))
        {
            var decoded = Regex.Replace(s, @"\\u([0-9a-fA-F]{4})",
                m => ((char)Convert.ToInt32(m.Groups[1].Value, 16)).ToString());
            if (decoded != s) results.Add(new DecodeResult("Unicode escape", decoded));
        }

        return results;
    }

    private static string? TryBase64UrlText(string s)
    {
        try
        {
            var b64 = s.Replace('-', '+').Replace('_', '/');
            switch (b64.Length % 4)
            {
                case 2: b64 += "=="; break;
                case 3: b64 += "="; break;
            }
            return Encoding.UTF8.GetString(Convert.FromBase64String(b64));
        }
        catch
        {
            return null;
        }
    }

    private static bool IsReadable(string s) =>
        s.Length > 0 && s.All(c => !char.IsControl(c) || c == '\n' || c == '\r' || c == '\t');

    private static string PrettyJson(string s)
    {
        try
        {
            return JsonNode.Parse(s)?.ToJsonString(
                new JsonSerializerOptions { WriteIndented = true }) ?? s;
        }
        catch
        {
            return s;
        }
    }
}

/// <summary>
/// JSBeautifier sederhana: indentasi kurung kurawal + baris baru per
/// statement, menghormati string, template literal, dan komentar.
/// Bukan parser penuh — regex literal yang mengandung kurung bisa
/// meleset; cukup untuk membaca skrip minified sekilas.
/// </summary>
public static class JsBeautifier
{
    public static string Beautify(string js, int indentSize = 2)
    {
        if (string.IsNullOrWhiteSpace(js)) return js ?? "";
        var sb = new StringBuilder();
        var indent = 0;
        var paren = 0;
        var i = 0;
        var atLineStart = true;

        void NewLine()
        {
            sb.Append('\n');
            atLineStart = true;
        }
        void WriteIndent()
        {
            if (!atLineStart) return;
            sb.Append(' ', indent * indentSize);
            atLineStart = false;
        }

        while (i < js.Length)
        {
            var c = js[i];
            // String / template literal: salin utuh.
            if (c == '"' || c == '\'' || c == '`')
            {
                WriteIndent();
                var quote = c;
                sb.Append(c);
                i++;
                while (i < js.Length)
                {
                    sb.Append(js[i]);
                    if (js[i] == '\\' && i + 1 < js.Length)
                    {
                        sb.Append(js[i + 1]);
                        i += 2;
                        continue;
                    }
                    if (js[i] == quote) { i++; break; }
                    i++;
                }
                continue;
            }
            // Komentar.
            if (c == '/' && i + 1 < js.Length && js[i + 1] == '/')
            {
                WriteIndent();
                while (i < js.Length && js[i] != '\n') sb.Append(js[i++]);
                NewLine();
                continue;
            }
            if (c == '/' && i + 1 < js.Length && js[i + 1] == '*')
            {
                WriteIndent();
                sb.Append("/*");
                i += 2;
                while (i + 1 < js.Length && !(js[i] == '*' && js[i + 1] == '/'))
                    sb.Append(js[i++]);
                if (i + 1 < js.Length) { sb.Append("*/"); i += 2; }
                NewLine();
                continue;
            }
            if (char.IsWhiteSpace(c)) { i++; continue; }
            switch (c)
            {
                case '{':
                    WriteIndent();
                    sb.Append('{');
                    indent++;
                    i++;
                    // Objek kosong {} tetap sebaris.
                    var j = i;
                    while (j < js.Length && char.IsWhiteSpace(js[j])) j++;
                    if (j < js.Length && js[j] == '}')
                    {
                        sb.Append('}');
                        indent--;
                        i = j + 1;
                    }
                    else NewLine();
                    break;
                case '}':
                    indent = Math.Max(0, indent - 1);
                    if (!atLineStart) NewLine();
                    WriteIndent();
                    sb.Append('}');
                    i++;
                    var k = i;
                    while (k < js.Length && char.IsWhiteSpace(js[k])) k++;
                    if (k < js.Length && (js[k] == ';' || js[k] == ',' || js[k] == ')'))
                    {
                        sb.Append(js[k]);
                        i = k + 1;
                    }
                    NewLine();
                    break;
                case ';':
                    WriteIndent();
                    sb.Append(';');
                    i++;
                    if (paren == 0) NewLine();
                    break;
                case ',':
                    WriteIndent();
                    sb.Append(',');
                    i++;
                    if (indent > 0 && paren == 0) NewLine();
                    break;
                case '(':
                    WriteIndent();
                    sb.Append('(');
                    paren++;
                    i++;
                    break;
                case ')':
                    WriteIndent();
                    sb.Append(')');
                    paren = Math.Max(0, paren - 1);
                    i++;
                    break;
                default:
                    WriteIndent();
                    // Salin run sampai pemisah struktural / spasi.
                    while (i < js.Length && !char.IsWhiteSpace(js[i])
                           && js[i] != '{' && js[i] != '}' && js[i] != ';'
                           && js[i] != ',' && js[i] != '(' && js[i] != ')'
                           && js[i] != '"' && js[i] != '\'' && js[i] != '`')
                    {
                        // Berhenti sebelum komentar.
                        if (js[i] == '/' && i + 1 < js.Length
                            && (js[i + 1] == '/' || js[i + 1] == '*'))
                            break;
                        sb.Append(js[i]);
                        i++;
                    }
                    // Satu spasi pemisah antar-token bila berikutnya token.
                    var n = i;
                    while (n < js.Length && char.IsWhiteSpace(js[n])) n++;
                    if (n < js.Length && js[n] != '{' && js[n] != '}'
                        && js[n] != ';' && js[n] != ',' && js[n] != '('
                        && js[n] != ')' && !atLineStart)
                        sb.Append(' ');
                    break;
            }
        }
        return sb.ToString().Trim() + "\n";
    }
}
