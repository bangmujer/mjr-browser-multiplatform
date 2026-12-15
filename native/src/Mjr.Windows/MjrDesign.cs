using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Mjr.Windows;

/// <summary>
/// Sistem desain MJR (redesain profesional 2026-12-15, arahan Ruslim):
/// ikon vektor di lingkaran pastel seperti halaman Perkakas iOS —
/// bukan emoji, bukan glyph font. Warna aksen terbatas per kategori,
/// permukaan netral, radius selektif, tanpa gradien dekoratif.
/// </summary>
internal static class MjrDesign
{
    // Geometri ikon 24x24 (stroke), digambar sebagai Path vektor.
    private static readonly Dictionary<string, string> Paths = new()
    {
        ["music"] = "M9 18V6l10-2v11 M9 18a3 3 0 1 1-6 0 3 3 0 0 1 6 0z M19 15a3 3 0 1 1-6 0 3 3 0 0 1 6 0z",
        ["video"] = "M4 6h13v12H4z M17 10l4-2v8l-4-2 M10 9l4 3-4 3z",
        ["cloud"] = "M7 18h10a4 4 0 0 0 0-8 6 6 0 0 0-11 1 3.5 3.5 0 0 0 1 7z M12 12v6 M9.5 15.5L12 18l2.5-2.5",
        ["play"] = "M12 4a8 8 0 1 0 0 16 8 8 0 0 0 0-16z M10 9l5 3-5 3z",
        ["magnet"] = "M6 4v7a6 6 0 0 0 12 0V4 M6 4h4v5H6z M14 4h4v5h-4z",
        ["key"] = "M14 10a4 4 0 1 0-4 4c.5 0 1-.1 1.4-.3L13 15h3v3h3v-3l-4.2-4.2c.1-.3.2-.5.2-.8z",
        ["wifi"] = "M4 10a12 12 0 0 1 16 0 M7 13.5a7.5 7.5 0 0 1 10 0 M12 18h.01",
        ["code"] = "M8 8l-4 4 4 4 M16 8l4 4-4 4",
        ["shield"] = "M12 3l7 3v5c0 5-3.5 8-7 10-3.5-2-7-5-7-10V6z",
        ["lock"] = "M7 11V8a5 5 0 0 1 10 0v3 M6 11h12v9H6z M12 15v2.5",
        ["globe"] = "M12 3a9 9 0 1 0 0 18 9 9 0 0 0 0-18z M3 12h18 M12 3c3 3.5 3 14.5 0 18 M12 3c-3 3.5-3 14.5 0 18",
        ["gear"] = "M12 9a3 3 0 1 0 0 6 3 3 0 0 0 0-6z M12 3v3 M12 18v3 M3 12h3 M18 12h3 M6 6l2 2 M16 16l2 2 M18 6l-2 2 M8 16l-2 2",
        ["doc"] = "M7 4h7l4 4v12H7z M14 4v4h4 M10 13h5 M10 17h5",
        ["qr"] = "M4 4h6v6H4z M14 4h6v6h-6z M4 14h6v6H4z M14 14h3v3h-3z M18 18h2v2h-2z",
        ["download"] = "M12 4v11 M7 11l5 5 5-5 M5 20h14",
        ["history"] = "M4 12a8 8 0 1 1 2.3 5.7 M4 12H2.5 M4 12l1-3.5 M12 8v4l3 2",
        ["spark"] = "M12 4l1.8 5.2L19 11l-5.2 1.8L12 18l-1.8-5.2L5 11l5.2-1.8z",
        ["folder"] = "M4 7a2 2 0 0 1 2-2h4l2 2h6a2 2 0 0 1 2 2v9a2 2 0 0 1-2 2H6a2 2 0 0 1-2-2z",
        ["tool"] = "M14.5 6.5a4 4 0 0 1 5.6-3.6l-3 3 1.4 1.4 3-3a4 4 0 0 1-5.4 4.6L7 18.2a2 2 0 0 1-2.8-2.8l9.3-9.3a4 4 0 0 1 1 .4z",
    };

    // Pasangan (latar pastel, aksen) per ikon — palet terbatas.
    private static readonly Dictionary<string, (string Bg, string Fg)> Colors = new()
    {
        ["music"] = ("#DBEAFE", "#2563EB"), ["video"] = ("#DBEAFE", "#2563EB"),
        ["cloud"] = ("#CCFBF1", "#0D9488"), ["play"] = ("#FEE2E2", "#DC2626"),
        ["magnet"] = ("#FEF3C7", "#D97706"), ["key"] = ("#DCFCE7", "#16A34A"),
        ["wifi"] = ("#CCFBF1", "#0D9488"), ["code"] = ("#CCFBF1", "#0D9488"),
        ["shield"] = ("#FEE2E2", "#DC2626"), ["lock"] = ("#DCFCE7", "#16A34A"),
        ["globe"] = ("#DBEAFE", "#2563EB"), ["gear"] = ("#DBEAFE", "#2563EB"),
        ["doc"] = ("#FEF3C7", "#D97706"), ["qr"] = ("#E0E7FF", "#4F46E5"),
        ["download"] = ("#E5E7EB", "#111827"), ["history"] = ("#E5E7EB", "#374151"),
        ["spark"] = ("#EDE9FE", "#7C3AED"), ["folder"] = ("#FEF3C7", "#92400E"),
        ["tool"] = ("#DBEAFE", "#2563EB"),
    };

    public static string IconForTitle(string title)
    {
        var t = title.ToLowerInvariant();
        if (t.Contains("musik") || t.Contains("music")) return "music";
        if (t.Contains("video") || t.Contains("grabber")) return "video";
        if (t.Contains("terabox") || t.Contains("mega") || t.Contains("cloud")) return "cloud";
        if (t.Contains("youtube")) return "play";
        if (t.Contains("torrent")) return "magnet";
        if (t.Contains("debrid") || t.Contains("sandi") || t.Contains("password")) return "key";
        if (t.Contains("remote") || t.Contains("proxy") || t.Contains("jaringan")) return "wifi";
        if (t.Contains("api") || t.Contains("devtools") || t.Contains("ekstensi")) return "code";
        if (t.Contains("adblock") || t.Contains("privasi")) return "shield";
        if (t.Contains("qr")) return "qr";
        if (t.Contains("log") || t.Contains("diagnostik") || t.Contains("forensik")) return "doc";
        if (t.Contains("backup") || t.Contains("file")) return "folder";
        if (t.Contains("pengaturan") || t.Contains("atur")) return "gear";
        return "tool";
    }

    /// <summary>Lingkaran pastel + ikon vektor, gaya Perkakas iOS.</summary>
    public static Border PastelIcon(string icon, double size = 46)
    {
        var (bg, fg) = Colors.TryGetValue(icon, out var c) ? c : Colors["tool"];
        var path = new Path
        {
            Data = Geometry.Parse(Paths.TryGetValue(icon, out var d) ? d : Paths["tool"]),
            Stroke = new SolidColorBrush((Color)ColorConverter.ConvertFromString(fg)),
            StrokeThickness = 1.7,
            StrokeLineJoin = PenLineJoin.Round,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            Width = size * 0.52,
            Height = size * 0.52,
            Stretch = Stretch.Uniform,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        return new Border
        {
            Width = size,
            Height = size,
            CornerRadius = new CornerRadius(size / 2),
            Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(bg)),
            Child = path,
            VerticalAlignment = VerticalAlignment.Center,
        };
    }
}
