using System.Text.Json;
using System.Text.Json.Nodes;

namespace Mjr.Core;

/// <summary>
/// Registrasi host native messaging (bagian 3f) — bagian platform-netral
/// di Mjr.Core: pembangunan JSON manifest + resolusi path. Penulisan
/// registry Windows-nya ada di Mjr.Windows.NativeHostRegistration
/// (registry tidak boleh disentuh dari Mjr.Core yang dipakai Linux juga).
///
/// Manifest Chrome/Chromium: { name, description, path, type: "stdio",
/// allowed_origins: ["chrome-extension://&lt;id&gt;/", ...] }.
/// Manifest Firefox: { name, description, path, type: "stdio",
/// allowed_extensions: ["&lt;id firefox&gt;"] } — skema berbeda, jadi dua
/// file. ID ekstensi lahir dari Load Unpacked, jadi allowed_origins
/// memakai ID yang didaftarkan pengguna lewat jendela Ekstensi Browser
/// (settings <c>extension_host_ids</c>); dukung banyak ID.
///
/// Linux: hanya path manifest yang disiapkan di sini (tidak ada kode
/// registry di jalur Linux) — Chrome: ~/.config/google-chrome/
/// NativeMessagingHosts/, Chromium: ~/.config/chromium/
/// NativeMessagingHosts/, Firefox: ~/.mozilla/native-messaging-hosts/
/// (lihat laporan bagian 3). Penulisan manifest Linux berutang di
/// bagian 1/host.
/// </summary>
public static class ExtensionHostRegistration
{
    /// <summary>Nama host native messaging MJR (dipakai registry + manifest).</summary>
    public const string HostName = "com.mjrbrowser.host";

    /// <summary>Nama exe host (bagian 1). Path lengkapnya di-resolve dari settings atau folder app.</summary>
    public const string HostExeName = "Mjr.NativeHost.exe";

    /// <summary>ID add-on Firefox MJR (bagian 1); kosong = belum ditentukan, allowed_extensions ditulis kosong.</summary>
    public const string DefaultFirefoxId = "";

