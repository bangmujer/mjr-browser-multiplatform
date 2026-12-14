namespace Mjr.Windows;

/// <summary>
/// Logika murni Tab Overview (Agent C, port iOS TabOverviewView /
/// InactiveTabsView / TabSearch / GroupDetailView). Tanpa WPF/CEF
/// supaya bisa diuji di harness kecil. Batas tidak aktif TIDAK
/// diduplikasi di sini — pakai Mjr.Core.TabStore.IsInactive /
/// DaysAgo (21 hari) yang sudah ada.
/// </summary>
public static class TabOverviewLogic
{
    /// <summary>Host untuk label kartu; kosong untuk halaman awal/about.</summary>
    public static string HostLabel(string? url, bool isStartPage)
    {
        if (isStartPage) return "Halaman awal";
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)
            || uri.Scheme is not ("http" or "https"))
            return string.Empty;
        return uri.Host;
    }

    /// <summary>Pencarian tab: cocok judul, host, atau URL penuh
    /// (case-insensitive). Query kosong = semua cocok.</summary>
    public static bool Matches(string? query, string title, string? url)
    {
        if (string.IsNullOrWhiteSpace(query)) return true;
        var q = query.Trim();
        return title.Contains(q, StringComparison.OrdinalIgnoreCase)
            || (url?.Contains(q, StringComparison.OrdinalIgnoreCase) ?? false);
    }

    /// <summary>Label "terakhir dibuka" bahasa Indonesia dari jumlah hari.</summary>
    public static string LastUsedLabel(long daysAgo) => daysAgo switch
    {
        <= 0 => "Terakhir dibuka hari ini",
        1 => "Terakhir dibuka kemarin",
        _ => $"Terakhir dibuka {daysAgo} hari lalu",
    };

    /// <summary>
    /// Host unik pertama (maks <paramref name="max"/>) untuk kolase
    /// favicon kartu grup — urutan tab dipertahankan, host kosong dan
    /// duplikat dibuang.
    /// </summary>
    public static List<string> CollageHosts(
        IEnumerable<string?> urls, int max = 4)
    {
        var hosts = new List<string>();
        foreach (var url in urls)
        {
            if (hosts.Count >= max) break;
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)
                || uri.Scheme is not ("http" or "https"))
                continue;
            if (!hosts.Contains(uri.Host, StringComparer.OrdinalIgnoreCase))
                hosts.Add(uri.Host);
        }
        return hosts;
    }

    /// <summary>Judul kartu: potong rapi dengan elipsis.</summary>
    public static string CardTitle(string title, int max = 42)
    {
        var t = string.IsNullOrWhiteSpace(title) ? "Tab baru" : title.Trim();
        return t.Length > max ? t[..max] + "…" : t;
    }
}
