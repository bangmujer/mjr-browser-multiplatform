using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Mjr.Core;

/// <summary>
/// Penyimpanan rahasia lokal (kunci API AI, kata sandi, cookie).
/// Port flutter_secure_storage: Windows memakai DPAPI (ProtectedData,
/// lingkup pengguna saat ini); Linux memakai AES-256-GCM dengan kunci
/// acak 32 byte di file `mjr_secret_key` (mode 0600) — itu obfuskasi
/// tingkat berkas, bukan brankas sistem (Linux tidak punya brankas
/// universal); jujur dicatat, bukan diklaim setara Keychain/Keystore.
/// Nilai disimpan sebagai JSON { kunci: base64(iv+ciphertext) } di
/// `mjr_secrets.json` di folder data aplikasi.
/// </summary>
public static class SecretStore
{
    private static readonly object Lock = new();
    private static string SecretsPath => Path.Combine(DownloadPaths.AppDataFolder, "mjr_secrets.json");
    private static string LegacySecretsPath => Path.Combine(DownloadPaths.AppDataFolder, "mdm_secrets.json");
    private static string KeyPath => Path.Combine(DownloadPaths.AppDataFolder, "mjr_secret_key");
    private static string LegacyKeyPath => Path.Combine(DownloadPaths.AppDataFolder, "mdm_secret_key");
    private static Dictionary<string, string>? _cache;

    /// <summary>
    /// Nama kunci lama (v0.8.0) → baru (v0.8.1). Dimigrasikan sekali jalan
    /// saat berkas rahasia pertama kali dimuat (lihat LoadLocked).
    /// </summary>
    private static readonly (string Old, string New)[] _keyRenames =
    {
        ("mdm_ai_key", "mjr_ai_key"),
        ("mdm_passwords_v1", "mjr_passwords_v1"),
    };

    public static string? Get(string key)
    {
        lock (Lock)
        {
            var dict = LoadLocked();
            if (!dict.TryGetValue(key, out var cipherB64)) return null;
            try
            {
                var cipher = Convert.FromBase64String(cipherB64);
                return Decrypt(cipher);
            }
            catch
            {
                return null;
            }
        }
    }

    public static void Set(string key, string value)
    {
        lock (Lock)
        {
            var dict = LoadLocked();
            dict[key] = Convert.ToBase64String(Encrypt(value));
            SaveLocked(dict);
        }
    }

    public static void Delete(string key)
    {
        lock (Lock)
        {
            var dict = LoadLocked();
            if (dict.Remove(key)) SaveLocked(dict);
        }
    }

    private static Dictionary<string, string> LoadLocked()
    {
        if (_cache != null) return _cache;
        try
        {
            var path = SecretsPath;
            var migratedFile = false;
            if (!File.Exists(path) && File.Exists(LegacySecretsPath))
            {
                // Migrasi sekali jalan dari nama file lama (v0.8.0).
                path = LegacySecretsPath;
                migratedFile = true;
            }
            if (File.Exists(path))
            {
                var json = File.ReadAllText(path);
                _cache = JsonSerializer.Deserialize<Dictionary<string, string>>(json)
                    ?? new Dictionary<string, string>();
                var migratedKeys = MigrateKeys(_cache);
                if (migratedFile || migratedKeys)
                {
                    SaveLocked(_cache);
                    if (migratedFile) DownloadPaths.DeleteLegacyDataFile("mdm_secrets.json");
                }
                return _cache;
            }
        }
        catch { /* berkas rusak -> mulai kosong */ }
        _cache = new Dictionary<string, string>();
        return _cache;
    }

    /// <summary>Ubah nama kunci lama ke nama baru di dalam kamus (sekali jalan). True bila ada yang berubah.</summary>
    private static bool MigrateKeys(Dictionary<string, string> dict)
    {
        var changed = false;
        foreach (var (oldKey, newKey) in _keyRenames)
        {
            if (!dict.ContainsKey(newKey) && dict.TryGetValue(oldKey, out var v))
            {
                dict[newKey] = v;
                dict.Remove(oldKey);
                changed = true;
            }
        }
        return changed;
    }

