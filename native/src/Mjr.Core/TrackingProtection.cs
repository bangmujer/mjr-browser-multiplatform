namespace Mjr.Core;

/// <summary>
/// Perlindungan pelacakan (ronde 2, item F6b) — cerminan C# dari
/// TrackingProtection.kt. Logika murni; daftar host sama (inti) dengan
/// tracking-protection.js. Di desktop, mekanisme yang tersambung hari
/// ini adalah userscript tracking-protection.js (fetch/XHR/sendBeacon)
/// lewat flag BuildInjectionScript — handler request CEF
/// (CefRequestHandler) BELUM ada di MjrClient, jadi pemblokiran
/// subresource tingkat CEF masih berutang dan TIDAK diklaim di sini.
/// Mode Standar = perilaku lama; mode Ketat memaksa adblock ikut
/// terinjeksikan dan menonaktifkan cookie pihak ketiga di CEF hanya
/// bila handler/pref itu kelak ditambah — hari ini flag Ketat hanya
/// mengendalikan injeksi JS + (Android) shouldInterceptRequest.
/// </summary>
public static class TrackingProtection
{
    public static readonly HashSet<string> TrackerHosts = new(StringComparer.OrdinalIgnoreCase)
    {
        "doubleclick.net",
        "googlesyndication.com",
        "google-analytics.com",
        "googletagmanager.com",
        "googleadservices.com",
        "connect.facebook.net",
        "facebook.net",
        "analytics.twitter.com",
        "hotjar.com",
        "segment.io",
        "mixpanel.com",
        "matomo.cloud",
        "scorecardresearch.com",
        "quantserve.com",
        "criteo.com",
        "adsrvr.org",
    };

    public static bool IsTrackerHost(string? host)
    {
        if (string.IsNullOrWhiteSpace(host)) return false;
        var h = host.Trim().ToLowerInvariant().TrimEnd('.');
        foreach (var t in TrackerHosts)
        {
            if (h == t || h.EndsWith("." + t, StringComparison.Ordinal)) return true;
        }
        return false;
    }

    public static bool IsTrackerUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url)) return false;
        if (!Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri)) return false;
        return IsTrackerHost(uri.Host);
    }

    /// <summary>Keputusan blokir subresource (frame utama tidak pernah diblokir).</summary>
    public static bool ShouldBlockRequest(string? url, bool isForMainFrame, bool strict)
    {
        if (!strict) return false;
        if (isForMainFrame) return false;
        return IsTrackerUrl(url);
    }

    /// <summary>Adblock ikut terinjeksikan bila saklarnya nyala ATAU mode Ketat.</summary>
    public static bool AdblockInjected(bool adblockBuiltinEnabled, bool strict) =>
        adblockBuiltinEnabled || strict;
}
