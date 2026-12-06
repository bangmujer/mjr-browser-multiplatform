namespace Mjr.Core;

/// <summary>
/// Folder unduhan + data app (port Dart downloadDir + _historyFile/_queueFile).
/// Desktop: file di folder Downloads user; antrean + riwayat JSON di folder
/// data app (%APPDATA% di Windows, ~/.config di Linux).
/// Android memakai jalurnya sendiri di Kotlin (penyimpanan eksternal /FinalLink).
/// </summary>
public static class DownloadPaths
{
    /// <summary>Folder tempat file hasil unduhan disimpan.</summary>
    public static string DownloadFolder
    {
        get
        {
            var downloads = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                "Downloads");
            var dir = Path.Combine(downloads, "MisterDownloadManager");
            Directory.CreateDirectory(dir);
            return dir;
        }
    }

    /// <summary>Folder data app (antrean + riwayat JSON + log debug).</summary>
    public static string AppDataFolder
    {
        get
        {
            string baseDir;
            if (OperatingSystem.IsWindows())
                baseDir = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            else
                baseDir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                    ".config");
            var dir = Path.Combine(baseDir, "MisterDownloadManager");
            Directory.CreateDirectory(dir);
            return dir;
        }
    }

    /// <summary>Antrean unduhan (nama file sama seperti Flutter).</summary>
    public static string QueueFile => Path.Combine(AppDataFolder, "mjr_download_queue.json");

    /// <summary>Riwayat unduhan (nama file sama seperti Flutter).</summary>
    public static string HistoryFile => Path.Combine(AppDataFolder, "finallink_history.json");

    /// <summary>Riwayat browser (v0.7.0, nama file sama seperti iOS; ikut backup tar.gz).</summary>
    public static string BrowserHistoryFile => Path.Combine(AppDataFolder, "mjr-browser-history.json");

    /// <summary>Daftar bacaan (v0.7.0, nama file sama seperti iOS; ikut backup tar.gz).</summary>
    public static string ReadingListFile => Path.Combine(AppDataFolder, "mjr-reading-list.json");

    /// <summary>
    /// Resolusi path baca file data: nama baru (mjr-*) dulu; kalau belum ada,
    /// coba nama lama (mdm-*) dari v0.8.0 — pemanggil lalu menyimpan ulang
    /// dengan nama baru (migrasi sekali jalan). Kalau keduanya belum ada,
    /// kembalikan nama baru (untuk tulis pertama kali).
    /// </summary>
    public static string ResolveDataPath(string newName, string oldName)
    {
        var dir = AppDataFolder;
        var path = Path.Combine(dir, newName);
        if (File.Exists(path)) return path;
        var oldPath = Path.Combine(dir, oldName);
        return File.Exists(oldPath) ? oldPath : path;
    }

    /// <summary>Hapus file data lama (mdm-*) setelah migrasi ke nama baru (best effort).</summary>
    public static void DeleteLegacyDataFile(string oldName)
    {
        try
        {
            var oldPath = Path.Combine(AppDataFolder, oldName);
            if (File.Exists(oldPath)) File.Delete(oldPath);
        }
        catch { }
    }

    /// <summary>
    /// Port Dart sanitizeName: buang karakter ilegal nama file, maks 120 karakter.
    /// (Dart mengganti dengan '_', di sini dibuang — hasil akhirnya sama-sama aman.)
    /// </summary>
    public static string SanitizeName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var n = new string(name.Where(c => !invalid.Contains(c)).ToArray()).Trim();
        if (n.Length == 0) n = "file";
        if (n.Length > 120) n = n[..120];
        return n;
    }

    /// <summary>Port Dart uniqueTargetPath: tambah " (n)" bila nama sudah dipakai.</summary>
    public static string UniqueTargetPath(string name)
    {
        var dir = DownloadFolder;
        var target = Path.Combine(dir, name);
        var n = 1;
        while (File.Exists(target))
        {
            var stem = Path.GetFileNameWithoutExtension(name);
            var ext = Path.GetExtension(name);
            target = Path.Combine(dir, $"{stem} ({n}){ext}");
            n++;
        }
        return target;
    }
}