    private static void SaveLocked(Dictionary<string, string> dict)
    {
        try
        {
            Directory.CreateDirectory(DownloadPaths.AppDataFolder);
            var tmp = SecretsPath + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(dict));
            File.Move(tmp, SecretsPath, overwrite: true);
            if (!OperatingSystem.IsWindows())
            {
                try { File.SetUnixFileMode(SecretsPath, UnixFileMode.UserRead | UnixFileMode.UserWrite); } catch { }
            }
        }
        catch { /* penyimpanan gagal -> nilai hanya di memori */ }
    }

    private static byte[] Encrypt(string plain)
    {
        var plainBytes = Encoding.UTF8.GetBytes(plain);
        if (OperatingSystem.IsWindows())
        {
            return ProtectedData.Protect(plainBytes, null, DataProtectionScope.CurrentUser);
        }
        var key = GetOrCreateKey();
        var nonce = RandomNumberGenerator.GetBytes(AesGcm.NonceByteSizes.MaxSize);
        var cipher = new byte[plainBytes.Length];
        var tag = new byte[AesGcm.TagByteSizes.MaxSize];
        using (var gcm = new AesGcm(key, AesGcm.TagByteSizes.MaxSize))
        {
            gcm.Encrypt(nonce, plainBytes, cipher, tag);
        }
        var out_ = new byte[nonce.Length + tag.Length + cipher.Length];
        nonce.CopyTo(out_, 0);
        tag.CopyTo(out_, nonce.Length);
        cipher.CopyTo(out_, nonce.Length + tag.Length);
        return out_;
    }

    private static string Decrypt(byte[] cipher)
    {
        if (OperatingSystem.IsWindows())
        {
            return Encoding.UTF8.GetString(ProtectedData.Unprotect(cipher, null, DataProtectionScope.CurrentUser));
        }
        var key = GetOrCreateKey();
        var nonceSize = AesGcm.NonceByteSizes.MaxSize;
        var tagSize = AesGcm.TagByteSizes.MaxSize;
        var nonce = cipher.AsSpan(0, nonceSize).ToArray();
        var tag = cipher.AsSpan(nonceSize, tagSize).ToArray();
        var body = cipher.AsSpan(nonceSize + tagSize).ToArray();
        var plain = new byte[body.Length];
        using (var gcm = new AesGcm(key, tagSize))
        {
            gcm.Decrypt(nonce, body, tag, plain);
        }
        return Encoding.UTF8.GetString(plain);
    }

    private static byte[] GetOrCreateKey()
    {
        try
        {
            if (File.Exists(KeyPath)) return Convert.FromBase64String(File.ReadAllText(KeyPath).Trim());
            if (File.Exists(LegacyKeyPath))
            {
                // Migrasi sekali jalan dari nama file kunci lama (v0.8.0).
                var legacyKey = Convert.FromBase64String(File.ReadAllText(LegacyKeyPath).Trim());
                try
                {
                    Directory.CreateDirectory(DownloadPaths.AppDataFolder);
                    File.WriteAllText(KeyPath, Convert.ToBase64String(legacyKey));
                    if (!OperatingSystem.IsWindows())
                    {
                        try { File.SetUnixFileMode(KeyPath, UnixFileMode.UserRead | UnixFileMode.UserWrite); } catch { }
                    }
                    File.Delete(LegacyKeyPath);
                }
                catch { }
                return legacyKey;
            }
        }
        catch { }
        var key = RandomNumberGenerator.GetBytes(32);
        try
        {
            Directory.CreateDirectory(DownloadPaths.AppDataFolder);
            File.WriteAllText(KeyPath, Convert.ToBase64String(key));
            if (!OperatingSystem.IsWindows())
            {
                try { File.SetUnixFileMode(KeyPath, UnixFileMode.UserRead | UnixFileMode.UserWrite); } catch { }
            }
        }
        catch { }
        return key;
    }
}
