namespace Mjr.Core;

/// <summary>Jenis proxy (port iOS Models.swift: HTTP | SOCKS).</summary>
public enum ProxyType { Http, Socks5 }

/// <summary>
/// Pengaturan proxy + DNS kustom (Batch C, port iOS Models.swift):
/// proxyEnabled / proxyHost / proxyPort (8080) / proxyType.
/// DNS kustom HANYA tersimpan — mesin browser (CEF/WebView) memakai
/// DNS sistem, tidak bisa di-override per aplikasi (batas jujur,
/// sama seperti catatan di UI iOS).
/// </summary>
/// Profil proxy tersimpan (port iOS v1.3.51 daftar proxy + ganti cepat).
public sealed class ProxyProfile
{
    public string Name { get; set; } = "";
    public string Host { get; set; } = "";
    public int Port { get; set; } = 8080;
    public ProxyType Type { get; set; } = ProxyType.Http;
    public override string ToString() => Name + " — " + Host + ":" + Port + " (" + Type + ")";
    public bool Matches(string host, int port, ProxyType type) =>
        string.Equals(Host.Trim(), host.Trim(), StringComparison.OrdinalIgnoreCase) && Port == port && Type == type;
    public static bool IsValid(string host, int port, ProxyType type)
    {
        if (!Enum.IsDefined(type) || !MjrProxy.IsValidPort(port) || string.IsNullOrWhiteSpace(host)
            || host.Trim().Any(c => char.IsWhiteSpace(c) || "/@?#".Contains(c) || c == '\\')) return false;
        return Uri.TryCreate(MjrProxy.ProxyRuleUrl(host, port, false), UriKind.Absolute, out var uri)
            && uri.HostNameType != UriHostNameType.Unknown && uri.Port == port;
    }
}

public sealed class ProxySettings
{
    public bool Enabled { get; set; }
    public string Host { get; set; } = "";
    public int Port { get; set; } = 8080;
    public ProxyType Type { get; set; } = ProxyType.Http;
    /// <summary>DNS kustom, dipisah koma (mis. "1.1.1.1, 8.8.8.8") — hanya tersimpan.</summary>
    public string CustomDns { get; set; } = "";

    /// <summary>Nilai argumen --proxy-server CEF, atau null bila proxy mati. (Perilaku lama dipertahankan apa adanya; validasi ada di <see cref="ValidatedProxyServerArg"/>.)</summary>
    public string? ProxyServerArg => !Enabled || string.IsNullOrWhiteSpace(Host) || Port <= 0
        ? null
        : Type == ProxyType.Socks5
            ? $"socks5://{Host}:{Port}"
            : $"{Host}:{Port}";

    /// <summary>
    /// Nilai argumen --proxy-server CEF yang sudah divalidasi (port
    /// MjrProxy Android): host kosong / port di luar 1-65535 = null
    /// (proxy mati), bukan argumen sampah ke CEF. Host IPv6 dibungkus
    /// kurung. Dipakai saat CEF start; ProxyServerArg di atas tidak
    /// diubah supaya pemanggil lama tidak berubah perilakunya.
    /// </summary>
    public string? ValidatedProxyServerArg
    {
        get
        {
            var endpoint = MjrProxy.Resolve(this);
            if (endpoint == null) return null;
            var host = endpoint.Host.Contains(':') && !endpoint.Host.StartsWith('[')
                ? "[" + endpoint.Host + "]"
                : endpoint.Host;
            return Type == ProxyType.Socks5
                ? $"socks5://{host}:{endpoint.Port}"
                : $"{host}:{endpoint.Port}";
        }
    }

    /// <summary>True bila pengaturan proxy valid dan aktif (port Android MjrProxy.resolve).</summary>
    public bool IsProxyValid => MjrProxy.Resolve(this) != null;

    public ProxySettings Clone() => new()
    {
        Enabled = Enabled, Host = Host, Port = Port, Type = Type, CustomDns = CustomDns,
    };
}
