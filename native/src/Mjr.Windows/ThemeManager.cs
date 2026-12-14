using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Microsoft.Win32;

namespace Mjr.Windows;

/// <summary>
/// Tema light/dark ikut sistem Windows (v0.8.7 redesign H1).
/// Token warna hidup sebagai SolidColorBrush Mjr* di App.xaml;
/// Apply() mengubah Color brush yang sama, jadi semua referensi
/// StaticResource/DynamicResource ikut berubah tanpa reload XAML.
/// Aksen mengikuti warna aksen Windows (DWM colorization), fallback
/// teal MJR. Mica (backdrop DWM) dicoba di Windows 11; gagal =
/// latar solid seperti sebelumnya, tidak pernah mematahkan start.
/// </summary>
public static class ThemeManager
{
    public static bool IsDark { get; private set; }
    public static bool MicaActive { get; private set; }

    private static readonly (string Key, string Light, string Dark)[] Tokens =
    {
        ("MjrBackground", "#F5F5F7", "#1C1C1E"),
        ("MjrSidebar", "#ECECF0", "#242426"),
        ("MjrCard", "#FFFFFF", "#2C2C2E"),
        ("MjrPill", "#E9E9EE", "#323234"),
        ("MjrPillHover", "#DEDEE4", "#3A3A3C"),
        ("MjrBorder", "#D9D9DE", "#3A3A3C"),
        ("MjrForeground", "#1C1C1E", "#F5F5F7"),
        ("MjrMuted", "#6E6E73", "#98989F"),
        ("MjrAccent", "#0F766E", "#2DD4BF"),
        ("MjrAccentLight", "#14B8A6", "#5EEAD4"),
        ("MjrAccentTint", "#CCFBF1", "#134E4A"),
        ("MjrAccentHover", "#F0FDFA", "#1F2A29"),
        ("MjrTabActive", "#FFFFFF", "#3A3A3C"),
        ("MjrTabInactive", "#E9E9EE", "#2C2C2E"),
    };

    /// <summary>Baca tema aplikasi Windows (AppsUseLightTheme).
    /// Default terang bila registry tidak terbaca.</summary>
    public static bool SystemUsesDarkTheme()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return key?.GetValue("AppsUseLightTheme") is int v && v == 0;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>Terapkan token tema + dengarkan perubahan tema sistem.
    /// Dipanggil sekali dari App.OnStartup.</summary>
    public static void Init()
    {
        Apply(SystemUsesDarkTheme());
        try
        {
            SystemEvents.UserPreferenceChanged += (_, e) =>
            {
                if (e.Category is UserPreferenceCategory.General
                    or UserPreferenceCategory.Color)
                {
                    Application.Current?.Dispatcher.Invoke(
                        () => Apply(SystemUsesDarkTheme()));
                }
            };
        }
        catch
        {
            // Tanpa listener pun tema awal tetap benar.
        }
    }

    public static void Apply(bool dark)
    {
        IsDark = dark;
        var res = Application.Current?.Resources;
        if (res == null) return;
        foreach (var (key, light, darkHex) in Tokens)
        {
            if (res[key] is SolidColorBrush)
            {
                var color = (Color)ColorConverter.ConvertFromString(
                    dark ? darkHex : light)!;
                // Latar/sidebar semi-transparan bila Mica aktif supaya
                // backdrop DWM terlihat (efek kaca Safari/Fluent).
                if (MicaActive && key is "MjrBackground" or "MjrSidebar")
                    color.A = key == "MjrBackground" ? (byte)0xD9 : (byte)0xC2;
                // Brush dari ResourceDictionary itu frozen/read-only;
                // mutasi Color crash startup (QA Wine v0.8.7).
                // Ganti resource-nya — pemakaian Mjr* DynamicResource.
                res[key] = new SolidColorBrush(color);
            }
        }
        // Aksen dari Windows bila tersedia (selaras Fluent).
        if (TryGetWindowsAccent(out var accent))
        {
            res["MjrAccent"] = new SolidColorBrush(accent);
        }
        // Tema Premium menimpa token sesudah tema sistem (v0.8.9).
        PremiumTheme.Reapply();
    }

    private static bool TryGetWindowsAccent(out Color accent)
    {
        accent = default;
        try
        {
            if (DwmGetColorizationColor(out var argb, out _) != 0) return false;
            accent = Color.FromArgb(0xFF,
                (byte)((argb >> 16) & 0xFF),
                (byte)((argb >> 8) & 0xFF),
                (byte)(argb & 0xFF));
            return true;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>Coba backdrop Mica + title bar gelap/terang mengikuti
    /// tema. Dipanggil MainWindow sesudah handle jendela ada.
    /// Mengembalikan true bila Mica aktif.</summary>
    public static bool TryApplyMica(Window window)
    {
        try
        {
            var hwnd = new WindowInteropHelper(window).Handle;
            if (hwnd == IntPtr.Zero) return false;
            var dark = IsDark ? 1 : 0;
            DwmSetWindowAttribute(hwnd, DwmwaUseImmersiveDarkMode,
                ref dark, sizeof(int));
            var backdrop = DwmSbtMainWindow;
            var hr = DwmSetWindowAttribute(hwnd, DwmwaSystemBackdropType,
                ref backdrop, sizeof(int));
            MicaActive = hr == 0;
            if (MicaActive) Apply(IsDark); // segarkan alpha latar
            return MicaActive;
        }
        catch
        {
            MicaActive = false;
            return false;
        }
    }

    private const int DwmwaUseImmersiveDarkMode = 20;
    private const int DwmwaSystemBackdropType = 38;
    private const int DwmSbtMainWindow = 2; // DWMSBT_MAINWINDOW (Mica)

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(
        IntPtr hwnd, int attribute, ref int value, int size);

    [DllImport("dwmapi.dll")]
    private static extern int DwmGetColorizationColor(
        out uint colorizationColor, out bool opaqueBlend);
}
