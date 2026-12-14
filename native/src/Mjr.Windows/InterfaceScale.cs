using System.Windows;
using System.Windows.Media;
using Mjr.Core;

namespace Mjr.Windows;

/// <summary>
/// Skala antarmuka 80–150% (port interface scale iOS).
/// Diterapkan sebagai LayoutTransform pada Grid root MainWindow.
/// BATAS JUJUR: permukaan CEF (halaman web) adalah HwndHost —
/// LayoutTransform WPF TIDAK menskalakan isi halaman web, hanya
/// chrome aplikasi (sidebar/toolbar/dialog). Zoom halaman tetap
/// urusan SiteZoom yang sudah ada. Pada skala &gt;100% jendela
/// perlu ruang lebih; MinWidth/MinHeight tidak diubah di sini.
/// </summary>
public static class InterfaceScale
{
    public const double Min = 0.8;
    public const double Max = 1.5;

    public static double Clamp(double scale) =>
        Math.Clamp(Math.Round(scale, 2), Min, Max);

    public static void Apply(FrameworkElement root, double scale)
    {
        var s = Clamp(scale);
        root.LayoutTransform = Math.Abs(s - 1.0) < 0.001
            ? Transform.Identity
            : new ScaleTransform(s, s);
    }

    public static double Load() => Clamp(MjrSettings.Load().InterfaceScale);

    public static void Save(double scale)
    {
        var s = MjrSettings.Load();
        s.InterfaceScale = Clamp(scale);
        s.Save();
    }
}
