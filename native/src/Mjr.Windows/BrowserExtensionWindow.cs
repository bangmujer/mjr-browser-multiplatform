using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using Mjr.Core;

namespace Mjr.Windows;

/// <summary>
/// Jendela Tools "Ekstensi Browser" (bagian 3e, file BARU, code-only
/// mengikuti pola ExtensionsWindow/ProxyWindow): status nyata per browser
/// (host terdaftar/belum dari registry + manifest, ekstensi terlihat/belum
/// + versi dari file extension-seen), tombol Daftarkan host / Batalkan
/// pendaftaran, daftar ID ekstensi untuk allowed_origins, tombol buka
/// folder ekstensi unpacked + bantuan, dan checkbox "jangan tanya lagi"
/// (tersimpan di settings).
///
/// Penawaran satu-kali ala upstream: jendela ini ditampilkan dari Tools,
/// dan tetap terbuka sebagai penawaran setelah registrasi host bila belum
/// ada browser terlihat. Jendela ini TIDAK dipanggil otomatis tiap
/// startup — <see cref="ShouldShowOneTimeOffer"/> hanya helper status
/// untuk koordinator/pemanggil masa depan, bukan pemicu startup.
/// </summary>
public sealed class BrowserExtensionWindow : Window
{
    private readonly TextBlock _status;
    private readonly StackPanel _browserRows;
    private readonly StackPanel _idList;
    private readonly TextBox _idBox;
    private readonly TextBox _firefoxIdBox;
    private readonly CheckBox _neverAskCheck;
    private readonly TextBlock _helpText;
    private bool _suppressNeverAsk;

    public BrowserExtensionWindow()
    {
        Title = "Ekstensi Browser";
        Width = 560;
        Height = 600;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var root = new StackPanel { Margin = new Thickness(16) };
        root.Children.Add(new TextBlock
        {
            Text = "Ekstensi Browser",
            FontSize = 20,
            FontWeight = FontWeights.Bold,
            Margin = new Thickness(0, 0, 0, 8),
        });
        root.Children.Add(new TextBlock
        {
            Text = "Ekstensi di Chrome/Firefox menangkap unduhan dan mengirimkannya ke MJR Browser lewat host native messaging. Status di bawah dibaca dari kondisi nyata (registry, file manifest, file extension-seen) — bukan perkiraan.",
            TextWrapping = TextWrapping.Wrap,
            Foreground = System.Windows.Media.Brushes.Gray,
            Margin = new Thickness(0, 0, 0, 12),
        });

        _browserRows = new StackPanel { Margin = new Thickness(0, 0, 0, 12) };
        root.Children.Add(_browserRows);

        var regRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };
        var registerBtn = new Button { Content = "Daftarkan host", Padding = new Thickness(16, 4, 16, 4), Margin = new Thickness(0, 0, 8, 0) };
        registerBtn.Click += (_, _) => RegisterHost();
        var unregisterBtn = new Button { Content = "Batalkan pendaftaran", Padding = new Thickness(16, 4, 16, 4), Margin = new Thickness(0, 0, 8, 0) };
        unregisterBtn.Click += (_, _) => UnregisterHost();
        var refreshBtn = new Button { Content = "Periksa lagi", Padding = new Thickness(16, 4, 16, 4) };
        refreshBtn.Click += (_, _) => RefreshStatus();
        regRow.Children.Add(registerBtn);
        regRow.Children.Add(unregisterBtn);
        regRow.Children.Add(refreshBtn);
        root.Children.Add(regRow);

