using System.Windows;
using System.Windows.Media;
using Mjr.Core;

namespace Mjr.Windows;

/// <summary>
/// Tema Premium (port tema Premium iOS): varian palet yang menimpa
/// token Mjr* SESUDAH ThemeManager.Apply, tanpa mengubah
/// ThemeManager. Pilihan tersimpan di MjrSettings.ThemeVariant:
/// "system" (bawaan H1), "premium-dark", "premium-light".
///
/// BATAS JUJUR: ThemeManager.Apply dipanggil ulang saat tema
/// sistem berubah (listener UserPreferenceChanged) dan akan
/// menimpa palet Premium kembali ke token standar. Karena itu
/// Apply() di sini harus dipanggil ulang sesudah tiap
/// ThemeManager.Apply — titik paling aman: Muse utama menambah
/// satu baris PremiumTheme.Reapply() di akhir ThemeManager.Apply,
/// atau berlangganan perubahan tema sendiri. Tanpa itu, Premium
/// hanya bertahan sampai tema Windows berubah.
/// Mica: alpha latar/sidebar dipertahankan bila Mica aktif,
/// sama seperti ThemeManager.
/// </summary>
public static class PremiumTheme
{
    public const string System = "system";
    public const string PremiumDark = "premium-dark";
    public const string PremiumLight = "premium-light";

    public static readonly (string Id, string Label)[] Variants =
    {
        (System, "Ikut sistem"),
        (PremiumDark, "Premium Dark"),
        (PremiumLight, "Premium Light"),
    };

    // Kunci sama persis dengan token ThemeManager.Tokens.
    private static readonly (string Key, string Dark, string Light)[] Palette =
    {
        ("MjrBackground",  "#0B0B12", "#F7F3EC"),
        ("MjrSidebar",     "#12121C", "#EFE7DA"),
        ("MjrCard",        "#1A1A28", "#FFFFFF"),
        ("MjrPill",        "#222234", "#E9DFCE"),
        ("MjrPillHover",   "#2C2C44", "#DFD2B8"),
        ("MjrBorder",      "#2E2E46", "#D8C9A8"),
        ("MjrForeground",  "#F2EFE6", "#221C10"),
        ("MjrMuted",       "#9A94B8", "#7A6F55"),
        ("MjrAccent",      "#C9A227", "#9A7B1C"),
        ("MjrAccentLight", "#E3C766", "#C9A227"),
        ("MjrAccentTint",  "#3A2F10", "#F3E5BC"),
        ("MjrAccentHover", "#241E0E", "#FAF3DF"),
        ("MjrTabActive",   "#2C2C44", "#FFFFFF"),
        ("MjrTabInactive", "#171724", "#EFE7DA"),
    };

    public static string Current => MjrSettings.Load().ThemeVariant;

    public static void SetVariant(string variant)
    {
        var s = MjrSettings.Load();
        s.ThemeVariant = variant;
        s.Save();
        Reapply();
    }

    /// <summary>Terapkan palet Premium di atas token saat ini.
    /// No-op untuk varian "system" (ThemeManager yang berkuasa).
    /// Panggil sesudah ThemeManager.Apply dan saat pilihan berubah.</summary>
    public static void Reapply()
    {
        var variant = Current;
        if (variant == System) return;
        var dark = variant == PremiumDark;
        var res = Application.Current?.Resources;
        if (res == null) return;
        foreach (var (key, darkHex, lightHex) in Palette)
        {
            if (res[key] is SolidColorBrush)
            {
                var color = (Color)ColorConverter.ConvertFromString(
                    dark ? darkHex : lightHex)!;
                if (ThemeManager.MicaActive
                    && key is "MjrBackground" or "MjrSidebar")
                    color.A = key == "MjrBackground" ? (byte)0xD9 : (byte)0xC2;
                // Brush resource frozen — ganti, jangan mutasi
                // (crash startup QA v0.8.7).
                res[key] = new SolidColorBrush(color);
            }
        }
        // Title bar gelap/terang mengikuti TryApplyMica (IsDark
        // sistem), bukan varian Premium — batas kecil yang disadari;
        // Muse utama bisa menyelaraskan bila mau.
    }
}
