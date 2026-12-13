using System.Net;

namespace Mjr.Core;

/// <summary>Endpoint proxy yang sudah divalidasi (host + port + jenis).</summary>
public sealed record MjrProxyEndpoint(string Host, int Port, bool IsSocks);

/// <summary>
/// Resolusi konfigurasi proxy dari pengaturan pengguna (port Android
/// MjrProxy.kt Batch B). Murni (tanpa I/O) supaya bisa dipakai semua
/// klien HTTP internal tanpa jaringan:
/// proxy MATI atau host kosong / port di luar 1-65535 = langsung
/// (null) — pemanggil TIDAK boleh memakai proxy sebagian. Proxy NYALA
/// = semua koneksi pemanggil lewat proxy; kegagalan proxy HARUS
/// diteruskan sebagai error, tidak pernah fallback diam-diam ke
/// koneksi langsung. Tidak ada bypass list.
/// </summary>
public static class MjrProxy
{
    /// <summary>"SOCKS5"/"SOCKS" (apa pun kapitalisasinya) = SOCKS; sisanya = HTTP.</summary>
    public static bool IsSocksType(string type)
    {
        var t = type.Trim().ToUpperInvariant();
        return t == "SOCKS5" || t == "SOCKS";
    }

    public static bool IsValidPort(int port) => port is >= 1 and <= 65535;

    /// <summary>Endpoint proxy, atau null bila proxy mati/tidak valid.</summary>
    public static MjrProxyEndpoint? Resolve(bool enabled, string host, int port, string type)
    {
        if (!enabled) return null;
        var h = host.Trim();
        if (h.Length == 0 || !IsValidPort(port)) return null;
        return new MjrProxyEndpoint(h, port, IsSocksType(type));
    }

    /// <summary>Resolusi dari <see cref="ProxySettings"/> yang tersimpan.</summary>
    public static MjrProxyEndpoint? Resolve(ProxySettings settings) =>
        Resolve(settings.Enabled, settings.Host, settings.Port,
            settings.Type == ProxyType.Socks5 ? "SOCKS5" : "HTTP");

    /// <summary>
    /// URL aturan proxy (skema "http://" / "socks://"; host IPv6 tanpa
    /// kurung dibungkus kurung supaya memenuhi sintaks RFC 3986).
    /// </summary>
    public static string ProxyRuleUrl(string host, int port, bool socks)
    {
        var h = host.Trim();
        var bracketed = h.Contains(':') && !h.StartsWith('[') ? "[" + h + "]" : h;
        return (socks ? "socks" : "http") + "://" + bracketed + ":" + port;
    }
}

/// <summary>
/// Handler HttpClient yang memakai proxy HTTP dari pengaturan (dibaca
/// segar tiap pemanggilan, supaya toggle langsung berlaku di AiClient
/// berikutnya). BATAS JUJUR: <see cref="HttpClientHandler"/>/.NET
/// tidak mendukung proxy SOCKS — proxy SOCKS5 yang aktif TIDAK
/// diterjemahkan menjadi proxy HTTP di sini; pemanggil WAJIB memanggil
/// <see cref="EnsureHttpClientSupported"/> dulu supaya SOCKS gagal
/// dengan pesan yang jelas, bukan fallback diam-diam ke langsung.
/// Bila tidak ada proxy MJR, handler polos (default sistem) dipakai,
/// sama seperti sebelumnya.
/// </summary>
public static class MjrProxyHttp
{
    /// <summary>True bila proxy SOCKS5 yang valid sedang aktif (tidak didukung klien HTTP .NET).</summary>
    public static bool CurrentRequiresSocks()
    {
        var endpoint = MjrProxy.Resolve(MjrSettings.Load().Proxy);
        return endpoint is { IsSocks: true };
    }

    /// <summary>Gagal dengan pesan jelas bila proxy SOCKS5 aktif; selain itu tidak melakukan apa-apa.</summary>
    public static void EnsureHttpClientSupported()
    {
        if (CurrentRequiresSocks())
        {
            throw new InvalidOperationException(
                "Proxy SOCKS5 aktif, tetapi klien HTTP desktop (.NET) tidak mendukung proxy SOCKS. " +
                "Matikan proxy atau pakai proxy HTTP agar AI bisa terhubung (proxy CEF untuk browsing tetap jalan).");
        }
    }

    /// <summary>Handler untuk HttpClient baru: proxy HTTP MJR bila aktif, selain itu handler polos.</summary>
    public static HttpClientHandler CreateHandler()
    {
        var handler = new HttpClientHandler();
        var endpoint = MjrProxy.Resolve(MjrSettings.Load().Proxy);
        if (endpoint is { IsSocks: false })
        {
            handler.Proxy = new WebProxy(MjrProxy.ProxyRuleUrl(endpoint.Host, endpoint.Port, socks: false));
            handler.UseProxy = true;
        }
        return handler;
    }

    /// <summary>HttpClient baru dengan handler proxy MJR (HTTP saja) + timeout yang diminta.</summary>
    public static HttpClient CreateClient(TimeSpan timeout) =>
        new(CreateHandler()) { Timeout = timeout };
}
