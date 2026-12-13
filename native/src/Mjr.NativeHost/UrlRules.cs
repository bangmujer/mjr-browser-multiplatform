using System.Net;

namespace Mjr.NativeHost;

/// <summary>
/// Validasi alamat/header/proxy/subtitle dari pesan browser, meniru
/// helper-helper di crates/nmhost/src/main.rs (downloadable,
/// web_header, browser_proxy, clean_subs, google_account) dan
/// batas lokal di capture.rs (is_local / web_target_allowed).
/// Semua fungsi murni dan tidak pernah melempar untuk input
/// sembarangan: input yang tidak valid menghasilkan null/false.
/// </summary>
public static class UrlRules
{
    /// <summary>Batas panjang alamat page yang diambil (meniru PAGE_MAX upstream, 8192).</summary>
    public const int PageMax = 8192;

    /// <summary>Batas panjang script PAC proxy yang diambil (meniru PAC_MAX upstream, 256 KB).</summary>
    public const int PacMax = 256 * 1024;

    /// <summary>Batas panjang judul yang diteruskan (meniru TITLE_MAX upstream, 300 karakter).</summary>
    public const int TitleMax = 300;

    /// <summary>Batas panjang token lookup yang diambil (meniru TOKEN_MAX upstream, 128).</summary>
    public const int TokenMax = 128;

    /// <summary>Maksimal subtitle eksternal yang diteruskan (meniru clean_subs upstream, 32).</summary>
    public const int MaxSubs = 32;

