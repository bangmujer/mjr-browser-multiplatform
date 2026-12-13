namespace Mjr.Core;

/// <summary>
/// File <c>extension-seen</c> MJR (bagian 3d, port dari upstream
/// crates/ipc/src/extension.rs <c>mark_seen</c>/<c>seen</c>/
/// <c>seen_browsers</c>): satu baris per browser, format
/// "browser\tversi" (versi boleh kosong untuk file lama yang hanya
/// berisi nama browser). Lokasi: folder profil/data MJR yang sama dengan
/// file settings — <see cref="DownloadPaths.AppDataFolder"/>
/// (Windows: %APPDATA%\MisterDownloadManager\extension-seen;
/// Linux: ~/.config/MisterDownloadManager/extension-seen).
/// Host (bagian 1) menulis file ini saat browser memulai host untuk
/// ekstensi; app hanya membacanya untuk status. Semua fungsi aman bila
/// file belum ada (kembalikan kosong) dan tidak pernah melempar.
/// </summary>
public static class ExtensionSeen
{
    public const string FileName = "extension-seen";

    public static string FilePath => Path.Combine(DownloadPaths.AppDataFolder, FileName);

    /// <summary>Apakah ada browser yang ekstensinya sudah mencapai app (file ada). Sama seperti upstream seen().</summary>
    public static bool Seen()
    {
        try { return File.Exists(FilePath); }
        catch { return false; }
    }

    /// <summary>Browser yang terlihat + versi ekstensinya (versi "" bila tidak diketahui). File belum ada = daftar kosong.</summary>
    public static List<(string Browser, string Version)> SeenBrowsers()
    {
        try
        {
            if (!File.Exists(FilePath)) return new();
            return ParseSeen(File.ReadAllText(FilePath));
        }
        catch
        {
            return new();
        }
    }

    /// <summary>Versi ekstensi yang terlihat untuk satu browser, atau null bila browser itu belum terlihat.</summary>
    public static string? VersionFor(string browser)
    {
        foreach (var (b, v) in SeenBrowsers())
        {
            if (string.Equals(b, browser, StringComparison.OrdinalIgnoreCase)) return v;
        }
        return null;
    }

    /// <summary>
    /// Tandai browser terlihat (port mark_seen). Nama browser kosong tidak
    /// pernah menulis (penyimpangan aman dari upstream, yang menulis baris
    /// kosong bila file belum ada). Entri yang sudah persis sama tidak
    /// ditulis ulang; versi baru untuk browser yang sama menggantikan
    /// baris lamanya. Kegagalan IO ditelan — penanda tidak boleh
    /// menjatuhkan host/app.
    /// </summary>
    public static void MarkSeen(string browser, string version)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(browser)) return;
            browser = browser.Trim();
            version = (version ?? "").Trim();
            var existed = File.Exists(FilePath);
            List<(string Browser, string Version)> lines = existed ? ParseSeen(File.ReadAllText(FilePath)) : new();
            if (existed && lines.Contains((browser, version))) return;
            lines.RemoveAll(l => string.Equals(l.Browser, browser, StringComparison.OrdinalIgnoreCase));
            lines.Add((browser, version));
            var text = string.Concat(lines.Select(l => l.Browser + "\t" + l.Version + "\n"));
            Directory.CreateDirectory(DownloadPaths.AppDataFolder);
            File.WriteAllText(FilePath, text);
        }
        catch
        {
            // Penanda gagal — host/app tetap jalan.
        }
    }

    /// <summary>Parse isi file extension-seen: baris kosong dilewati; baris tanpa tab = nama browser saja, versi "".</summary>
    public static List<(string Browser, string Version)> ParseSeen(string text)
    {
        var result = new List<(string Browser, string Version)>();
        foreach (var line in text.Split('\n'))
        {
            var trimmed = line.TrimEnd('\r');
            if (string.IsNullOrWhiteSpace(trimmed)) continue;
            var tab = trimmed.IndexOf('\t');
            if (tab >= 0) result.Add((trimmed[..tab], trimmed[(tab + 1)..]));
            else result.Add((trimmed, ""));
        }
        return result;
    }
}
