using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Mjr.Core;

/// <summary>
/// MJR Sync (v0.8.13, keputusan Ruslim 2026-12-15): sync antar
/// perangkat MJR lewat Cloudflare Worker + R2, enkripsi ujung-ke-
/// ujung passphrase pengguna (PBKDF2-HMAC-SHA256 + AES-GCM, pola
/// BackupRestore). Server hanya menyimpan ciphertext.
/// Protokol (didokumentasikan di sync-worker/README.md):
///   PUT /v1/collections/{name}  header X-Sync-Token, X-Sync-Version
///   GET /v1/collections/{name}
///   GET /v1/meta
/// Konflik last-write-wins per koleksi (versi + timestamp).
/// Koleksi: bookmarks, passwords, history, tabs, settings, readingList.
/// </summary>
public static class MjrSync
{
    public static readonly string[] Collections =
        { "bookmarks", "passwords", "history", "tabs", "settings", "reading-list" };
    public const string DefaultEndpoint =
        "https://mjr-sync.bangmujer20.workers.dev";

    public sealed record Envelope(long Version, long UpdatedAtUnixMs,
        string DeviceId, string CiphertextBase64, string SaltBase64);

    public static string Encrypt(string plaintextJson, string passphrase,
        long version, string deviceId)
    {
        var salt = RandomNumberGenerator.GetBytes(16);
        var key = Rfc2898DeriveBytes.Pbkdf2(passphrase, salt, 210_000,
            HashAlgorithmName.SHA256, 32);
        var blob = BackupCrypto.SealAesGcm(
            Encoding.UTF8.GetBytes(plaintextJson), key);
        var env = new Envelope(version,
            DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), deviceId,
            Convert.ToBase64String(blob), Convert.ToBase64String(salt));
        return JsonSerializer.Serialize(env);
    }

    public static (string Plaintext, Envelope Env) Decrypt(
        string envelopeJson, string passphrase)
    {
        var env = JsonSerializer.Deserialize<Envelope>(envelopeJson)
            ?? throw new InvalidOperationException("Envelope sync rusak.");
        var salt = Convert.FromBase64String(env.SaltBase64);
        var key = Rfc2898DeriveBytes.Pbkdf2(passphrase, salt, 210_000,
            HashAlgorithmName.SHA256, 32);
        var plain = BackupCrypto.OpenAesGcm(
            Convert.FromBase64String(env.CiphertextBase64), key);
        return (Encoding.UTF8.GetString(plain), env);
    }

    /// <summary>Last-write-wins: remote menang bila versi lebih
    /// tinggi, atau versi sama dan timestamp lebih baru.</summary>
    public static bool RemoteWins(long localVersion, long localUpdatedMs,
        long remoteVersion, long remoteUpdatedMs) =>
        remoteVersion > localVersion
        || (remoteVersion == localVersion && remoteUpdatedMs > localUpdatedMs);

    /// <summary>Blob biner produksi: salt16 + AES-GCM(nonce12+ct+tag16).</summary>
    public static byte[] EncryptBlob(string plaintextJson, string passphrase)
    {
        var salt = RandomNumberGenerator.GetBytes(16);
        var key = Rfc2898DeriveBytes.Pbkdf2(passphrase, salt, 210_000,
            HashAlgorithmName.SHA256, 32);
        var sealed_ = BackupCrypto.SealAesGcm(
            Encoding.UTF8.GetBytes(plaintextJson), key);
        return salt.Concat(sealed_).ToArray();
    }

    public static string DecryptBlob(byte[] blob, string passphrase)
    {
        if (blob.Length < 44) throw new InvalidDataException("Payload sync rusak.");
        var salt = blob[..16];
        var key = Rfc2898DeriveBytes.Pbkdf2(passphrase, salt, 210_000,
            HashAlgorithmName.SHA256, 32);
        return Encoding.UTF8.GetString(
            BackupCrypto.OpenAesGcm(blob[16..], key));
    }

    /// <summary>Client API Worker produksi (mjr-sync.bangmujer20.workers.dev):
    /// POST /pair, GET/PUT /sync/:collection body biner,
    /// Authorization Bearer, X-MJR-Base-Version, konflik 409.</summary>
    public sealed class Client : IDisposable
    {
        private readonly HttpClient _http = new(new HttpClientHandler { AllowAutoRedirect = false });
        public void Dispose() => _http.Dispose();
        public static string ValidateEndpoint(string endpoint)
        {
            var result = endpoint.Trim().TrimEnd('/');
            if (!Uri.TryCreate(result, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps
                || uri.UserInfo.Length != 0 || uri.Query.Length != 0 || uri.Fragment.Length != 0)
                throw new ArgumentException("Endpoint sync harus URL HTTPS tanpa kredensial, query atau fragment.");
            return result;
        }
        public required string Endpoint { get; init; }
        public string Token { get; set; } = "";
        public required string Passphrase { get; init; }

        public async Task<(string DeviceId, string Token)> PairAsync(
            string deviceName, CancellationToken ct = default)
        {
            using var resp = await _http.PostAsync(
                ValidateEndpoint(Endpoint) + "/pair",
                new StringContent(JsonSerializer.Serialize(
                    new { deviceName }), Encoding.UTF8, "application/json"), ct);
            resp.EnsureSuccessStatusCode();
            var doc = JsonDocument.Parse(
                await resp.Content.ReadAsStringAsync(ct));
            Token = doc.RootElement.GetProperty("token").GetString() ?? "";
            return (doc.RootElement.GetProperty("deviceId").GetString() ?? "",
                Token);
        }

        private HttpRequestMessage Req(HttpMethod method, string path)
        {
            var r = new HttpRequestMessage(method,
                ValidateEndpoint(Endpoint) + path);
            r.Headers.Add("Authorization", "Bearer " + Token);
            return r;
        }

        public long LastPushedVersion { get; private set; }
        /// <summary>Push; false = konflik 409 (tarik dulu lalu gabung).</summary>
        public async Task<bool> PushAsync(string collection,
            string plaintextJson, long baseVersion,
            CancellationToken ct = default)
        {
            using var req = Req(HttpMethod.Put, "/sync/" + collection);
            req.Headers.Add("X-MJR-Base-Version", baseVersion.ToString());
            req.Content = new ByteArrayContent(
                EncryptBlob(plaintextJson, Passphrase));
            req.Content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/octet-stream");
            using var resp = await _http.SendAsync(req, ct);
            if (resp.StatusCode == System.Net.HttpStatusCode.Conflict)
                return false;
            resp.EnsureSuccessStatusCode();
            LastPushedVersion = 0;
            if (resp.Headers.TryGetValues("X-MJR-Version", out var values) && long.TryParse(values.FirstOrDefault(), out var header))
                LastPushedVersion = header;
            else
            {
                try
                {
                    using var response = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
                    if (response.RootElement.TryGetProperty("version", out var v) && v.TryGetInt64(out var parsed)) LastPushedVersion = parsed;
                }
                catch (JsonException) { /* Version unknown: do not infer it. */ }
            }
            return true;
        }

        public async Task<(string Plaintext, long Version)?> PullAsync(
            string collection, CancellationToken ct = default)
        {
            using var req = Req(HttpMethod.Get, "/sync/" + collection);
            using var resp = await _http.SendAsync(req, ct);
            if (resp.StatusCode == System.Net.HttpStatusCode.NotFound)
                return null;
            resp.EnsureSuccessStatusCode();
            var version = resp.Headers.TryGetValues("X-MJR-Version", out var v)
                ? long.Parse(v.First()) : 0;
            var blob = await resp.Content.ReadAsByteArrayAsync(ct);
            return (DecryptBlob(blob, Passphrase), version);
        }
    }

    /// <summary>Payload koleksi dari pengaturan lokal saat ini.</summary>
    public static string LocalPayload(string collection)
    {
        var s = MjrSettings.Load();
        return collection switch
        {
            "bookmarks" => JsonSerializer.Serialize(s.Bookmarks),
            "reading-list" => File.Exists(DownloadPaths.ReadingListFile) ? File.ReadAllText(DownloadPaths.ReadingListFile) : "[]",
            "settings" => JsonSerializer.Serialize(new
            {
                s.UiLanguage, s.SidebarState, s.ShowBookmarksBar,
                s.DohProvider, s.ThemeVariant, s.InterfaceScale,
            }),
            _ => "[]",
        };
    }
}
