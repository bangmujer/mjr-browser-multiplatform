namespace Mjr.Core;

/// <summary>
/// HTTPS-Only (ronde 2, item F6a) — cerminan C# dari HttpsOnlyPolicy.kt.
/// Logika murni. Batas jujur yang sama: tidak ada API HTTPS-Only native
/// di CEF; yang ada hanyalah menaikkan navigasi frame utama http ke
/// https di titik masuk navigasi (Linux: CefBrowserView.Load) dan tidak
/// ada dialog fallback otomatis. Default mati (perilaku lama).
/// Pengecualian bawaan: localhost, .local, IP privat RFC 1918, host
/// tanpa titik — supaya situs inspeksi LAN (10.128.4.218) tidak rusak.
/// </summary>
public enum HttpsOnlyMode { Off, Upgrade }

public static class HttpsOnlyPolicy
{
    public static string? UpgradeUrl(string? url, bool enabled, IReadOnlySet<string>? exceptions = null)
    {
        if (!ShouldUpgrade(url, enabled, exceptions)) return url;
        try
        {
            var uri = new Uri(url!.Trim());
            var builder = new UriBuilder(uri) { Scheme = "https", Port = uri.IsDefaultPort ? -1 : uri.Port };
            return builder.Uri.ToString();
        }
        catch { return url; }
    }

    public static bool ShouldUpgrade(string? url, bool enabled, IReadOnlySet<string>? exceptions = null)
    {
        if (!enabled || string.IsNullOrWhiteSpace(url)) return false;
        var trimmed = url.Trim();
        if (!trimmed.StartsWith("http://", StringComparison.OrdinalIgnoreCase)) return false;
        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out var uri)) return false;
        var host = uri.Host;
        if (string.IsNullOrEmpty(host)) return false;
        if (IsExemptHost(host)) return false;
        if (IsExcepted(host, exceptions)) return false;
        return true;
    }

    public static bool IsExemptHost(string? host)
    {
        if (string.IsNullOrWhiteSpace(host)) return true;
        var h = host.Trim().ToLowerInvariant().TrimEnd('.');
        if (h == "localhost" || h == "127.0.0.1" || h == "[::1]" || h == "::1") return true;
        if (h.EndsWith(".local", StringComparison.Ordinal)) return true;
        if (!h.Contains('.')) return true;
        return IsPrivateIpv4(h);
    }

    private static bool IsPrivateIpv4(string host)
    {
        var parts = host.Split('.');
        if (parts.Length != 4) return false;
        var nums = new int[4];
        for (var i = 0; i < 4; i++)
        {
            if (!int.TryParse(parts[i], out nums[i]) || nums[i] < 0 || nums[i] > 255) return false;
        }
        if (nums[0] == 10) return true;
        if (nums[0] == 172 && nums[1] >= 16 && nums[1] <= 31) return true;
        if (nums[0] == 192 && nums[1] == 168) return true;
        if (nums[0] == 127) return true;
        return false;
    }

    public static bool IsExcepted(string host, IReadOnlySet<string>? exceptions)
    {
        if (exceptions == null) return false;
        var h = host.Trim().ToLowerInvariant().TrimEnd('.');
        foreach (var e in exceptions)
        {
            var clean = e.Trim().ToLowerInvariant().TrimEnd('.');
            if (clean.Length == 0) continue;
            if (h == clean || h.EndsWith("." + clean, StringComparison.Ordinal)) return true;
        }
        return false;
    }
}
