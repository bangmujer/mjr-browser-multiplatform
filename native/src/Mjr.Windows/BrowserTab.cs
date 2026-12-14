using CefSharp.Wpf;
using Mjr.Core;

namespace Mjr.Windows;

/// <summary>
/// Satu tab browser (paritas iOS v1.1.20: sistem tab + buka-ulang tab).
/// Satu tab = satu ChromiumWebBrowser + satu BrowserBridge (channel
/// MjrLog/MjrMedia/MjrShare didaftarkan per browser). Tab yang alamatnya
/// masih halaman awal tidak dicatat ClosedTabStack saat ditutup — aturan
/// iOS "tab start page tidak pernah dicatat", dengan definisi lokal:
/// alamat == HomeUrl.
/// </summary>
public sealed class BrowserTab
{
    public required Guid Id { get; init; }
    public required ChromiumWebBrowser Browser { get; init; }
    public required BrowserBridge Bridge { get; init; }
    public string Title { get; set; } = "Tab baru";
    /// <summary>Error muat terakhir yang belum ditampilkan/dibersihkan (sheet error F2, per tab seperti iOS).</summary>
    public LoadErrorInfo? PendingLoadError { get; set; }
    /// <summary>Tab halaman awal (v0.7.0, port iOS showsStartPage): belum ada URL — panel halaman awal tampil, bukan Google.</summary>
    public bool IsStartPage { get; set; }
    /// <summary>Tab incognito (v0.6.0, port iOS): konteks request terpisah tanpa cache persisten, tidak dicatat riwayat/ClosedTabStack.</summary>
    public bool IsIncognito { get; init; }
    /// <summary>Id grup tab (v0.6.0, port iOS); null = tanpa grup.</summary>
    public string? GroupId { get; set; }
    /// <summary>Tab tersemat ala Chrome (v0.8.13): ikon saja di
    /// kiri strip, Ctrl+W tidak menutup, persisten antar-restart.</summary>
    public bool IsPinned { get; set; }
    /// <summary>Tab dibisukan (v0.8.13, per sesi).</summary>
    public bool IsMuted { get; set; }

    /// <summary>Riwayat navigasi tab ini (v0.8.8, port
    /// BackForwardHistoryView iOS): tumpukan URL + posisi sekarang,
    /// diisi dari AddressChanged. CefSharp tidak mengekspos riwayat
    /// navigasi, jadi dicatat sendiri.</summary>
    public List<string> NavHistory { get; } = new();
    public int NavIndex { get; set; } = -1;
}
