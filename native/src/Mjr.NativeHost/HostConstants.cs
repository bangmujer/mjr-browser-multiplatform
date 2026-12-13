namespace Mjr.NativeHost;

/// <summary>
/// Konstanta host + resolusi folder data MJR.
///
/// Folder data kanonis host (Windows): %LocalAppData%\MJR Browser\.
/// Di situlah folder antrean <c>extension-jobs\</c> tinggal. File
/// <c>extension-seen</c> TIDAK di sini: ia tinggal di folder data app
/// (lihat <see cref="LegacyAppDataFolder"/>) supaya jendela app membaca
/// file yang sama dengan yang ditulis host. Folder data MJR yang sudah
/// ada hari ini (Mjr.Core DownloadPaths) memakai %APPDATA%\MisterDownloadManager
/// untuk mjr_settings.json / antrean / riwayat; host TIDAK memindahkan
/// file-file itu — ia hanya MEMBACA dari sana sebagai kandidat lama
/// (lihat <see cref="LegacyDataFolders"/>), dan menulis artefak
/// host-nya sendiri di folder kanonis baru. Nama exe MJR di bawah
/// ini belum terbukti dari artefak publish (lihat README.md).
/// </summary>
public static class HostConstants
{
    /// <summary>Nama host native messaging BARU untuk MJR.</summary>
    public const string HostName = "com.mjrbrowser.host";

    /// <summary>Batas pesan native messaging, meniru mdm_ipc::MAX_MESSAGE upstream (1 MB).</summary>
    public const int MaxMessage = 1024 * 1024;

    /// <summary>Berapa lama host menunggu MJR Browser yang baru dibangunkan, meniru START_WAIT upstream (20 detik).</summary>
    public const int StartWaitSeconds = 20;

    /// <summary>Nama file penanda "ekstensi sudah menjangkau host", meniru crates/ipc/src/extension.rs (SEEN).</summary>
    public const string SeenFileName = "extension-seen";

    /// <summary>Subfolder antrean job ekstensi di dalam folder data kanonis.</summary>
    public const string JobFolderName = "extension-jobs";

    /// <summary>Nama file pengaturan MJR (MjrSettings.cs: mjr_settings.json, nama lama mdm_settings.json).</summary>
    public const string SettingsFileName = "mjr_settings.json";

    /// <summary>Nama file antrean unduhan MJR (DownloadPaths.QueueFile).</summary>
    public const string QueueFileName = "mjr_download_queue.json";

    /// <summary>Nama file riwayat unduhan MJR (DownloadPaths.HistoryFile).</summary>
    public const string HistoryFileName = "finallink_history.json";

    /// <summary>
    /// Override folder data khusus untuk pengujian lokal (tidak dipakai
    /// browser): bila variabel lingkungan ini berisi path, path itu yang
    /// dipakai sebagai folder data kanonis. Tidak ada rahasia di sini.
    /// </summary>
    public const string DataDirEnvVar = "MJR_HOST_DATA_DIR";

    /// <summary>Override path exe MJR khusus pengujian lokal (bila berisi path file yang ada).</summary>
    public const string BrowserExeEnvVar = "MJR_BROWSER_EXE";

    /// <summary>
    /// Folder data kanonis host. Tidak pernah melempar: bila resolusi
    /// gagal, kembalikan folder kerja saat ini supaya pemanggil tetap
    /// bisa menjawab aman (bukan crash).
    /// </summary>
    public static string DataFolder
    {
        get
        {
            try
            {
                var overrideDir = Environment.GetEnvironmentVariable(DataDirEnvVar);
                if (!string.IsNullOrWhiteSpace(overrideDir))
                {
                    return overrideDir.Trim();
                }

                string baseDir;
                if (OperatingSystem.IsWindows())
                {
                    baseDir = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                }
                else
                {
                    baseDir = Path.Combine(
                        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                        ".config");
                }

                if (string.IsNullOrWhiteSpace(baseDir))
                {
                    baseDir = Directory.GetCurrentDirectory();
                }

                return Path.Combine(baseDir, "MJR Browser");
            }
            catch
            {
                return Directory.GetCurrentDirectory();
            }
        }
    }

    /// <summary>
    /// Folder data app MJR yang sudah ada (Mjr.Core DownloadPaths.AppDataFolder):
    /// Windows %APPDATA%\MisterDownloadManager, Linux ~/.config/MisterDownloadManager.
    /// File <c>extension-seen</c> WAJIB tinggal di sini supaya jendela app
    /// (Mjr.Core ExtensionSeen) membaca file yang sama dengan yang ditulis
    /// host — sebelumnya host menulisnya di folder kanonis baru dan status
    /// "terlihat" tidak pernah cocok. Folder antrean job tetap di
    /// <see cref="DataFolder"/> (kontrak ExtensionJobPaths).
    /// </summary>
    public static string LegacyAppDataFolder
    {
        get
        {
            try
            {
                string baseDir;
                if (OperatingSystem.IsWindows())
                {
                    baseDir = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
                }
                else
                {
                    baseDir = Path.Combine(
                        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                        ".config");
                }

                if (string.IsNullOrWhiteSpace(baseDir))
                {
                    baseDir = Directory.GetCurrentDirectory();
                }

                return Path.Combine(baseDir, "MisterDownloadManager");
            }
            catch
            {
                return Path.Combine(Directory.GetCurrentDirectory(), "MisterDownloadManager");
            }
        }
    }

