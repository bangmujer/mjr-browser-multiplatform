using System.Text.Json;

namespace Mjr.NativeHost;

/// <summary>
/// Log baris tunggal best-effort untuk unduhan yang diserahkan ke
/// browser (meniru log_line/left_line upstream: file
/// &lt;data&gt;/logs/mjr-native-host.log). Hanya untuk alasan
/// "diserahkan ke browser"; TIDAK PERNAH mencatat URL lengkap, cookie,
/// token, post body, atau nama/situs dari jendela privat (meniru
/// privasi left_line upstream). Kegagalan tulis ditelan.
/// </summary>
public static class HostLogger
{
    /// <summary>Tulis satu baris log "browser keeps ..." (tanpa detail privat).</summary>
    public static void LogLeft(string browser, string site, string name, string reason, bool isPrivate, string? dataFolder = null)
    {
        try
        {
            var line = LeftLine(browser, site, name, reason, isPrivate);
            AppendLine(line, dataFolder);
        }
        catch
        {
            // Log gagal bukan alasan host gagal.
        }
    }

    /// <summary>Baris log untuk unduhan yang diserahkan ke browser (meniru left_line upstream).</summary>
    public static string LeftLine(string browser, string site, string name, string reason, bool isPrivate)
    {
        var browserText = browser.Length == 0 ? "a browser" : browser;
        string what;
        if (isPrivate)
        {
            what = "a download from a private window";
        }
        else
        {
            var cleanName = UrlRules.Clean(name, 200);
            var cleanSite = UrlRules.Clean(site, 200);
            what = (cleanName.Trim().Length == 0, cleanSite.Trim().Length == 0) switch
            {
                (true, true) => "a download",
                (false, true) => cleanName,
                (true, false) => $"a download from {cleanSite}",
                (false, false) => $"{cleanName} from {cleanSite}",
            };
        }

        return $"browser integration: {browserText} keeps {what}: {reason}";
    }

    /// <summary>Baris log untuk pencarian kualitas video (meniru lookup_line upstream: hanya situs, bukan alamat).</summary>
    public static string LookupLine(string browser, string address, bool isPrivate, string state)
    {
        var browserText = browser.Length == 0 ? "a browser" : browser;
        var site = UrlRules.Clean(CaptureRules.HostOf(address), 200);
        var what = isPrivate
            ? "a video in a private window"
            : site.Trim().Length == 0
                ? "a video"
                : $"a video on {site}";
        return $"browser integration: {browserText} looked up the qualities of {what}: {UrlRules.Clean(state, 32)}";
    }

    public static void AppendLine(string message, string? dataFolder = null)
    {
        try
        {
            var folder = dataFolder ?? HostConstants.DataFolder;
            var dir = Path.Combine(folder, "logs");
            Directory.CreateDirectory(dir);
            var line = $"{DateTimeOffset.UtcNow:yyyy-MM-ddTHH:mm:ss.ffffffZ}  INFO mjr-native-host: {message}\n";
            File.AppendAllText(Path.Combine(dir, "mjr-native-host.log"), line);
        }
        catch
        {
            // Best effort.
        }
    }
}