    /// <summary>Folder manifest + folder antrean di Windows: %LocalAppData%\MJR Browser. Linux: ~/.config/MJR Browser (provisional).</summary>
    public static string ManifestDirectory
    {
        get
        {
            if (OperatingSystem.IsWindows())
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "MJR Browser");
            return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                ".config", "MJR Browser");
        }
    }

    public static string ChromeManifestPath => Path.Combine(ManifestDirectory, HostName + ".json");
    public static string FirefoxManifestPath => Path.Combine(ManifestDirectory, HostName + ".firefox.json");

    /// <summary>Path manifest Linux (hanya komputasi path, tanpa IO): "chrome" | "chromium" | "firefox".</summary>
    public static string LinuxManifestPath(string browser)
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return browser.ToLowerInvariant() switch
        {
            "firefox" => Path.Combine(home, ".mozilla", "native-messaging-hosts", HostName + ".json"),
            "chromium" => Path.Combine(home, ".config", "chromium", "NativeMessagingHosts", HostName + ".json"),
            _ => Path.Combine(home, ".config", "google-chrome", "NativeMessagingHosts", HostName + ".json"),
        };
    }

    /// <summary>ID ekstensi Chromium valid: 32 huruf a–p (sama seperti ID Web Store / unpacked).</summary>
    public static bool IsValidExtensionId(string? id) =>
        id != null && ChromeExtensions.ParseWebStoreId(id) != null;

    /// <summary>Resolve path exe host: settings (bila file-nya ada) → folder exe app → null bila tidak ditemukan.</summary>
    public static string? ResolveHostExePath(MjrSettings settings)
    {
        if (!string.IsNullOrWhiteSpace(settings.ExtensionHostExePath)
            && File.Exists(settings.ExtensionHostExePath))
            return settings.ExtensionHostExePath;
        var besideApp = Path.Combine(AppContext.BaseDirectory, HostExeName);
        if (File.Exists(besideApp)) return besideApp;
        return null;
    }

    /// <summary>JSON manifest Chrome/Chromium untuk path host + daftar ID. ID invalid dibuang; daftar kosong = allowed_origins kosong.</summary>
    public static string BuildChromeManifestJson(string hostExePath, IEnumerable<string> extensionIds)
    {
        var origins = new JsonArray();
        foreach (var id in extensionIds)
        {
            if (IsValidExtensionId(id)) origins.Add("chrome-extension://" + id.Trim() + "/");
        }
        var manifest = new JsonObject
        {
            ["name"] = HostName,
            ["description"] = "MJR Browser native messaging host",
            ["path"] = hostExePath,
            ["type"] = "stdio",
            ["allowed_origins"] = origins,
        };
        return manifest.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
    }

    /// <summary>JSON manifest Firefox untuk path host + ID add-on Firefox (kosong = allowed_extensions kosong).</summary>
    public static string BuildFirefoxManifestJson(string hostExePath, string firefoxId)
    {
        var extensions = new JsonArray();
        if (!string.IsNullOrWhiteSpace(firefoxId)) extensions.Add(firefoxId.Trim());
        var manifest = new JsonObject
        {
            ["name"] = HostName,
            ["description"] = "MJR Browser native messaging host",
            ["path"] = hostExePath,
            ["type"] = "stdio",
            ["allowed_extensions"] = extensions,
        };
        return manifest.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
    }

    /// <summary>Hasil penulisan file manifest (tanpa registry).</summary>
    public sealed record ManifestWriteResult(bool Ok, string? Error, string? ChromePath, string? FirefoxPath);

    /// <summary>
    /// Tulis kedua file manifest (idempotent: isi yang sama ditulis ulang
    /// dengan hasil yang sama). Gagal bila exe host tidak ditemukan —
    /// pemanggil Windows lalu tidak menulis registry (tidak ada status
    /// terdaftar palsu).
    /// </summary>
    public static ManifestWriteResult WriteManifestFiles(MjrSettings settings)
    {
        var exePath = ResolveHostExePath(settings);
        if (exePath == null)
            return new(false, "Mjr.NativeHost.exe tidak ditemukan (di samping exe app atau di pengaturan).", null, null);
        try
        {
            Directory.CreateDirectory(ManifestDirectory);
            var chromeJson = BuildChromeManifestJson(exePath, settings.ExtensionHostIds);
            var firefoxJson = BuildFirefoxManifestJson(exePath, settings.ExtensionFirefoxId);
            File.WriteAllText(ChromeManifestPath, chromeJson);
            File.WriteAllText(FirefoxManifestPath, firefoxJson);
            return new(true, null, ChromeManifestPath, FirefoxManifestPath);
        }
        catch (Exception ex)
        {
            return new(false, "Gagal menulis manifest: " + ex.Message, null, null);
        }
    }

    /// <summary>
    /// Hapus file manifest yang ditulis MJR. File hanya dihapus bila isinya
    /// manifest MJR (field name == HostName); file asing di path itu tidak
    /// disentuh. Mengembalikan daftar path yang dihapus.
    /// </summary>
    public static List<string> RemoveManifestFiles()
    {
        var removed = new List<string>();
        foreach (var path in new[] { ChromeManifestPath, FirefoxManifestPath })
        {
            try
            {
                if (!File.Exists(path)) continue;
                var isOurs = false;
                try
                {
                    using var doc = JsonDocument.Parse(File.ReadAllText(path));
                    isOurs = doc.RootElement.TryGetProperty("name", out var n)
                        && n.GetString() == HostName;
                }
                catch { }
                if (!isOurs) continue;
                File.Delete(path);
                removed.Add(path);
            }
            catch { }
        }
        return removed;
    }
}
