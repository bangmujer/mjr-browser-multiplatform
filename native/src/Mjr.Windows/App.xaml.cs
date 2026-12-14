using System.Windows;
using System.Windows.Input;

namespace Mjr.Windows;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        // Tema light/dark ikut sistem sebelum jendela pertama tampil.
        ThemeManager.Init();
        PremiumTheme.Reapply();

        // v0.8.7 (audit UI): Esc menutup semua jendela dialog MJR.
        // Jendela utama dikecualikan — Esc di sana menutup bilah cari
        // / membatalkan edit alamat, bukan menutup aplikasi.
        EventManager.RegisterClassHandler(
            typeof(Window), Keyboard.KeyDownEvent,
            new KeyEventHandler((sender, args) =>
            {
                if (args.Key == Key.Escape
                    && sender is Window window
                    && window is not global::Mjr.Windows.MainWindow)
                {
                    window.Close();
                    args.Handled = true;
                }
            }));

        base.OnStartup(e);
        // CefSharp: inisialisasi sekali, sebelum browser pertama dibuat.
        // AnyCpu / x64: CefSharp membutuhkan proses x64 (AnyCPU dengan
        // prefer 32-bit mati). Cef.Initialize dipanggil di MainWindow.
    }
}