    /// <summary>Path file <c>extension-seen</c> kanonis (di folder data app, bukan folder kanonis host).</summary>
    public static string SeenFilePath => Path.Combine(LegacyAppDataFolder, SeenFileName);

    /// <summary>Folder antrean job ekstensi kanonis.</summary>
    public static string JobFolder => Path.Combine(DataFolder, JobFolderName);

    /// <summary>
    /// Folder data kandidat untuk PEMBACAAN (pengaturan/antrean/riwayat),
    /// kanonis dulu lalu lokasi lama Mjr.Core. Tidak ada folder yang
    /// dibuat oleh enumerasi ini; pembuat folder hanya saat menulis.
    /// </summary>
    public static IReadOnlyList<string> LegacyDataFolders
    {
        get
        {
            var folders = new List<string>();
            try
            {
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                void Add(string? folder)
                {
                    if (string.IsNullOrWhiteSpace(folder)) return;
                    if (seen.Add(folder)) folders.Add(folder);
                }

                Add(DataFolder);

                string roaming;
                string local;
                if (OperatingSystem.IsWindows())
                {
                    roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
                    local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                }
                else
                {
                    var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                    roaming = Path.Combine(home, ".config");
                    local = Path.Combine(home, ".local", "share");
                }

                Add(Path.Combine(roaming, "MJR Browser"));
                Add(Path.Combine(local, "MJR Browser"));
                // Lokasi Mjr.Core hari ini (DownloadPaths.AppDataFolder).
                Add(Path.Combine(roaming, "MisterDownloadManager"));
                Add(Path.Combine(local, "MisterDownloadManager"));
            }
            catch
            {
                // Abaikan: daftar kanonis saja sudah cukup untuk fallback aman.
            }

            if (folders.Count == 0)
            {
                folders.Add(DataFolder);
            }

            return folders;
        }
    }

    /// <summary>
    /// File data pertama yang ada, dicari di <see cref="LegacyDataFolders"/>
    /// untuk tiap nama dalam urutan yang diberikan; null bila tidak ada.
    /// Dipakai untuk membaca pengaturan/antrean/riwayat tanpa menebak
    /// satu lokasi saja. Tidak pernah melempar.
    /// </summary>
    public static string? FindFirstExistingFile(params string[] fileNames)
    {
        try
        {
            foreach (var folder in LegacyDataFolders)
            {
                foreach (var name in fileNames)
                {
                    var path = Path.Combine(folder, name);
                    if (File.Exists(path)) return path;
                }
            }
        }
        catch
        {
            // Fallback aman: tidak ada file.
        }

        return null;
    }

    /// <summary>
    /// Kandidat nama exe MJR Browser di samping host, dalam urutan coba.
    /// Nama pastinya (hasil publish Mjr.Windows) BELUM TERBUKTI — lihat
    /// README.md; main agent wajib mengonfirmasinya sebelum publish.
    /// </summary>
    public static IReadOnlyList<string> BrowserExeNames
    {
        get
        {
            if (OperatingSystem.IsWindows())
            {
                return new[] { "MJRBrowser.exe", "MjrBrowser.exe", "MJR Browser.exe" };
            }

            return new[] { "MJRBrowser", "MjrBrowser", "mjr-browser" };
        }
    }

    /// <summary>
    /// Path exe MJR Browser, bila dapat ditemukan: override lingkungan
    /// dulu, lalu di samping exe host. Null bila tidak ditemukan.
    /// Tidak pernah melempar.
    /// </summary>
    public static string? FindBrowserExe(string hostDirectory)
    {
        try
        {
            var overrideExe = Environment.GetEnvironmentVariable(BrowserExeEnvVar);
            if (!string.IsNullOrWhiteSpace(overrideExe) && File.Exists(overrideExe.Trim()))
            {
                return overrideExe.Trim();
            }

            if (!string.IsNullOrWhiteSpace(hostDirectory))
            {
                foreach (var name in BrowserExeNames)
                {
                    var candidate = Path.Combine(hostDirectory, name);
                    if (File.Exists(candidate)) return candidate;
                }
            }
        }
        catch
        {
            // Fallback aman: tidak ditemukan.
        }

        return null;
    }
}
