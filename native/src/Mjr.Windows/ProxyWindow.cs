using System.Windows;
using System.Windows.Controls;
using Mjr.Core;

namespace Mjr.Windows;

/// <summary>
/// Proxy &amp; DNS (Batch C, port iOS Models.swift): proxy HTTP/SOCKS5 +
/// DNS kustom. Proxy diterapkan saat CEF start — ubah di sini lalu
/// restart aplikasi. DNS kustom HANYA tersimpan (CEF memakai DNS sistem,
/// tidak bisa di-override per aplikasi — batas jujur, sama seperti iOS).
/// </summary>
public sealed class ProxyWindow : Window
{
    public ProxyWindow()
    {
        Title = "Proxy & DNS";
        Width = 480;
        Height = 720;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var proxy = MjrSettings.Load().Proxy.Clone();
        var root = new StackPanel { Margin = new Thickness(20) };

        var enableCheck = new CheckBox { Content = "Pakai proxy", IsChecked = proxy.Enabled, Margin = new Thickness(0, 0, 0, 8) };
        root.Children.Add(enableCheck);
        root.Children.Add(new TextBlock { Text = "Host proxy", FontWeight = FontWeights.Bold });
        var hostBox = new TextBox { Text = proxy.Host, Margin = new Thickness(0, 4, 0, 0) };
        root.Children.Add(hostBox);
        root.Children.Add(new TextBlock { Text = "Port", FontWeight = FontWeights.Bold, Margin = new Thickness(0, 8, 0, 0) });
        var portBox = new TextBox { Text = proxy.Port.ToString(), Margin = new Thickness(0, 4, 0, 0) };
        root.Children.Add(portBox);
        root.Children.Add(new TextBlock { Text = "Jenis", FontWeight = FontWeights.Bold, Margin = new Thickness(0, 8, 0, 0) });
        var typeBox = new ComboBox { Margin = new Thickness(0, 4, 0, 0), Width = 140 };
        typeBox.Items.Add("HTTP");
        typeBox.Items.Add("SOCKS5");
        typeBox.SelectedIndex = (int)proxy.Type;
        root.Children.Add(typeBox);
        root.Children.Add(new TextBlock { Text = "DNS kustom (pisah koma, mis. 1.1.1.1, 8.8.8.8)", FontWeight = FontWeights.Bold, Margin = new Thickness(0, 8, 0, 0) });
        var dnsBox = new TextBox { Text = proxy.CustomDns, Margin = new Thickness(0, 4, 0, 0) };
        root.Children.Add(dnsBox);
        root.Children.Add(new TextBlock
        {
            Text = "Proxy diterapkan saat browser (CEF) dinyalakan — simpan lalu restart aplikasi agar berlaku.",
            TextWrapping = TextWrapping.Wrap,
            Foreground = System.Windows.Media.Brushes.Gray,
            Margin = new Thickness(0, 12, 0, 0),
        });
        root.Children.Add(new TextBlock
        {
            Text = "DNS kustom hanya tersimpan di perangkat; browser memakai DNS sistem dan tidak bisa di-override per aplikasi.",
            TextWrapping = TextWrapping.Wrap,
            Foreground = System.Windows.Media.Brushes.Gray,
            Margin = new Thickness(0, 8, 0, 0),
        });
        root.Children.Add(new TextBlock { Text = "Profil tersimpan (ganti cepat)", FontWeight = FontWeights.Bold, Margin = new Thickness(0, 16, 0, 4) });
        var profileList = new ListBox { Height = 110 };
        void RefreshProfiles()
        {
            profileList.Items.Clear();
            foreach (var p in MjrSettings.Load().ProxyProfiles) profileList.Items.Add(p);
        }
        RefreshProfiles();
        root.Children.Add(profileList);
        var profileBtns = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
        var saveProfileBtn = new Button { Content = "Simpan proxy saat ini ke daftar", Padding = new Thickness(10, 4, 10, 4) };
        var applyProfileBtn = new Button { Content = "Pakai profil", Padding = new Thickness(10, 4, 10, 4), Margin = new Thickness(6, 0, 0, 0) };
        var directBtn = new Button { Content = "Tanpa proxy MJR", Padding = new Thickness(10, 4, 10, 4), Margin = new Thickness(6, 0, 0, 0) };
        var deleteProfileBtn = new Button { Content = "Hapus profil", Padding = new Thickness(10, 4, 10, 4), Margin = new Thickness(6, 0, 0, 0) };
        profileBtns.Children.Add(saveProfileBtn);
        profileBtns.Children.Add(applyProfileBtn);
        profileBtns.Children.Add(directBtn);
        profileBtns.Children.Add(deleteProfileBtn);
        root.Children.Add(profileBtns);
        var status = new TextBlock { Margin = new Thickness(0, 12, 0, 0), TextWrapping = TextWrapping.Wrap };
        root.Children.Add(status);
        var saveBtn = new Button { Content = "Simpan", Padding = new Thickness(16, 4, 16, 4), Margin = new Thickness(0, 12, 0, 0) };
        saveBtn.Click += (_, _) =>
        {
            if (!int.TryParse(portBox.Text.Trim(), out var port) || port <= 0 || port > 65535)
            {
                status.Text = "Port harus angka 1–65535.";
                return;
            }
            if (enableCheck.IsChecked == true && !ProxyProfile.IsValid(hostBox.Text.Trim(), port, (ProxyType)typeBox.SelectedIndex))
            { status.Text = "Host proxy tidak valid."; return; }
            var s = MjrSettings.Load();
            s.Proxy.Enabled = enableCheck.IsChecked == true;
            s.Proxy.Host = hostBox.Text.Trim();
            s.Proxy.Port = port;
            s.Proxy.Type = (ProxyType)typeBox.SelectedIndex;
            s.Proxy.CustomDns = dnsBox.Text.Trim();
            s.Save();
            status.Text = s.Proxy.ProxyServerArg == null
                ? "Tersimpan. Proxy mati (tidak diaktifkan / host kosong)."
                : "Tersimpan. Proxy " + s.Proxy.ProxyServerArg + " berlaku setelah restart aplikasi.";
        };
        root.Children.Add(saveBtn);
        saveProfileBtn.Click += (_, _) =>
        {
            if (!int.TryParse(portBox.Text.Trim(), out var port) || !ProxyProfile.IsValid(hostBox.Text.Trim(), port, (ProxyType)typeBox.SelectedIndex))
            { status.Text = "Isi host + port valid dulu untuk disimpan ke daftar."; return; }
            var s = MjrSettings.Load();
            var host = hostBox.Text.Trim();
            s.ProxyProfiles.RemoveAll(p => p.Matches(host, port, (ProxyType)typeBox.SelectedIndex));
            s.ProxyProfiles.Add(new ProxyProfile { Name = host, Host = host, Port = port, Type = (ProxyType)typeBox.SelectedIndex });
            s.Save(); RefreshProfiles();
            status.Text = "Profil " + host + ":" + port + " tersimpan di daftar.";
        };
        applyProfileBtn.Click += (_, _) =>
        {
            if (profileList.SelectedItem is not ProxyProfile p || !ProxyProfile.IsValid(p.Host, p.Port, p.Type)) { status.Text = "Pilih profil yang valid."; return; }
            var s = MjrSettings.Load();
            s.Proxy.Enabled = true; s.Proxy.Host = p.Host; s.Proxy.Port = p.Port; s.Proxy.Type = p.Type;
            s.Save();
            enableCheck.IsChecked = true; hostBox.Text = p.Host; portBox.Text = p.Port.ToString(); typeBox.SelectedIndex = (int)p.Type;
            status.Text = "Profil " + p.Name + " tersimpan — berlaku setelah restart aplikasi.";
        };
        directBtn.Click += (_, _) =>
        {
            var s = MjrSettings.Load(); s.Proxy.Enabled = false; s.Save();
            enableCheck.IsChecked = false;
            status.Text = "Proxy MJR mati — berlaku setelah restart aplikasi (proxy sistem tetap berlaku).";
        };
        deleteProfileBtn.Click += (_, _) =>
        {
            if (profileList.SelectedItem is not ProxyProfile p) { status.Text = "Pilih profil dulu."; return; }
            var s = MjrSettings.Load();
            s.ProxyProfiles.RemoveAll(x => x.Matches(p.Host, p.Port, p.Type));
            s.Save(); RefreshProfiles();
            status.Text = "Profil " + p.Name + " dihapus.";
        };
        Content = new ScrollViewer { Content = root };
    }
}
