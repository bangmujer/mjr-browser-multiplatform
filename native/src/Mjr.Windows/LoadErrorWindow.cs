using System.Windows;
using System.Windows.Controls;
using Mjr.Core;

namespace Mjr.Windows;

/// <summary>
/// Sheet error muat halaman (port iOS loadErrorSheet, Opsi D):
/// alasan berbahasa jelas + alamat + kode error, tombol Muat Ulang
/// (lebar penuh), Salin alamat, dan Tutup. Dialog modal WPF mengikuti
/// pola ProxyWindow (dibangun dari kode, tanpa XAML). Sheet bertahan
/// sampai navigasi berikutnya / muat berhasil / pengguna menutupnya —
/// bukan toast 3 detik. Dipakai untuk error jaringan (DNS, koneksi,
/// SSL) DAN status HTTP error, seperti iOS v1.2.84.
/// </summary>
public sealed class LoadErrorWindow : Window
{
    public LoadErrorWindow(LoadErrorInfo info, Action onReload)
    {
        Title = info.Title;
        Width = 460;
        Height = 380;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var root = new StackPanel { Margin = new Thickness(20) };

        root.Children.Add(new TextBlock
        {
            Text = "⚠",
            FontSize = 32,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 0, 0, 8),
        });
        root.Children.Add(new TextBlock
        {
            Text = info.Title,
            FontSize = 16,
            FontWeight = FontWeights.SemiBold,
            TextAlignment = TextAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 8),
        });
        root.Children.Add(new TextBlock
        {
            Text = info.Message,
            TextWrapping = TextWrapping.Wrap,
            TextAlignment = TextAlignment.Center,
            Foreground = System.Windows.Media.Brushes.Gray,
            Margin = new Thickness(0, 0, 0, 12),
        });

        root.Children.Add(new TextBlock { Text = "Alamat", FontWeight = FontWeights.Bold });
        root.Children.Add(new TextBox
        {
            Text = info.Address,
            IsReadOnly = true,
            Margin = new Thickness(0, 4, 0, 0),
        });
        root.Children.Add(new TextBlock { Text = "Kode error", FontWeight = FontWeights.Bold, Margin = new Thickness(0, 8, 0, 0) });
        root.Children.Add(new TextBox
        {
            Text = info.Code.ToString(),
            IsReadOnly = true,
            Margin = new Thickness(0, 4, 0, 0),
        });

        var reloadBtn = new Button
        {
            Content = "Muat Ulang",
            Padding = new Thickness(16, 6, 16, 6),
            Margin = new Thickness(0, 16, 0, 0),
            HorizontalAlignment = HorizontalAlignment.Stretch,
        };
        reloadBtn.Click += (_, _) => { Close(); onReload(); };
        root.Children.Add(reloadBtn);

        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
        var copyBtn = new Button { Content = "Salin alamat", Padding = new Thickness(12, 4, 12, 4), HorizontalAlignment = HorizontalAlignment.Stretch };
        copyBtn.Click += (_, _) =>
        {
            try { Clipboard.SetText(info.Address); } catch { }
        };
        var closeBtn = new Button { Content = "Tutup", Padding = new Thickness(12, 4, 12, 4), Margin = new Thickness(8, 0, 0, 0), HorizontalAlignment = HorizontalAlignment.Stretch };
        closeBtn.Click += (_, _) => Close();
        row.Children.Add(copyBtn);
        row.Children.Add(closeBtn);
        root.Children.Add(row);

        Content = new ScrollViewer { Content = root };
    }
}
