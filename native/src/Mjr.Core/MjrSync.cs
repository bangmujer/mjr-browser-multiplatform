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
        { "bookmarks", "passwords", "history", "tabs", "settings", "readingList" };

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

    public sealed class Client
    {
        private readonly HttpClient _http = new();
        public required string Endpoint { get; init; }
        public required string Token { get; init; }
        public required string Passphrase { get; init; }
        public required string DeviceId { get; init; }

        private HttpRequestMessage Req(HttpMethod method, string path)
        {
            var r = new HttpRequestMessage(method,
                Endpoint.TrimEnd('/') + path);
            r.Headers.Add("X-Sync-Token", Token);
            r.Headers.Add("X-Sync-Device", DeviceId);
            return r;
        }

        public async Task PushAsync(string collection, string plaintextJson,
            long version, CancellationToken ct = default)
        {
            var body = Encrypt(plaintextJson, Passphrase, version, DeviceId);
            using var req = Req(HttpMethod.Put, "/v1/collections/" + collection);
            req.Content = new StringContent(body, Encoding.UTF8, "application/json");
            using var resp = await _http.SendAsync(req, ct);
            resp.EnsureSuccessStatusCode();
        }

        public async Task<(string Plaintext, long Version, long UpdatedMs)?>
            PullAsync(string collection, CancellationToken ct = default)
        {
            using var req = Req(HttpMethod.Get, "/v1/collections/" + collection);
            using var resp = await _http.SendAsync(req, ct);
            if (resp.StatusCode == System.Net.HttpStatusCode.NotFound)
                return null;
            resp.EnsureSuccessStatusCode();
            var (plain, env) = Decrypt(
                await resp.Content.ReadAsStringAsync(ct), Passphrase);
            return (plain, env.Version, env.UpdatedAtUnixMs);
        }
    }

    /// <summary>Payload koleksi dari pengaturan lokal saat ini.</summary>
    public static string LocalPayload(string collection)
    {
        var s = MjrSettings.Load();
        return collection switch
        {
            "bookmarks" => JsonSerializer.Serialize(s.Bookmarks),
            "readingList" => File.Exists(DownloadPaths.ReadingListFile) ? File.ReadAllText(DownloadPaths.ReadingListFile) : "[]",
            "settings" => JsonSerializer.Serialize(new
            {
                s.UiLanguage, s.SidebarState, s.ShowBookmarksBar,
                s.DohProvider, s.ThemeVariant, s.InterfaceScale,
            }),
            _ => "[]",
        };
    }
}
