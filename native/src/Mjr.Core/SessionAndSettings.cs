using System.Text;
using System.Text.Json;

namespace Mjr.Core;

/// <summary>Bagikan sesi: ekspor daftar tab terbuka (port iOS
/// share session). Incognito TIDAK pernah ikut — pemanggil menyaring,
/// dan fungsi ini menyaring lagi sebagai pertahanan kedua.</summary>
public sealed record SessionTab(string Title, string Url, bool IsIncognito = false);

public static class SessionExport
{
    private static List<SessionTab> Clean(IEnumerable<SessionTab> tabs) =>
        tabs.Where(t => !t.IsIncognito &&
                        !string.IsNullOrWhiteSpace(t.Url) &&
                        t.Url != "about:blank" &&
                        (t.Url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                         t.Url.StartsWith("https://", StringComparison.OrdinalIgnoreCase)))
            .ToList();

    /// <summary>Teks siap tempel: judul + URL per tab.</summary>
    public static string ToText(IEnumerable<SessionTab> tabs)
    {
        var list = Clean(tabs);
        var sb = new StringBuilder();
        sb.AppendLine($"Sesi MJR Browser — {list.Count} tab");
        foreach (var t in list)
        {
            sb.AppendLine();
            sb.AppendLine(string.IsNullOrWhiteSpace(t.Title) ? t.Url : t.Title);
            sb.AppendLine(t.Url);
        }
        return sb.ToString().TrimEnd();
    }

    /// <summary>JSON untuk impor ulang / arsip.</summary>
    public static string ToJson(IEnumerable<SessionTab> tabs)
    {
        var list = Clean(tabs)
            .Select(t => new { title = t.Title, url = t.Url })
            .ToList();
        return JsonSerializer.Serialize(
            new { app = "MJR Browser", exportedAt = DateTime.Now.ToString("o"), tabs = list },
            new JsonSerializerOptions { WriteIndented = true });
    }

    public static int Count(IEnumerable<SessionTab> tabs) => Clean(tabs).Count;
}

/// <summary>
/// Katalog pengaturan untuk hub pencarian (port iOS settings hub
/// searchable). Tiap entri menunjuk halaman tujuan (tag ShowPage)
/// dan seksi Tools bila ada. Pencarian cocok judul + kata kunci,
/// tidak peka huruf besar/kecil; kata kunci Indonesia + Inggris.
/// </summary>
public sealed record SettingEntry(
    string Title, string Keywords, string PageTag, string Section);

public static class SettingsCatalog
{
    public static readonly SettingEntry[] All =
    {
        new("Kata sandi tersimpan", "password login autofill isi otomatis pin kunci", "Tools", "Privasi"),
        new("Backup & Restore", "backup restore cadangan ekspor impor passphrase", "Tools", "Privasi"),
        new("AdBlock & userscript", "adblock iklan userscript script ekstensi", "Tools", "Privasi"),
        new("Laporan privasi", "privasi pelacak tracker blockstats cincin", "Browser", "Menu titik tiga"),
        new("Cookie situs ini", "cookie situs hapus", "Browser", "Menu titik tiga"),
        new("Hapus data", "hapus data riwayat cache cookie clear", "Browser", "Menu titik tiga"),
        new("Pengaturan situs ini (shield)", "shield situs user agent desktop mobile timer bekukan gambar javascript", "Browser", "Menu titik tiga"),
        new("Kelola bookmark", "bookmark favorit impor ekspor html", "Browser", "Menu titik tiga"),
        new("Koneksi unduhan", "koneksi connections segmen paralel", "Tools", "Unduhan"),
        new("Pengaturan unduhan", "unduhan maks file batas kecepatan mode cepat jeda auto resume matikan pc shutdown", "Tools", "Pengaturan unduhan"),
        new("Toast unduhan selesai", "toast notifikasi unduhan selesai", "Tools", "Penyimpanan"),
        new("Info penyimpanan & hapus cache", "penyimpanan cache hapus disk ruang", "Tools", "Penyimpanan"),
        new("Skala antarmuka", "skala interface zoom tampilan ukuran", "Tools", "Tampilan"),
        new("Tema Premium", "tema theme premium dark light gelap terang", "Tools", "Tampilan"),
        new("Bahasa antarmuka", "bahasa language ui arab rtl inggris", "Tools", "Tampilan"),
        new("Mesin pencari", "mesin pencari search engine google bing duckduckgo", "Tools", "Browser"),
        new("Seksi halaman awal", "halaman awal start page favorit bacaan riwayat seksi", "Tools", "Browser"),
        new("Terabox ndus & Cobalt", "terabox ndus cookie cobalt", "Tools", "Unduhan"),
        new("Kunci debrid", "debrid real-debrid alldebrid kunci api", "Tools", "Unduhan"),
        new("Proxy & DNS", "proxy dns jaringan", "Tools", "Jaringan"),
        new("Berbagi berkas LAN", "berbagi file lan qr server wifi", "Tools", "Jaringan"),
        new("Remote control", "remote control lan wifi unduhan jarak jauh", "Tools", "Jaringan"),
        new("Ekstensi Chrome", "ekstensi extension chrome web store unpacked", "Tools", "Privasi"),
        new("Forensik halaman", "forensik forensic har curl postman openapi", "Browser", "Menu titik tiga"),
        new("DevTools", "devtools f12 konsol console inspect", "Browser", "Menu titik tiga"),
        new("Pengaturan AI", "ai provider model kunci api base url gambar proyek", "Ai", "Pengaturan"),
        new("Jadwal unduhan", "jadwal scheduler unduhan jam malam", "Tools", "Unduhan"),
        new("HTTPS-Only", "https only aman enkripsi", "Tools", "Privasi"),
        new("Tracking protection ketat", "tracking protection ketat pelacak blokir", "Tools", "Privasi"),
        new("Gestur & pintasan", "gestur gesture pintasan shortcut keyboard", "Tools", "Browser"),
    };

    public static List<SettingEntry> Search(string? query)
    {
        if (string.IsNullOrWhiteSpace(query)) return All.ToList();
        var terms = query.ToLowerInvariant()
            .Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return All.Where(e =>
        {
            var hay = (e.Title + " " + e.Keywords + " " + e.Section)
                .ToLowerInvariant();
            return terms.All(t => hay.Contains(t));
        }).ToList();
    }
}
