namespace Mjr.NativeHost;

/// <summary>
/// Pembaca aturan capture dari file pengaturan MJR yang sudah ada.
/// Meniru CaptureRules::load upstream (membaca downloads.json
/// {"settings": {...}} di setiap hand-off) yang disesuaikan dengan
/// format MJR: MjrSettings.Load membaca mjr_settings.json (nama lama
/// mdm_settings.json) lewat DownloadPaths.ResolveDataPath. Karena
/// MjrSettings.cs hari ini tidak memuat field capture apa pun,
/// pembacaan ini bersifat DEFENSIF: file yang ada dibaca apa adanya,
/// field capture yang belum ada memakai default aman, dan file yang
/// hilang/rusak menghasilkan default penuh — host tidak pernah gagal
/// hanya karena pengaturan belum memuat aturan capture.
/// </summary>
public static class MjrSettingsReader
{
    /// <summary>Baca aturan capture dari file pengaturan pertama yang ditemukan (kanonis dulu, lalu lama).</summary>
    public static CaptureRules LoadCaptureRules()
    {
        var settingsPath = HostConstants.FindFirstExistingFile(
            HostConstants.SettingsFileName,
            "mdm_settings.json",
            "downloads.json");
        if (settingsPath == null) return new CaptureRules();

        try
        {
            return CaptureRules.ParseSettingsJson(File.ReadAllText(settingsPath));
        }
        catch
        {
            return new CaptureRules();
        }
    }

    /// <summary>Baca aturan capture dari satu path (untuk pengujian / override eksplisit).</summary>
    public static CaptureRules LoadCaptureRulesFrom(string? path)
    {
        if (path == null || !File.Exists(path)) return new CaptureRules();
        try
        {
            return CaptureRules.ParseSettingsJson(File.ReadAllText(path));
        }
        catch
        {
            return new CaptureRules();
        }
    }
}
