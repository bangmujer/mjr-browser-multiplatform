namespace Mjr.Core;

/// <summary>
/// Log debug seumur hidup: aktif kalau env MJR_DEBUG=1. Dipakai smoke
/// test headless (xvfb) + diagnosis di mesin user; tidak ada output
/// kalau mati (default).
///
/// Menulis ke DUA tempat: stdout (Console) + file
/// ~/.config/MisterDownloadManager/mjr-debug.log. File penting karena
/// stdout aplikasi GUI tidak selalu terlihat (WinExe di Windows, atau
/// stdout yang di-redirect/di-buffer); file selalu bisa dibaca setelah
/// proses mati. Semua tulis dibungkus try/catch — logging tidak boleh
/// menjatuhkan aplikasi.
/// </summary>
public static class MjrDebug
{
    public static bool Enabled { get; } =
        Environment.GetEnvironmentVariable("MJR_DEBUG") == "1";

    private static readonly object _lock = new();

    public static string? LogFilePath
    {
        get
        {
            try
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    "MisterDownloadManager", "mjr-debug.log");
            }
            catch
            {
                return null;
            }
        }
    }

    public static void Log(string message)
    {
        if (!Enabled) return;
        var line = $"[{DateTime.Now:HH:mm:ss}] {message}";
        try
        {
            Console.WriteLine("[MJR] " + message);
            Console.Out.Flush();
        }
        catch
        {
            // Konsol tidak tersedia (WinExe) — lanjut ke file.
        }
        try
        {
            var path = LogFilePath;
            if (path != null)
            {
                lock (_lock)
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                    File.AppendAllText(path, line + Environment.NewLine);
                }
            }
        }
        catch
        {
            // Logging tidak boleh menjatuhkan aplikasi.
        }
    }
}