    /// <summary>Apakah URL ini dapat diunduh MJR: http/https/ftp/ftps (meniru downloadable upstream).</summary>
    public static bool Downloadable(string? url)
    {
        if (string.IsNullOrEmpty(url)) return false;
        return url.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
            || url.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
            || url.StartsWith("ftp://", StringComparison.OrdinalIgnoreCase)
            || url.StartsWith("ftps://", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Apakah URL ini magnet: (meniru is_magnet upstream, dipakai hanya untuk permintaan eksplisit).</summary>
    public static bool IsMagnet(string? url) =>
        !string.IsNullOrEmpty(url) && url.StartsWith("magnet:", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Alamat web yang layak untuk header (http/https, tanpa spasi atau
    /// karakter kontrol, maks 8 KB) — meniru web_header upstream.
    /// Kembalikan null bila tidak layak.
    /// </summary>
    public static string? WebHeader(string? value)
    {
        if (value == null) return null;
        var trimmed = value.Trim();
        if (!trimmed.StartsWith("http://", StringComparison.Ordinal)
            && !trimmed.StartsWith("https://", StringComparison.Ordinal))
        {
            return null;
        }

        if (trimmed.Length > 8192) return null;
        if (trimmed.Any(c => char.IsWhiteSpace(c) || char.IsControl(c))) return null;
        return trimmed;
    }

    /// <summary>
    /// Proxy browser yang dapat dipakai app (meniru browser_proxy
    /// upstream): scheme http/https/socks4/socks5/socks5h, host nama/IP
    /// (IPv6 dalam kurung), port &gt; 0, tanpa path sesudah port.
    /// Kembalikan null bila bentuknya tidak dapat dipakai.
    /// </summary>
    public static string? BrowserProxy(string? value)
    {
        if (value == null) return null;
        var text = value.Trim();
        var schemeEnd = text.IndexOf("://", StringComparison.Ordinal);
        if (schemeEnd < 0) return null;
        var scheme = text[..schemeEnd];
        if (scheme is not ("http" or "https" or "socks4" or "socks5" or "socks5h")) return null;

        var rest = text[(schemeEnd + 3)..];
        var colon = rest.LastIndexOf(':');
        if (colon < 0) return null;
        var host = rest[..colon];
        var portText = rest[(colon + 1)..];
        if (!ushort.TryParse(portText, out var port) || port == 0) return null;

        bool hostOk;
        if (host.StartsWith('[') && host.EndsWith(']'))
        {
            var inner = host[1..^1];
            hostOk = inner.Length != 0
                && inner.All(c => Uri.IsHexDigit(c) || c == ':' || c == '.');
        }
        else
        {
            hostOk = host.Length != 0 && host.Length <= 253
                && host.All(c => char.IsLetterOrDigit(c) || c == '.' || c == '-');
        }

        return hostOk ? $"{scheme}://{host}:{port}" : null;
    }

    /// <summary>Potong string menjadi satu baris bersih maks N karakter (meniru clean upstream).</summary>
    public static string Clean(string? value, int max)
    {
        if (string.IsNullOrEmpty(value)) return string.Empty;
        var cleaned = new string(value.Select(c => char.IsControl(c) ? ' ' : c).ToArray());
        return cleaned.Length <= max ? cleaned : cleaned[..max];
    }

    /// <summary>
    /// Subtitle eksternal yang valid dan dibatasi (meniru clean_subs
    /// upstream): URL http(s) saja, alamat lokal/jaringan lokal hanya
    /// bila page-nya sendiri lokal, maks 32 entri. Field teks
    /// dipotong (lang 32, name 120, ext 12 huruf kecil).
    /// </summary>
    public static List<SubIn> CleanSubs(IReadOnlyList<SubIn> subs, string page)
    {
        var result = new List<SubIn>();
        foreach (var sub in subs)
        {
            var url = WebHeader(sub.Url);
            if (url == null) continue;
            if (!WebTargetAllowed(url, page)) continue;

            string? Field(string? field, int max)
            {
                if (field == null) return null;
                var trimmed = field.Trim();
                if (trimmed.Length == 0) return null;
                return Clean(trimmed, max);
            }

            result.Add(new SubIn
            {
                Url = url,
                Lang = Field(sub.Lang, 32),
                Name = Field(sub.Name, 120),
                Ext = Field(sub.Ext, 12)?.ToLowerInvariant(),
                Referer = WebHeader(sub.Referer),
                Origin = WebHeader(sub.Origin),
            });

            if (result.Count >= MaxSubs) break;
        }

        return result;
    }

    /// <summary>Apakah target web mematuhi batas jaringan lokal (meniru web_target_allowed).</summary>
    public static bool WebTargetAllowed(string target, string? page)
    {
        if (!Uri.TryCreate(target, UriKind.Absolute, out var targetUri)) return false;
        if (targetUri.Scheme is not ("http" or "https")) return false;
        if (!IsLocalUri(targetUri)) return true;

        if (page == null) return false;
        if (!Uri.TryCreate(page, UriKind.Absolute, out var pageUri)) return false;
        return IsLocalUri(pageUri);
    }

    /// <summary>Apakah URI berada di komputer/jaringan lokal (meniru is_local upstream, versi ringkas).</summary>
    public static bool IsLocalUri(Uri uri)
    {
        var host = uri.Host.TrimEnd('.').ToLowerInvariant();
        if (host is "localhost" || host.EndsWith(".localhost", StringComparison.Ordinal))
        {
            return true;
        }

        if (!IPAddress.TryParse(host, out var address)) return false;
        if (address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6
            && address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        if (address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork)
        {
            var bytes = address.GetAddressBytes();
            // Loopback 127/8, privat 10/8 + 172.16/12 + 192.168/16,
            // link-local 169.254/16, unspecified 0.0.0.0.
            if (bytes[0] == 127 || bytes[0] == 0) return true;
            if (bytes[0] == 10) return true;
            if (bytes[0] == 172 && bytes[1] >= 16 && bytes[1] <= 31) return true;
            if (bytes[0] == 192 && bytes[1] == 168) return true;
            if (bytes[0] == 169 && bytes[1] == 254) return true;
            return false;
        }

        // IPv6: loopback, unspecified, unique-local fc00::/7, link-local fe80::/10.
        if (IPAddress.IsLoopback(address)) return true;
        if (address.Equals(IPAddress.IPv6None)) return true;
        var v6 = address.GetAddressBytes();
        if (v6.Length == 16)
        {
            if ((v6[0] & 0xFE) == 0xFC) return true;
            if ((v6[0] == 0xFE) && ((v6[1] & 0xC0) == 0x80)) return true;
        }

        return false;
    }

    /// <summary>Nama file unduhan: nama dari browser (tanpa folder) atau bagian akhir URL (meniru file_name_of upstream).</summary>
    public static string FileNameOf(HostMessage message)
    {
        string? fromBrowser = null;
        if (message.Filename != null)
        {
            var last = message.Filename.Split('\\', '/').LastOrDefault();
            if (!string.IsNullOrEmpty(last)) fromBrowser = last;
        }

        if (fromBrowser != null) return fromBrowser;

        var beforeQuery = message.Url.Split('?', '#')[0];
        return beforeQuery.Split('/').LastOrDefault() ?? string.Empty;
    }

    /// <summary>
    /// Token lookup yang diambil: dipotong spasi, kosong/dll &gt; TOKEN_MAX ditolak
    /// (meniru penutup token di menu_command upstream).
    /// </summary>
    public static string? CleanToken(string? token)
    {
        if (token == null) return null;
        var trimmed = token.Trim();
        return trimmed.Length != 0 && trimmed.Length <= TokenMax ? trimmed : null;
    }

    /// <summary>Judul yang diambil: dipotong spasi, kosong ditolak, maks TITLE_MAX karakter.</summary>
    public static string? CleanTitle(string? title)
    {
        if (title == null) return null;
        var trimmed = title.Trim();
        if (trimmed.Length == 0) return null;
        return trimmed.Length <= TitleMax ? trimmed : trimmed[..TitleMax];
    }
}