        root.Children.Add(new TextBlock { Text = "ID ekstensi Chromium (Load Unpacked, 32 huruf a–p) — dipakai sebagai allowed_origins manifest host. Tambah semua ID yang dipakai; daftar ulang host setelah mengubah daftar.", TextWrapping = TextWrapping.Wrap, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 8, 0, 4) });
        var idRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 4) };
        _idBox = new TextBox { Width = 340, Margin = new Thickness(0, 0, 8, 0), ToolTip = "ID ekstensi 32 huruf (a–p), dari chrome://extensions setelah Load Unpacked" };
        var addIdBtn = new Button { Content = "Tambah ID", Padding = new Thickness(16, 4, 16, 4) };
        addIdBtn.Click += (_, _) => AddExtensionId();
        idRow.Children.Add(_idBox);
        idRow.Children.Add(addIdBtn);
        root.Children.Add(idRow);
        _idList = new StackPanel { Margin = new Thickness(0, 0, 0, 8) };
        root.Children.Add(_idList);

        root.Children.Add(new TextBlock { Text = "ID add-on Firefox (bagian 1; kosong bila belum ditentukan) — dipakai sebagai allowed_extensions manifest Firefox. Tersimpan saat Daftarkan host ditekan.", FontWeight = FontWeights.Bold, Margin = new Thickness(0, 8, 0, 0) });
        _firefoxIdBox = new TextBox { Margin = new Thickness(0, 4, 0, 0) };
        root.Children.Add(_firefoxIdBox);

        var folderRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0) };
        var folderBtn = new Button { Content = "Buka folder ekstensi unpacked", Padding = new Thickness(16, 4, 16, 4), Margin = new Thickness(0, 0, 8, 0) };
        folderBtn.Click += (_, _) => OpenExtensionFolder();
        var helpBtn = new Button { Content = "Bantuan", Padding = new Thickness(16, 4, 16, 4) };
        helpBtn.Click += (_, _) =>
        {
            _helpText.Visibility = _helpText.Visibility == Visibility.Visible
                ? Visibility.Collapsed : Visibility.Visible;
        };
        folderRow.Children.Add(folderBtn);
        folderRow.Children.Add(helpBtn);
        root.Children.Add(folderRow);

        _helpText = new TextBlock
        {
            Visibility = Visibility.Collapsed,
            TextWrapping = TextWrapping.Wrap,
            Foreground = System.Windows.Media.Brushes.Gray,
            Margin = new Thickness(0, 8, 0, 0),
            Text = "Cara memasang (Load Unpacked): 1) Buka chrome://extensions di Chrome, nyalakan Developer mode, pilih Load unpacked dan arahkan ke folder ekstensi (dibangun bagian 1). "
                + "2) Salin ID 32 huruf yang muncul, tempel di kotak ID di atas, tekan Tambah ID, lalu Daftarkan host. "
                + "3) Di Firefox, pasang add-on dari halaman add-on-nya, lalu Daftarkan host di sini. "
                + "Setelah ekstensi terpasang dan browser memulai host sekali, baris status di atas berubah menjadi \"terlihat\" beserta versinya. "
                + "Halaman bantuan MJR sendiri belum ada — langkah di atas adalah bantuannya sampai bagian 1 menyediakan panduan.",
        };
        root.Children.Add(_helpText);

        _neverAskCheck = new CheckBox
        {
            Content = "Jangan tanya lagi (jangan tawarkan ekstensi ini lagi)",
            Margin = new Thickness(0, 12, 0, 0),
        };
        _neverAskCheck.Checked += (_, _) => SaveNeverAsk(true);
        _neverAskCheck.Unchecked += (_, _) => SaveNeverAsk(false);
        root.Children.Add(_neverAskCheck);

        _status = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 12, 0, 0) };
        root.Children.Add(_status);

        Content = new ScrollViewer { Content = root };
        RefreshStatus();
    }

    /// <summary>
    /// Kondisi penawaran satu-kali setelah registrasi (cerminan upstream
    /// worth_asking): host terdaftar, belum ada browser terlihat, pengguna
    /// belum memilih "jangan tanya lagi", dan penawaran belum ditampilkan.
    /// Helper status saja — TIDAK dipanggil saat startup oleh MainWindow.
    /// </summary>
    public static bool ShouldShowOneTimeOffer()
    {
        var s = MjrSettings.Load();
        return !s.ExtensionNeverAsk
            && !s.ExtensionRegistrationOfferShown
            && NativeHostRegistration.IsRegistered()
            && !ExtensionSeen.Seen();
    }

    private void SaveNeverAsk(bool value)
    {
        if (_suppressNeverAsk) return;
        var s = MjrSettings.Load();
        s.ExtensionNeverAsk = value;
        s.Save();
        _status.Text = value
            ? "Penawaran ekstensi dimatikan (\"jangan tanya lagi\" tersimpan)."
            : "Penawaran ekstensi diaktifkan lagi.";
    }

    private void AddExtensionId()
    {
        var id = ChromeExtensions.ParseWebStoreId(_idBox.Text);
        if (id == null)
        {
            _status.Text = "ID tidak valid — ID ekstensi Chromium adalah 32 huruf a–p.";
            return;
        }
        var s = MjrSettings.Load();
        if (!s.ExtensionHostIds.Contains(id)) { s.ExtensionHostIds.Add(id); s.Save(); }
        _idBox.Text = "";
        _status.Text = "ID ditambahkan. Tekan Daftarkan host agar allowed_origins manifest diperbarui.";
        RefreshStatus();
    }

    private void RemoveExtensionId(string id)
    {
        var s = MjrSettings.Load();
        s.ExtensionHostIds.Remove(id);
        s.Save();
        _status.Text = "ID dihapus dari daftar. Tekan Daftarkan host agar allowed_origins manifest diperbarui.";
        RefreshStatus();
    }

    private void RegisterHost()
    {
        var s = MjrSettings.Load();
        s.ExtensionFirefoxId = _firefoxIdBox.Text.Trim();
        s.Save();
        var (ok, message) = NativeHostRegistration.Register();
        if (ok && !ExtensionSeen.Seen() && !s.ExtensionNeverAsk && !s.ExtensionRegistrationOfferShown)
        {
            // Penawaran satu-kali: jendela ini sendiri yang sedang terbuka
            // setelah registrasi — tandai sudah ditampilkan supaya tidak
            // ditawarkan lagi lewat jalur lain.
            var s2 = MjrSettings.Load();
            s2.ExtensionRegistrationOfferShown = true;
            s2.Save();
            message += " Jendela ini adalah penawaran satu-kalinya: pasang ekstensi di browser, lalu periksa lagi statusnya di sini.";
        }
        _status.Text = message;
        RefreshStatus();
    }

    private void UnregisterHost()
    {
        var (ok, message) = NativeHostRegistration.Unregister();
        _status.Text = message;
        _ = ok;
        RefreshStatus();
    }

    private void OpenExtensionFolder()
    {
        string? folder = null;
        var s = MjrSettings.Load();
        foreach (var p in s.UnpackedExtensionPaths)
        {
            if (Directory.Exists(p)) { folder = p; break; }
        }
        folder ??= Directory.Exists(ExtensionHostRegistration.ManifestDirectory)
            ? ExtensionHostRegistration.ManifestDirectory : null;
        if (folder == null)
        {
            _status.Text = "Folder ekstensi unpacked belum ada — ekstensi dibangun oleh bagian 1; foldernya muncul setelah Load Unpacked pertama.";
            return;
        }
        try
        {
            Process.Start(new ProcessStartInfo("explorer.exe", "\"" + folder + "\"") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            _status.Text = "Gagal membuka folder: " + ex.Message;
        }
    }

    private void RefreshStatus()
    {
        var s = MjrSettings.Load();
        _firefoxIdBox.Text = s.ExtensionFirefoxId;
        _suppressNeverAsk = true;
        _neverAskCheck.IsChecked = s.ExtensionNeverAsk;
        _suppressNeverAsk = false;

        _idList.Children.Clear();
        if (s.ExtensionHostIds.Count == 0)
        {
            _idList.Children.Add(new TextBlock { Text = "Belum ada ID ekstensi terdaftar.", Foreground = System.Windows.Media.Brushes.Gray });
        }
        foreach (var id in s.ExtensionHostIds.ToList())
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 4) };
            row.Children.Add(new TextBlock { Text = id, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) });
            var removeBtn = new Button { Content = "Hapus", Padding = new Thickness(10, 2, 10, 2) };
            var captured = id;
            removeBtn.Click += (_, _) => RemoveExtensionId(captured);
            row.Children.Add(removeBtn);
            _idList.Children.Add(row);
        }

        var reg = NativeHostRegistration.GetStatus();
        var seen = ExtensionSeen.SeenBrowsers();
        _browserRows.Children.Clear();
        AddBrowserRow("Google Chrome", reg.ChromeRegistered, seen);
        AddBrowserRow("Mozilla Firefox", reg.FirefoxRegistered, seen);
        var known = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Google Chrome", "Mozilla Firefox" };
        foreach (var (browser, version) in seen)
        {
            if (known.Contains(browser)) continue;
            _browserRows.Children.Add(new TextBlock
            {
                Text = browser + ": ekstensi terlihat" + (string.IsNullOrEmpty(version) ? "" : " v" + version) + " (host tidak didaftarkan dari jendela ini untuk browser ini).",
                TextWrapping = TextWrapping.Wrap,
            });
        }
        if (seen.Count == 0)
        {
            _browserRows.Children.Add(new TextBlock
            {
                Text = "Belum ada browser yang terlihat (file extension-seen belum ada).",
                Foreground = System.Windows.Media.Brushes.Gray,
                TextWrapping = TextWrapping.Wrap,
            });
        }
        if (string.IsNullOrEmpty(_status.Text)) _status.Text = reg.Detail;
    }

    private void AddBrowserRow(string browserName, bool registered, List<(string Browser, string Version)> seen)
    {
        var version = ExtensionSeen.VersionFor(browserName);
        var seenText = version == null
            ? "ekstensi belum terlihat"
            : "ekstensi terlihat" + (string.IsNullOrEmpty(version) ? " (versi tidak diketahui)" : " v" + version);
        _browserRows.Children.Add(new TextBlock
        {
            Text = browserName + ": host " + (registered ? "terdaftar" : "belum terdaftar") + " · " + seenText + ".",
            FontWeight = FontWeights.SemiBold,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 4),
        });
    }
}
