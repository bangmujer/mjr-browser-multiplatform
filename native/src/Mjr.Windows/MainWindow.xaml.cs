using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using CefSharp;
using CefSharp.Wpf;
using Mjr.Core;

namespace Mjr.Windows;

public partial class MainWindow : Window
{
    private readonly List<BrowserTab> _tabs = new();
    private readonly ClosedTabStack _closedTabs = new();
    private BrowserTab? _activeTab;
    /// <summary>Terakhir dipakai per tab (persistensi tab F5, port Android lastUsedAt).</summary>
    private readonly Dictionary<Guid, long> _tabLastUsedAt = new();
    private readonly DownloadManager _downloads = new();
    private readonly InterceptRuleStore _interceptRules = InterceptRuleStore.Load();
    private readonly Queue<(string Scope, ForensicEvent Ev)> _bpQueue = new();
    private bool _bpDialogOpen;
    private string _lastMediaJson = string.Empty;
    /// <summary>Job selesai yang sudah di-toast (v0.8.8).</summary>
    private readonly HashSet<string> _toastedJobIds = new();

    private ChromiumWebBrowser ActiveBrowser => _activeTab!.Browser;
    private BrowserBridge ActiveBridge => _activeTab!.Bridge;

    /// <summary>
    /// Folder profil CEF (cache + cookies + Extensions + WidevineCdm).
    /// Batch F: dipakai juga ExtensionsWindow / WidevineWindow.
    /// </summary>
    public static readonly string CefProfileDir = System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "MisterDownloadManager",
        "cef-cache-" + (Environment.GetEnvironmentVariable("MJR_PROFILE") ?? "Pribadi"));

    public MainWindow()
    {
        InitializeComponent();
        // v0.8.9 Agent E: skala antarmuka + RTL Arab.
        InitMusicExt();
        InterfaceScale.Apply(RootGrid, InterfaceScale.Load());
        if (I18n.IsRtl) RootGrid.FlowDirection = FlowDirection.RightToLeft;
        Loaded += (_, _) => I18n.ApplyTo(RootGrid);
        // CefSharp butuh Cef.Initialize sekali sebelum browser dipakai.
        // Dipanggil di sini karena XAML membuat ChromiumWebBrowser saat load.
        var settings = new CefSettings
        {
            // Cache + cookies persisten di %LocalAppData%\MisterDownloadManager
            CachePath = CefProfileDir,
            PersistSessionCookies = true,
        };
        // v0.7.0 Batch C: proxy dari pengaturan (berlaku saat CEF start;
        // ubah proxy → restart aplikasi). DNS kustom hanya tersimpan.
        // Argumen tervalidasi (port MjrProxy): host kosong / port di luar
        // 1-65535 = proxy mati, bukan argumen sampah ke CEF.
        var proxyArg = MjrSettings.Load().Proxy.ValidatedProxyServerArg;
        if (proxyArg != null) settings.CefCommandLineArgs["proxy-server"] = proxyArg;
        ApplyDohArgs(settings);
        // v0.7.0 Batch F: ekstensi unpacked dimuat saat start lewat flag
        // --load-extension (CefSharp 156 tidak punya API LoadExtension).
        var unpacked = MjrSettings.Load().UnpackedExtensionPaths
            .Where(p => File.Exists(Path.Combine(p, "manifest.json"))).ToList();
        if (unpacked.Count > 0)
            settings.CefCommandLineArgs["load-extension"] = string.Join(",", unpacked);
        if (Cef.IsInitialized != true)
        {
            Cef.Initialize(settings);
        }
        // v0.7.0 Batch F: pastikan file External Extensions ada untuk semua
        // ID Web Store yang dikonfigurasi (Chromium mengunduhnya sendiri).
        foreach (var id in MjrSettings.Load().WebStoreExtensionIds)
            ChromeExtensions.WriteExternalExtension(CefProfileDir, id);
        // Antrean unduhan (Mjr.Core): pulihkan antrean yang belum selesai.
        var mjrSettings = MjrSettings.Load();
        _downloads.Connections = mjrSettings.Connections;
        _downloads.Scheduler = DownloadScheduler.FromSettings(mjrSettings);
        _downloads.Load();
        InitDownloadOptions(mjrSettings);
        _downloads.JobsChanged += () =>
            Dispatcher.Invoke(() =>
            {
                RefreshDownloads();
                RefreshHistory();
                CheckDownloadToasts();
                CheckShutdownAfter();
            });
        // Toast: job yang sudah selesai sebelum app dibuka tidak
        // di-toast lagi.
        foreach (var job in _downloads.Jobs)
            if (job.Status == DownloadStatus.Completed)
                _toastedJobIds.Add(job.Id);
        StartClipboardWatcher(mjrSettings);
        // Bagian 3b (aditif): penonton folder job ekstensi — kegagalannya
        // tidak boleh menggagalkan startup, jadi dibungkus try/catch.
        StartExtensionJobWatcher();
        // v0.7.0 Batch D: breakpoint ditahan → dialog jeda (antrean,
        // satu dialog sekali jalan; JS auto-lanjut setelah 60 dtk).
        ForensicStore.Instance.PendingBreakpoint += (scope, ev) =>
            Dispatcher.Invoke(() => { _bpQueue.Enqueue((scope, ev)); ShowNextBreakpoint(); });
        // Tab browser pertama (v0.7.0): halaman awal native, bukan Google.
        // F5: pulihkan tab tersimpan bila ada (muat ulang segar, seperti
        // iOS/Android); bila tidak ada, tab halaman awal seperti sebelumnya.
        if (!RestorePersistedTabs()) NewTab();
        // Simpan sesi tab saat jendela ditutup (app keluar).
        Closed += (_, _) => PersistTabs();
        // Bagian 3b (aditif): hentikan penonton folder job ekstensi saat app keluar.
        Closed += (_, _) => { try { _extensionJobWatcher?.Stop(); } catch { } };
        RefreshDownloads();
        RefreshHistory();
        InitBookmarksBar();
        BuildToolsPage();
        InitAi();
        // v0.8.7 redesign H1: label versi dari sumber tunggal,
        // keadaan sidebar dipulihkan, Mica dicoba sesudah handle ada.
        VersionLabel.Text = "v" + MjrVersion.Current + " — native WPF";
        ApplySidebarState(MjrSettings.Load().SidebarState, persist: false);
        Loaded += (_, _) => ThemeManager.TryApplyMica(this);
    }

    private void NavList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        // Guard pola yang sama seperti handler SelectionChanged lain di file
        // ini: event ini juga menyala saat InitializeComponent (ListBoxItem
        // Browser IsSelected="True" di XAML), sebelum BrowserPage dkk.
        // dibuat — tanpa guard, baris BrowserPage di bawah melempar
        // NullReferenceException dan proses mati (Event 1026). State
        // default XAML sudah menampilkan BrowserPage, jadi lewati saja.
        if (!IsLoaded || BrowserPage == null) return;
        if (NavList.SelectedItem is not ListBoxItem item) return;
        var tag = item.Tag?.ToString() ?? "Browser";
        BrowserPage.Visibility = tag == "Browser" ? Visibility.Visible : Visibility.Collapsed;
        DownloadsPage.Visibility = tag == "Downloads" ? Visibility.Visible : Visibility.Collapsed;
        HistoryPage.Visibility = tag == "History" ? Visibility.Visible : Visibility.Collapsed;
        AiPage.Visibility = tag == "Ai" ? Visibility.Visible : Visibility.Collapsed;
        ToolsPage.Visibility = tag == "Tools" ? Visibility.Visible : Visibility.Collapsed;
        MusicPage.Visibility = tag == "Music" ? Visibility.Visible : Visibility.Collapsed;
        if (tag == "History") RefreshHistory();
        if (tag == "Downloads") RefreshDownloads();
        if (tag == "Ai") RenderAiMessages();
        if (tag == "Tools") RefreshToolsPage();
        if (tag == "Music") RefreshMusicLibrary();
        OnPageChangedMusic(tag);
    }

    /// <summary>Keadaan sidebar H1: 0 penuh, 1 rel ikon, 2 sembunyi.</summary>
    private int _sidebarState;

    private void SidebarToggle_Click(object sender, RoutedEventArgs e)
        => ApplySidebarState((_sidebarState + 1) % 3, persist: true);

    /// <summary>Terapkan keadaan sidebar + ingat antar-restart
    /// (MjrSettings.SidebarState). NavList tidak disentuh pilihannya.</summary>
    private void ApplySidebarState(int state, bool persist)
    {
        if (SidebarPanel == null) return;
        _sidebarState = state is 0 or 1 or 2 ? state : 0;
        var rail = _sidebarState == 1;
        SidebarColumn.Width = new GridLength(_sidebarState switch
        {
            1 => 60,
            2 => 0,
            _ => 200,
        });
        SidebarPanel.Visibility = _sidebarState == 2
            ? Visibility.Collapsed : Visibility.Visible;
        var labelVis = rail ? Visibility.Collapsed : Visibility.Visible;
        SidebarTitle.Visibility = labelVis;
        VersionLabel.Visibility = labelVis;
        NavLabelBrowser.Visibility = labelVis;
        NavLabelDownloads.Visibility = labelVis;
        NavLabelHistory.Visibility = labelVis;
        NavLabelMusic.Visibility = labelVis;
        NavLabelAi.Visibility = labelVis;
        NavLabelTools.Visibility = labelVis;
        if (persist)
        {
            var s = MjrSettings.Load();
            s.SidebarState = _sidebarState;
            s.Save();
        }
    }

    private void Go_Click(object sender, RoutedEventArgs e) => Navigate();

    // --- Pil alamat H1: domain di tengah + gembok HTTPS (ala Safari) ---
    /// <summary>URL penuh tab aktif; pil menampilkan host saja saat
    /// tidak diedit, URL penuh rata kiri saat fokus.</summary>
    private string _currentAddress = string.Empty;

    private void UpdateAddressPill()
    {
        if (AddressBox == null) return;
        var uri = Uri.TryCreate(_currentAddress, UriKind.Absolute, out var u) ? u : null;
        var https = uri?.Scheme == Uri.UriSchemeHttps;
        AddressLockIcon.Text = https ? "\uE72E" : "\uE785";
        AddressLockIcon.ToolTip = https
            ? "Koneksi aman (HTTPS)"
            : "Koneksi tidak terenkripsi";
        AddressLockIcon.Visibility = uri == null
            ? Visibility.Collapsed : Visibility.Visible;
        if (AddressBox.IsFocused) return; // jangan ganggu yang sedang mengetik
        AddressBox.TextAlignment = TextAlignment.Center;
        AddressBox.Text = uri?.Host ?? _currentAddress;
    }

    private void AddressBox_GotFocus(object sender, RoutedEventArgs e)
    {
        AddressBox.TextAlignment = TextAlignment.Left;
        if (AddressBox.Text != _currentAddress)
            AddressBox.Text = _currentAddress;
        AddressBox.SelectAll();
    }

    private void AddressBox_LostFocus(object sender, RoutedEventArgs e)
    {
        // Tunda tutup saran supaya klik saran sempat terdaftar.
        Dispatcher.BeginInvoke(() =>
        {
            if (_addressPopup != null) _addressPopup.IsOpen = false;
            UpdateAddressPill();
        }, System.Windows.Threading.DispatcherPriority.Background);
    }

    // --- Saran alamat (riwayat + favorit) ala omnibox Chrome ---
    private System.Windows.Controls.Primitives.Popup? _addressPopup;
    private ListBox? _addressSuggestions;

    private void AddressBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (!AddressBox.IsFocused) return;
        var query = AddressBox.Text.Trim();
        if (query.Length < 2 || query == _currentAddress)
        {
            if (_addressPopup != null) _addressPopup.IsOpen = false;
            return;
        }
        var matches = new List<(string Title, string Url)>();
        foreach (var b in MjrSettings.Load().Bookmarks)
        {
            if (b.Url.Contains(query, StringComparison.OrdinalIgnoreCase)
                || b.Title.Contains(query, StringComparison.OrdinalIgnoreCase))
                matches.Add((b.Title, b.Url));
        }
        foreach (var h in BrowserHistoryStore.Load())
        {
            if (matches.Count >= 6) break;
            if (matches.Any(m => m.Url == h.Url)) continue;
            if (h.Url.Contains(query, StringComparison.OrdinalIgnoreCase)
                || h.Title.Contains(query, StringComparison.OrdinalIgnoreCase))
                matches.Add((h.Title, h.Url));
        }
        if (matches.Count == 0)
        {
            if (_addressPopup != null) _addressPopup.IsOpen = false;
            return;
        }
        EnsureAddressPopup();
        _addressSuggestions!.Items.Clear();
        foreach (var (title, url) in matches.Take(6))
        {
            _addressSuggestions.Items.Add(new ListBoxItem
            {
                Content = (string.IsNullOrWhiteSpace(title) ? url : title)
                    + "  —  " + url,
                Tag = url,
            });
        }
        _addressPopup!.IsOpen = true;
    }

    private void EnsureAddressPopup()
    {
        if (_addressPopup != null) return;
        _addressSuggestions = new ListBox
        {
            BorderThickness = new Thickness(0),
            Background = System.Windows.Media.Brushes.Transparent,
            MaxHeight = 260,
        };
        _addressSuggestions.MouseLeftButtonUp += (_, _) =>
        {
            if (_addressSuggestions.SelectedItem is ListBoxItem item
                && item.Tag is string url)
            {
                _addressPopup!.IsOpen = false;
                AddressBox.Text = url;
                Navigate();
            }
        };
        _addressPopup = new System.Windows.Controls.Primitives.Popup
        {
            PlacementTarget = AddressBox,
            Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom,
            StaysOpen = false,
            Child = new Border
            {
                Background = (System.Windows.Media.Brush)FindResource("MjrCard"),
                BorderBrush = (System.Windows.Media.Brush)FindResource("MjrBorder"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(6),
                MinWidth = 420,
                Child = _addressSuggestions,
            },
        };
    }

    // --- Menu toolbar H1: titik tiga, avatar, bagikan, overview ---
    private static MenuItem MenuEntry(string header, Action action)
    {
        var item = new MenuItem { Header = header };
        item.Click += (_, _) => action();
        return item;
    }

    private void ShowMenuUnder(Button button, ContextMenu menu)
    {
        menu.PlacementTarget = button;
        menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
        menu.IsOpen = true;
    }

    /// <summary>Titik tiga ala Chrome: semua aksi sekunder yang dulu
    /// memenuhi toolbar (penyebab overflow) sekarang di sini.</summary>
    private void Overflow_Click(object sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu();
        menu.Items.Add(MenuEntry("Tab baru\tCtrl+T", () => NewTab()));
        menu.Items.Add(MenuEntry("Tab incognito baru\tCtrl+Shift+N",
            () => NewTab(incognito: true)));
        menu.Items.Add(new Separator());
        menu.Items.Add(MenuEntry("Halaman awal", () => Home_Click(this, new RoutedEventArgs())));
        menu.Items.Add(MenuEntry("Simpan ke favorit\tCtrl+D",
            () => Bookmark_Click(this, new RoutedEventArgs())));
        menu.Items.Add(MenuEntry("Daftar bacaan",
            () => ReadingList_Click(this, new RoutedEventArgs())));
        menu.Items.Add(MenuEntry("Cetak…\tCtrl+P",
            () => Print_Click(this, new RoutedEventArgs())));
        menu.Items.Add(new Separator());
        menu.Items.Add(MenuEntry("Isi kata sandi",
            () => Autofill_Click(this, new RoutedEventArgs())));
        menu.Items.Add(MenuEntry("Mode baca",
            () => ReaderMode_Click(this, new RoutedEventArgs())));
        menu.Items.Add(MenuEntry("Terjemahkan halaman",
            () => Translate_Click(this, new RoutedEventArgs())));
        menu.Items.Add(MenuEntry("Cari di halaman\tCtrl+F", ShowFindBar));
        menu.Items.Add(new Separator());
        menu.Items.Add(MenuEntry("Forensik halaman ini",
            () => Forensics_Click(this, new RoutedEventArgs())));
        menu.Items.Add(MenuEntry("Pengaturan situs ini (shield)",
            () => SiteSettings_Click(this, new RoutedEventArgs())));
        menu.Items.Add(MenuEntry("Kelola bookmark", ShowBookmarksManager));
        menu.Items.Add(MenuEntry("QR halaman ini", ShowPageQr));
        menu.Items.Add(MenuEntry("Bagikan sesi…", ShareSession));
        menu.Items.Add(MenuEntry("Lihat source halaman", ShowPageSource));
        menu.Items.Add(MenuEntry("Cari pengaturan…", ShowSettingsHub));
        menu.Items.Add(MenuEntry(I18n.T("menu.pip"), async () =>
        {
            if (_activeTab == null) return;
            var result = await PictureInPicture.ToggleAsync(_activeTab.Browser);
            StatusText.Text = PictureInPicture.Describe(result);
        }));
        menu.Items.Add(MenuEntry("Unduh semua gambar (ZIP)",
            () => DownloadAllMediaZip(imagesOnly: true)));
        menu.Items.Add(MenuEntry("Unduh semua media (ZIP)",
            () => DownloadAllMediaZip(imagesOnly: false)));
        menu.Items.Add(new Separator());
        menu.Items.Add(MenuEntry(I18n.Tr("Bilah bookmark\tCtrl+Shift+O"), ToggleBookmarksBar));
        menu.Items.Add(BuildDohMenu());
        menu.Items.Add(MenuEntry(I18n.Tr("MJR Sync…"), ShowSyncDialog));
        menu.Items.Add(BuildSafariMenu());
        menu.Items.Add(MenuEntry("Laporan privasi", ShowPrivacyReport));
        menu.Items.Add(BuildQuickProxyMenu());
        menu.Items.Add(MenuEntry("Cookie situs ini", ShowCookiesDialog));
        menu.Items.Add(MenuEntry("Hapus data situs ini", DeleteCurrentSiteData));
        menu.Items.Add(MenuEntry("Hapus data…", ShowClearDataDialog));
        menu.Items.Add(MenuEntry("DevTools\tF12", ToggleDevTools));
        menu.Items.Add(new Separator());
        menu.Items.Add(MenuEntry("Unduhan\tCtrl+J", () => ShowPage("Downloads")));
        menu.Items.Add(MenuEntry("Pengaturan\tCtrl+,",
            () => Settings_Click(this, new RoutedEventArgs())));
        ShowMenuUnder(OverflowButton, menu);
    }

    /// <summary>Avatar ala Chrome: profil + jalan pintas pengaturan.</summary>
    private void Avatar_Click(object sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu();
        menu.Items.Add(new MenuItem
        {
            Header = "Ruslim — profil lokal",
            IsEnabled = false,
        });
        menu.Items.Add(new Separator());
        menu.Items.Add(MenuEntry("Pengaturan", () => ShowPage("Tools")));
        menu.Items.Add(MenuEntry("Kata sandi tersimpan", async () =>
        {
            if (!await HelloGate.RequestUnlockAsync(this)) return;
            var win = new PasswordsWindow { Owner = this };
            win.ShowDialog();
        }));
        menu.Items.Add(MenuEntry("Backup & Restore", () =>
        {
            var tabs = _tabs
                .Where(t => !t.IsStartPage && !t.IsIncognito
                    && !string.IsNullOrEmpty(t.Browser.Address)
                    && t.Browser.Address != "about:blank")
                .Select(t => new BackupTab(t.Id.ToString(), t.Title,
                    t.Browser.Address, t.GroupId))
                .ToList();
            var win = new BackupRestoreWindow(tabs, restoredTabs =>
            {
                foreach (var t in restoredTabs) NewTab(t.Url, groupId: t.GroupId);
            });
            win.Owner = this;
            win.ShowDialog();
        }));
        ShowMenuUnder(AvatarButton, menu);
    }

    /// <summary>Bagikan ala Safari: salin tautan halaman aktif.</summary>
    private void Share_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrEmpty(_currentAddress))
        {
            StatusText.Text = "Tidak ada halaman untuk dibagikan.";
            return;
        }
        try
        {
            Clipboard.SetText(_currentAddress);
            StatusText.Text = "Tautan disalin: " + _currentAddress;
        }
        catch
        {
            StatusText.Text = "Gagal menyalin tautan.";
        }
    }

    /// <summary>Overview tab ala Safari/Chrome: daftar semua tab
    /// (+ grupnya), klik untuk pindah.</summary>
    /// <summary>Overview tab grid (v0.8.9, port TabOverviewView iOS,
    /// Agent C): kartu + pencarian + grup + tidak aktif 21 hari.
    /// Implementasi di MainWindow.TabOverview.cs.</summary>
    private void TabOverview_Click(object sender, RoutedEventArgs e)
        => ShowTabOverviewDialog();

    // --- Gap batch 1 (v0.8.8): toast, torrent, tab, clipboard, cache ---
    private void CheckDownloadToasts()
    {
        foreach (var job in _downloads.Jobs)
        {
            if (job.Status != DownloadStatus.Completed) continue;
            if (!_toastedJobIds.Add(job.Id)) continue;
            if (MjrSettings.Load().DownloadToastEnabled)
                ShowToast("Unduhan selesai", job.Title);
        }
    }

    /// <summary>Toast dalam aplikasi kanan bawah (port iOS
    /// notificationsEnabled); klik = buka halaman Unduh.</summary>
    private void ShowToast(string title, string message)
    {
        var stack = new StackPanel();
        stack.Children.Add(new TextBlock
        {
            Text = title,
            FontWeight = FontWeights.SemiBold,
        });
        stack.Children.Add(new TextBlock
        {
            Text = message,
            Foreground = (System.Windows.Media.Brush)FindResource("MjrMuted"),
            TextTrimming = TextTrimming.CharacterEllipsis,
            MaxWidth = 300,
        });
        var toast = new Border
        {
            Child = stack,
            Background = (System.Windows.Media.Brush)FindResource("MjrCard"),
            BorderBrush = (System.Windows.Media.Brush)FindResource("MjrBorder"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(14, 10, 14, 10),
            Margin = new Thickness(0, 8, 0, 0),
            Cursor = System.Windows.Input.Cursors.Hand,
        };
        toast.MouseLeftButtonUp += (_, _) =>
        {
            ToastHost.Children.Remove(toast);
            ShowPage("Downloads");
        };
        ToastHost.Children.Add(toast);
        var timer = new System.Windows.Threading.DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(6),
        };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            ToastHost.Children.Remove(toast);
        };
        timer.Start();
    }

    private void CloseAllTabs()
    {
        foreach (var tab in _tabs.ToList())
        {
            if (_tabs.Count <= 1) break;
            CloseTab(tab);
        }
        if (_tabs.Count == 1) ShowStartPage(_tabs[0]);
    }

    private void AddFromClipboard_Click(object sender, RoutedEventArgs e)
    {
        string text;
        try { text = Clipboard.GetText().Trim(); }
        catch { text = string.Empty; }
        if (text.Length == 0)
        {
            ResolveStatus.Text = "Clipboard kosong.";
            return;
        }
        LinkInput.Text = text;
        ResolveLink_Click(this, new RoutedEventArgs());
    }

    /// <summary>Dialog Add Torrent (port TorrentAddView iOS): tempel
    /// magnet atau pilih file .torrent, lihat nama + tracker, antre.</summary>
    private void ShowAddTorrentDialog()
    {
        var win = new Window
        {
            Title = "Add Torrent",
            Width = 520,
            Height = 340,
            Owner = this,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = (System.Windows.Media.Brush)FindResource("MjrBackground"),
        };
        var panel = new StackPanel { Margin = new Thickness(16) };
        panel.Children.Add(new TextBlock { Text = "Magnet link:" });
        var magnetBox = new TextBox { Margin = new Thickness(0, 4, 0, 8) };
        panel.Children.Add(magnetBox);
        var info = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            Foreground = (System.Windows.Media.Brush)FindResource("MjrMuted"),
            Margin = new Thickness(0, 0, 0, 12),
        };
        panel.Children.Add(info);
        string? pendingMagnet = null;
        string pendingTitle = "Torrent";

        void PreviewMagnet(string magnet)
        {
            var parsed = TorrentClient.ParseMagnet(magnet);
            if (parsed == null)
            {
                info.Text = "Magnet tidak valid (info hash tidak ditemukan).";
                pendingMagnet = null;
                return;
            }
            pendingMagnet = magnet;
            pendingTitle = parsed.Value.Name ?? "Torrent";
            info.Text = "Nama: " + pendingTitle
                + "\nInfo hash: " + parsed.Value.InfoHashHex
                + "\nTracker: " + (parsed.Value.Trackers.Count == 0
                    ? "(tidak ada, DHT saja)"
                    : string.Join(", ", parsed.Value.Trackers.Take(3)));
        }

        magnetBox.TextChanged += (_, _) =>
        {
            var t = magnetBox.Text.Trim();
            if (t.StartsWith("magnet:", StringComparison.OrdinalIgnoreCase))
                PreviewMagnet(t);
        };

        var row = new StackPanel { Orientation = Orientation.Horizontal };
        var fileBtn = new Button { Content = "Pilih file .torrent…", Padding = new Thickness(12, 4, 12, 4) };
        fileBtn.Click += (_, _) =>
        {
            var dlg = new Microsoft.Win32.OpenFileDialog
            {
                Filter = "File torrent (*.torrent)|*.torrent|Semua file (*.*)|*.*",
            };
            if (dlg.ShowDialog() != true) return;
            try
            {
                var meta = TorrentClient.ParseTorrentBytes(File.ReadAllBytes(dlg.FileName));
                var magnet = "magnet:?xt=urn:btih:" + meta.InfoHashHex
                    + "&dn=" + Uri.EscapeDataString(meta.Name)
                    + string.Concat(meta.Announce.Select(
                        a => "&tr=" + Uri.EscapeDataString(a)));
                magnetBox.Text = magnet;
                pendingTitle = meta.Name;
                info.Text = "Nama: " + meta.Name
                    + "\nUkuran: " + DownloadEngine.FormatBytes(meta.TotalSize)
                    + " • " + meta.Files.Count + " file"
                    + "\nTracker: " + (meta.Announce.Count == 0
                        ? "(tidak ada, DHT saja)"
                        : string.Join(", ", meta.Announce.Take(3)));
                pendingMagnet = magnet;
            }
            catch (Exception ex)
            {
                info.Text = "File .torrent tidak bisa dibaca: " + ex.Message;
                pendingMagnet = null;
            }
        };
        var addBtn = new Button
        {
            Content = "Tambah ke antrean",
            Padding = new Thickness(16, 4, 16, 4),
            Margin = new Thickness(8, 0, 0, 0),
        };
        addBtn.Click += (_, _) =>
        {
            var magnet = pendingMagnet ?? magnetBox.Text.Trim();
            if (!magnet.StartsWith("magnet:", StringComparison.OrdinalIgnoreCase))
            {
                info.Text = "Tempel magnet link atau pilih file .torrent dulu.";
                return;
            }
            _downloads.Enqueue(pendingTitle, magnet, "", 0, "Torrent");
            win.Close();
            ShowPage("Downloads");
        };
        row.Children.Add(fileBtn);
        row.Children.Add(addBtn);
        panel.Children.Add(row);
        win.Content = panel;
        win.ShowDialog();
    }

    private static long DirectorySize(string path)
    {
        try
        {
            if (!Directory.Exists(path)) return 0;
            return new DirectoryInfo(path)
                .EnumerateFiles("*", SearchOption.AllDirectories)
                .Sum(f => { try { return f.Length; } catch { return 0L; } });
        }
        catch
        {
            return 0;
        }
    }

    private void RefreshStorageInfo()
    {
        var cache = DirectorySize(CefProfileDir);
        var downloads = DirectorySize(DownloadPaths.DownloadFolder);
        string free;
        try
        {
            var drive = new DriveInfo(Path.GetPathRoot(
                DownloadPaths.DownloadFolder) ?? "C:\\");
            free = DownloadEngine.FormatBytes(drive.AvailableFreeSpace);
        }
        catch
        {
            free = "?";
        }
        ToolsStorageInfo.Text =
            "Cache browser: " + DownloadEngine.FormatBytes(cache)
            + " • Folder unduhan: " + DownloadEngine.FormatBytes(downloads)
            + " • Sisa disk: " + free;
        ToolsToastCheck.IsChecked = MjrSettings.Load().DownloadToastEnabled;
    }

    private void ToolsClearCache_Click(object sender, RoutedEventArgs e)
    {
        // Cache CEF yang sedang dipakai terkunci; hapus yang bisa,
        // laporkan yang terbebas. Cookie/login tidak disentuh
        // (folder Cache + Code Cache + GPUCache saja).
        long freed = 0;
        foreach (var sub in new[] { "Cache", "Code Cache", "GPUCache" })
        {
            var dir = Path.Combine(CefProfileDir, sub);
            if (!Directory.Exists(dir)) continue;
            foreach (var file in Directory.EnumerateFiles(
                dir, "*", SearchOption.AllDirectories))
            {
                try
                {
                    var len = new FileInfo(file).Length;
                    File.Delete(file);
                    freed += len;
                }
                catch { }
            }
        }
        StatusText.Text = "Cache dibersihkan: "
            + DownloadEngine.FormatBytes(freed) + " terbebas.";
        RefreshStorageInfo();
    }

    private void ToolsToastCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded) return;
        var s = MjrSettings.Load();
        s.DownloadToastEnabled = ToolsToastCheck.IsChecked == true;
        s.Save();
    }

    // --- Gap batch 2 (v0.8.8): bookmark, riwayat tab, unduh media ---
    private static void RecordNavHistory(BrowserTab tab, string addr)
    {
        if (string.IsNullOrEmpty(addr) || addr == "about:blank") return;
        if (tab.NavIndex >= 0 && tab.NavIndex < tab.NavHistory.Count
            && tab.NavHistory[tab.NavIndex] == addr)
            return;
        // Navigasi mundur/maju bawaan CEF: alamat cocok dengan
        // tetangga posisi sekarang = geser posisi, bukan entri baru.
        if (tab.NavIndex > 0 && tab.NavHistory[tab.NavIndex - 1] == addr)
        {
            tab.NavIndex--;
            return;
        }
        if (tab.NavIndex >= 0 && tab.NavIndex + 1 < tab.NavHistory.Count
            && tab.NavHistory[tab.NavIndex + 1] == addr)
        {
            tab.NavIndex++;
            return;
        }
        if (tab.NavIndex + 1 < tab.NavHistory.Count)
            tab.NavHistory.RemoveRange(tab.NavIndex + 1,
                tab.NavHistory.Count - tab.NavIndex - 1);
        tab.NavHistory.Add(addr);
        if (tab.NavHistory.Count > 100) tab.NavHistory.RemoveAt(0);
        tab.NavIndex = tab.NavHistory.Count - 1;
    }

    private void BackButton_RightClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
        => ShowNavHistoryMenu(BackButton, back: true);

    private void ForwardButton_RightClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
        => ShowNavHistoryMenu(ForwardButton, back: false);

    /// <summary>Riwayat back/forward per tab (port BackForwardHistoryView
    /// iOS): klik-kanan tombol kembali/maju.</summary>
    private void ShowNavHistoryMenu(Button anchor, bool back)
    {
        var tab = _activeTab;
        if (tab == null) return;
        var menu = new ContextMenu();
        var entries = back
            ? Enumerable.Range(0, Math.Max(0, tab.NavIndex)).Reverse()
            : Enumerable.Range(tab.NavIndex + 1,
                Math.Max(0, tab.NavHistory.Count - tab.NavIndex - 1));
        var any = false;
        foreach (var i in entries.Take(15))
        {
            any = true;
            var url = tab.NavHistory[i];
            var idx = i;
            menu.Items.Add(MenuEntry(url, () =>
            {
                tab.NavIndex = idx;
                tab.Browser.Load(url);
            }));
        }
        if (!any)
            menu.Items.Add(new MenuItem
            {
                Header = back ? "Tidak ada riwayat mundur" : "Tidak ada riwayat maju",
                IsEnabled = false,
            });
        ShowMenuUnder(anchor, menu);
    }

    /// <summary>Manajer bookmark (port BookmarksView iOS): cari, buka,
    /// hapus, impor/ekspor HTML Netscape (Chrome/Safari/Firefox).</summary>
    private void ShowBookmarksManager()
    {
        var win = new Window
        {
            Title = "Bookmark",
            Width = 560,
            Height = 520,
            Owner = this,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = (System.Windows.Media.Brush)FindResource("MjrBackground"),
        };
        var root = new DockPanel { Margin = new Thickness(16) };
        var search = new TextBox { Margin = new Thickness(0, 0, 0, 8) };
        DockPanel.SetDock(search, Dock.Top);
        root.Children.Add(search);
        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Margin = new Thickness(0, 8, 0, 0),
        };
        DockPanel.SetDock(buttons, Dock.Bottom);
        var list = new ListBox();
        root.Children.Add(buttons);
        root.Children.Add(list);

        void Refresh()
        {
            var q = search.Text.Trim();
            list.Items.Clear();
            foreach (var b in MjrSettings.Load().Bookmarks)
            {
                if (q.Length > 0
                    && !b.Title.Contains(q, StringComparison.OrdinalIgnoreCase)
                    && !b.Url.Contains(q, StringComparison.OrdinalIgnoreCase))
                    continue;
                var stack = new StackPanel();
                stack.Children.Add(new TextBlock { Text = b.Title });
                stack.Children.Add(new TextBlock
                {
                    Text = b.Url,
                    Foreground = (System.Windows.Media.Brush)FindResource("MjrMuted"),
                    FontSize = 11,
                });
                list.Items.Add(new ListBoxItem { Content = stack, Tag = b });
            }
        }

        search.TextChanged += (_, _) => Refresh();
        list.MouseDoubleClick += (_, _) =>
        {
            if (list.SelectedItem is ListBoxItem { Tag: Bookmark b })
            {
                NewTab(b.Url);
                win.Close();
            }
        };

        var openBtn = new Button { Content = "Buka", Padding = new Thickness(14, 4, 14, 4) };
        openBtn.Click += (_, _) =>
        {
            if (list.SelectedItem is ListBoxItem { Tag: Bookmark b })
            {
                NewTab(b.Url);
                win.Close();
            }
        };
        var delBtn = new Button
        {
            Content = "Hapus",
            Padding = new Thickness(14, 4, 14, 4),
            Margin = new Thickness(8, 0, 0, 0),
        };
        delBtn.Click += (_, _) =>
        {
            if (list.SelectedItem is ListBoxItem { Tag: Bookmark b })
            {
                var s = MjrSettings.Load();
                s.Bookmarks.RemoveAll(x => x.Id == b.Id);
                s.Save();
                Refresh();
            }
        };
        var importBtn = new Button
        {
            Content = "Impor HTML…",
            Padding = new Thickness(14, 4, 14, 4),
            Margin = new Thickness(8, 0, 0, 0),
        };
        importBtn.Click += (_, _) =>
        {
            var dlg = new Microsoft.Win32.OpenFileDialog
            {
                Filter = "Bookmark HTML (*.html;*.htm)|*.html;*.htm|Semua file (*.*)|*.*",
            };
            if (dlg.ShowDialog() != true) return;
            try
            {
                var imported = BookmarkHtml.Parse(File.ReadAllText(dlg.FileName));
                var s = MjrSettings.Load();
                var added = 0;
                foreach (var b in imported)
                {
                    if (s.Bookmarks.Any(x => x.Url == b.Url)) continue;
                    s.Bookmarks.Add(b);
                    added++;
                }
                s.Save();
                Refresh();
                StatusText.Text = added + " bookmark diimpor ("
                    + (imported.Count - added) + " duplikat dilewati).";
            }
            catch (Exception ex)
            {
                StatusText.Text = "Impor bookmark gagal: " + ex.Message;
            }
        };
        var exportBtn = new Button
        {
            Content = "Ekspor HTML…",
            Padding = new Thickness(14, 4, 14, 4),
            Margin = new Thickness(8, 0, 0, 0),
        };
        exportBtn.Click += (_, _) =>
        {
            var dlg = new Microsoft.Win32.SaveFileDialog
            {
                Filter = "Bookmark HTML (*.html)|*.html",
                FileName = "mjr-bookmarks.html",
            };
            if (dlg.ShowDialog() != true) return;
            File.WriteAllText(dlg.FileName,
                BookmarkHtml.Build(MjrSettings.Load().Bookmarks));
            StatusText.Text = "Bookmark diekspor.";
        };
        buttons.Children.Add(openBtn);
        buttons.Children.Add(delBtn);
        buttons.Children.Add(importBtn);
        buttons.Children.Add(exportBtn);
        Refresh();
        win.Content = root;
        win.ShowDialog();
    }

    /// <summary>Unduh semua gambar/media halaman jadi satu ZIP (port
    /// iOS). Maks 100 berkas; yang gagal dilewati dan dihitung.</summary>
    private async void DownloadAllMediaZip(bool imagesOnly)
    {
        var tab = _activeTab;
        if (tab == null || string.IsNullOrEmpty(tab.Browser.Address)) return;
        var js = imagesOnly
            ? "JSON.stringify([...new Set([...document.images].map(i=>i.currentSrc||i.src).filter(u=>u&&u.startsWith('http')))])"
            : "JSON.stringify([...new Set([...document.querySelectorAll('img,video,audio,source')].map(e=>e.currentSrc||e.src).filter(u=>u&&u.startsWith('http')))])";
        string json;
        try
        {
            var result = await tab.Browser.GetMainFrame()
                .EvaluateScriptAsync(js);
            json = result.Result?.ToString() ?? "[]";
        }
        catch
        {
            StatusText.Text = "Tidak bisa membaca media halaman ini.";
            return;
        }
        List<string> urls;
        try
        {
            urls = System.Text.Json.JsonSerializer
                .Deserialize<List<string>>(json) ?? [];
        }
        catch
        {
            urls = [];
        }
        if (urls.Count == 0)
        {
            StatusText.Text = imagesOnly
                ? "Tidak ada gambar di halaman ini."
                : "Tidak ada media di halaman ini.";
            return;
        }
        urls = urls.Take(100).ToList();
        var host = SiteSettingsStore.HostOf(tab.Browser.Address) ?? "halaman";
        var zipName = DownloadPaths.UniqueTargetPath(
            (imagesOnly ? "gambar-" : "media-") + host + ".zip");
        StatusText.Text = "Mengunduh " + urls.Count + " berkas…";
        var ok = 0;
        var fail = 0;
        try
        {
            using var http = new System.Net.Http.HttpClient
            {
                Timeout = TimeSpan.FromSeconds(30),
            };
            http.DefaultRequestHeaders.UserAgent.ParseAdd(DefaultDesktopUa);
            using var zip = System.IO.Compression.ZipFile.Open(
                zipName, System.IO.Compression.ZipArchiveMode.Create);
            var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var url in urls)
            {
                try
                {
                    var bytes = await http.GetByteArrayAsync(url);
                    var name = Path.GetFileName(new Uri(url).AbsolutePath);
                    if (string.IsNullOrWhiteSpace(name)) name = "berkas";
                    var baseName = name;
                    var n = 1;
                    while (!used.Add(name))
                        name = Path.GetFileNameWithoutExtension(baseName)
                            + "-" + (++n) + Path.GetExtension(baseName);
                    var entry = zip.CreateEntry(name);
                    await using var stream = entry.Open();
                    await stream.WriteAsync(bytes);
                    ok++;
                }
                catch
                {
                    fail++;
                }
            }
        }
        catch (Exception ex)
        {
            StatusText.Text = "ZIP media gagal: " + ex.Message;
            return;
        }
        StatusText.Text = "ZIP tersimpan: " + Path.GetFileName(zipName)
            + " (" + ok + " berkas" + (fail > 0 ? ", " + fail + " gagal" : "") + ").";
        if (MjrSettings.Load().DownloadToastEnabled)
            ShowToast("ZIP media selesai", Path.GetFileName(zipName));
    }

    // --- Gap batch 3 (v0.8.8): privasi, cookie, hapus data ---
    /// <summary>Laporan privasi Activity Rings (port Opsi 7 iOS):
    /// tiga cincin 7 hari — pelacak diblokir, situs dikunjungi,
    /// host unik — dari BlockStatsStore + riwayat browser asli.
    /// Blokir hanya terhitung saat mode Ketat nyala.</summary>
    private void ShowPrivacyReport()
    {
        var blocked7 = BlockStatsStore.CountSince(7);
        var blocked30 = BlockStatsStore.CountSince(30);
        var history = BrowserHistoryStore.Load()
            .Where(h => h.Date >= DateTime.UtcNow.AddDays(-7)).ToList();
        var hosts = history
            .Select(h => SiteSettingsStore.HostOf(h.Url))
            .Where(h => h != null).Distinct().Count();

        var win = new Window
        {
            Title = "Laporan Privasi",
            Width = 480,
            Height = 560,
            Owner = this,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = (System.Windows.Media.Brush)FindResource("MjrBackground"),
        };
        var panel = new StackPanel { Margin = new Thickness(20) };

        // Cincin konsentris: nilai diskalakan log supaya angka kecil
        // tetap terlihat; label angka aslinya di samping.
        var rings = new System.Windows.Controls.Canvas
        {
            Width = 190,
            Height = 190,
            HorizontalAlignment = HorizontalAlignment.Center,
        };
        void Ring(double radius, double fraction, string color)
        {
            var bg = new System.Windows.Shapes.Ellipse
            {
                Width = radius * 2,
                Height = radius * 2,
                Stroke = (System.Windows.Media.Brush)FindResource("MjrBorder"),
                StrokeThickness = 14,
            };
            System.Windows.Controls.Canvas.SetLeft(bg, 95 - radius);
            System.Windows.Controls.Canvas.SetTop(bg, 95 - radius);
            rings.Children.Add(bg);
            var circumference = 2 * Math.PI * radius;
            var arc = new System.Windows.Shapes.Ellipse
            {
                Width = radius * 2,
                Height = radius * 2,
                Stroke = (System.Windows.Media.Brush)
                    new System.Windows.Media.BrushConverter()
                        .ConvertFromString(color)!,
                StrokeThickness = 14,
                StrokeDashArray = new System.Windows.Media.DoubleCollection
                {
                    Math.Max(0.001, fraction) * circumference / 14.0,
                    circumference / 14.0,
                },
                StrokeDashCap = System.Windows.Media.PenLineCap.Round,
                RenderTransform = new System.Windows.Media.RotateTransform(
                    -90, radius, radius),
            };
            System.Windows.Controls.Canvas.SetLeft(arc, 95 - radius);
            System.Windows.Controls.Canvas.SetTop(arc, 95 - radius);
            rings.Children.Add(arc);
        }
        double Frac(int v) => Math.Min(1.0, Math.Log10(v + 1) / 3.0);
        Ring(88, Frac(blocked7), "#FA114F");
        Ring(68, Frac(history.Count), "#A6FF00");
        Ring(48, Frac(hosts), "#04C7DD");
        panel.Children.Add(rings);

        void Legend(string color, string label, int value)
        {
            var row = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Margin = new Thickness(0, 6, 0, 0),
            };
            row.Children.Add(new System.Windows.Shapes.Ellipse
            {
                Width = 12,
                Height = 12,
                Fill = (System.Windows.Media.Brush)
                    new System.Windows.Media.BrushConverter()
                        .ConvertFromString(color)!,
                Margin = new Thickness(0, 2, 8, 0),
            });
            row.Children.Add(new TextBlock
            {
                Text = label + ": " + value,
                FontWeight = FontWeights.SemiBold,
            });
            panel.Children.Add(row);
        }
        Legend("#FA114F", "Pelacak diblokir (7 hari)", blocked7);
        Legend("#7BC800", "Situs dikunjungi (7 hari)", history.Count);
        Legend("#04C7DD", "Host unik (7 hari)", hosts);
        panel.Children.Add(new TextBlock
        {
            Text = "Pelacak diblokir 30 hari: " + blocked30
                + ". Blokir hanya terhitung saat Perlindungan pelacakan "
                + "Ketat nyala (Tools) — mode Standar tidak memblokir.",
            TextWrapping = TextWrapping.Wrap,
            Foreground = (System.Windows.Media.Brush)FindResource("MjrMuted"),
            Margin = new Thickness(0, 12, 0, 0),
        });
        var top = BlockStatsStore.TopTrackers(30);
        if (top.Count > 0)
        {
            panel.Children.Add(new TextBlock
            {
                Text = "Pelacak terbanyak (30 hari):",
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(0, 12, 0, 4),
            });
            foreach (var (host, count) in top)
                panel.Children.Add(new TextBlock
                {
                    Text = "• " + host + " — " + count + "×",
                });
        }
        var topSites = BlockStatsStore.TopSites(30);
        if (topSites.Count > 0)
        {
            panel.Children.Add(new TextBlock
            {
                Text = "Situs dengan pelacak terbanyak (30 hari):",
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(0, 12, 0, 4),
            });
            foreach (var (host, count) in topSites)
                panel.Children.Add(new TextBlock
                {
                    Text = "• " + host + " — " + count + "×",
                });
        }
        win.Content = new ScrollViewer { Content = panel };
        win.ShowDialog();
    }

    // Port iOS v1.3.51: pilih profil yang telah disimpan, tanpa membuka pengaturan.
    private MenuItem BuildQuickProxyMenu()
    {
        var menu = new MenuItem { Header = "Ganti proxy (restart)" };
        var settings = MjrSettings.Load();
        void Add(string label, ProxyProfile? profile)
        {
            var item = new MenuItem
            {
                Header = label, IsCheckable = true,
                IsChecked = profile == null ? !settings.Proxy.Enabled
                    : settings.Proxy.Enabled && profile.Matches(settings.Proxy.Host, settings.Proxy.Port, settings.Proxy.Type),
            };
            item.Click += (_, _) =>
            {
                var s = MjrSettings.Load();
                s.Proxy.Enabled = profile != null;
                if (profile != null)
                {
                    s.Proxy.Host = profile.Host; s.Proxy.Port = profile.Port; s.Proxy.Type = profile.Type;
                }
                s.Save();
                StatusText.Text = "Proxy tersimpan — restart aplikasi agar berlaku untuk CEF.";
            };
            menu.Items.Add(item);
        }
        Add("Tanpa proxy MJR (proxy sistem)", null);
        foreach (var p in settings.ProxyProfiles.Where(p => ProxyProfile.IsValid(p.Host, p.Port, p.Type)))
            Add(p.ToString(), p);
        menu.Items.Add(new Separator());
        menu.Items.Add(MenuEntry("Kelola profil…", () => new ProxyWindow { Owner = this }.ShowDialog()));
        return menu;
    }

    /// Hapus data origin pada konteks tab aktif, tidak memakai cookie manager global.
    /// CDP membersihkan storage termasuk HttpOnly cookies, IndexedDB, Cache Storage, OPFS;
    /// sessionStorage pada dokumen aktif dibersihkan terpisah.
    private async void DeleteCurrentSiteData()
    {
        var tab = _activeTab;
        var url = tab?.Browser.Address;
        if (tab == null || !Uri.TryCreate(url, UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        { StatusText.Text = "Buka dulu halaman web untuk menghapus data situsnya."; return; }
        var origin = uri.GetLeftPart(UriPartial.Authority);
        var confirm = MessageBox.Show(
            "Hapus data " + origin + " pada profil tab ini? Kamu dapat keluar dari akun pada situs tersebut.",
            "Hapus data situs ini", MessageBoxButton.YesNo, MessageBoxImage.Warning);
        if (confirm != MessageBoxResult.Yes || tab.Browser.Address != url) return;
        try
        {
            using var devtools = tab.Browser.GetDevToolsClient();
            var client = new CefSharp.DevTools.Storage.StorageClient(devtools);
            var result = await client.ClearDataForOriginAsync(origin, "all");
            if (!result.Success) throw new InvalidOperationException("CEF gagal menghapus penyimpanan origin.");
            if (tab.Browser.Address == url)
            {
                var session = await tab.Browser.GetMainFrame().EvaluateScriptAsync(
                    "(function(){if(location.origin!==" + JsonSerializer.Serialize(origin) + ")throw Error('Origin changed');sessionStorage.clear();return true;})()");
                if (!session.Success) throw new InvalidOperationException("sessionStorage gagal dibersihkan.");
                if (tab.Browser.Address == url) tab.Browser.Reload();
            }
            StatusText.Text = "Pembersihan penyimpanan " + origin + " selesai.";
        }
        catch (Exception ex)
        {
            StatusText.Text = "Pembersihan data situs belum lengkap: " + ex.Message;
        }
    }

    /// <summary>Cookie situs ini (port CookiesView iOS): daftar nama
    /// + domain, hapus per cookie atau semua cookie situs ini.
    /// Nilai cookie tidak ditampilkan.</summary>
    private async void ShowCookiesDialog()
    {
        var url = _activeTab?.Browser.Address;
        if (string.IsNullOrEmpty(url) || url == "about:blank")
        {
            StatusText.Text = "Buka dulu halaman web untuk melihat cookie.";
            return;
        }
        var host = SiteSettingsStore.HostOf(url) ?? url;
        List<CefSharp.Cookie> cookies;
        try
        {
            cookies = await Cef.GetGlobalCookieManager()
                .VisitUrlCookiesAsync(url, true);
        }
        catch (Exception ex)
        {
            StatusText.Text = "Cookie tidak bisa dibaca: " + ex.Message;
            return;
        }
        var win = new Window
        {
            Title = "Cookie — " + host,
            Width = 520,
            Height = 460,
            Owner = this,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = (System.Windows.Media.Brush)FindResource("MjrBackground"),
        };
        var root = new DockPanel { Margin = new Thickness(16) };
        var header = new TextBlock
        {
            Text = cookies.Count + " cookie untuk " + host
                + " (nilai tidak ditampilkan).",
            Margin = new Thickness(0, 0, 0, 8),
        };
        DockPanel.SetDock(header, Dock.Top);
        root.Children.Add(header);
        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Margin = new Thickness(0, 8, 0, 0),
        };
        DockPanel.SetDock(buttons, Dock.Bottom);
        var list = new ListBox();
        foreach (var c in cookies)
        {
            list.Items.Add(new ListBoxItem
            {
                Content = c.Name + "  •  " + c.Domain
                    + (c.HttpOnly ? "  •  HttpOnly" : "")
                    + (c.Secure ? "  •  Secure" : ""),
                Tag = c,
            });
        }
        root.Children.Add(buttons);
        root.Children.Add(list);
        var delBtn = new Button { Content = "Hapus cookie terpilih", Padding = new Thickness(14, 4, 14, 4) };
        delBtn.Click += async (_, _) =>
        {
            if (list.SelectedItem is ListBoxItem { Tag: CefSharp.Cookie c })
            {
                await Cef.GetGlobalCookieManager()
                    .DeleteCookiesAsync(url, c.Name);
                list.Items.Remove(list.SelectedItem);
                StatusText.Text = "Cookie " + c.Name + " dihapus.";
            }
        };
        var delAllBtn = new Button
        {
            Content = "Hapus semua cookie situs ini",
            Padding = new Thickness(14, 4, 14, 4),
            Margin = new Thickness(8, 0, 0, 0),
        };
        delAllBtn.Click += async (_, _) =>
        {
            var n = await Cef.GetGlobalCookieManager()
                .DeleteCookiesAsync(url, null);
            list.Items.Clear();
            StatusText.Text = n + " cookie " + host + " dihapus.";
        };
        buttons.Children.Add(delBtn);
        buttons.Children.Add(delAllBtn);
        win.Content = root;
        win.ShowDialog();
    }

    /// <summary>Hapus data (port ClearDataView iOS): kategori dipilih
    /// satu-satu, tidak ada yang terhapus tanpa centang.</summary>
    private void ShowClearDataDialog()
    {
        var win = new Window
        {
            Title = "Hapus Data",
            Width = 440,
            Height = 420,
            Owner = this,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = (System.Windows.Media.Brush)FindResource("MjrBackground"),
        };
        var panel = new StackPanel { Margin = new Thickness(16) };
        panel.Children.Add(new TextBlock
        {
            Text = "Pilih data yang dihapus. Tindakan ini tidak bisa dibatalkan.",
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 12),
        });
        var historyCheck = new CheckBox
        {
            Content = "Riwayat penjelajahan (" + BrowserHistoryStore.Load().Count + ")",
            IsChecked = true,
            Margin = new Thickness(0, 0, 0, 6),
        };
        var cookieCheck = new CheckBox
        {
            Content = "Semua cookie (keluar dari semua situs)",
            Margin = new Thickness(0, 0, 0, 6),
        };
        var cacheCheck = new CheckBox
        {
            Content = "Cache browser",
            IsChecked = true,
            Margin = new Thickness(0, 0, 0, 6),
        };
        var readingCheck = new CheckBox
        {
            Content = "Daftar bacaan (" + ReadingListStore.Load().Count + ")",
            Margin = new Thickness(0, 0, 0, 6),
        };
        var statsCheck = new CheckBox
        {
            Content = "Statistik blokir pelacak",
            Margin = new Thickness(0, 0, 0, 6),
        };
        var bookmarkCheck = new CheckBox
        {
            Content = "Bookmark (" + MjrSettings.Load().Bookmarks.Count + ")",
            Margin = new Thickness(0, 0, 0, 12),
        };
        panel.Children.Add(historyCheck);
        panel.Children.Add(cookieCheck);
        panel.Children.Add(cacheCheck);
        panel.Children.Add(readingCheck);
        panel.Children.Add(statsCheck);
        panel.Children.Add(bookmarkCheck);
        var clearBtn = new Button
        {
            Content = "Hapus yang dipilih",
            Padding = new Thickness(16, 6, 16, 6),
            HorizontalAlignment = HorizontalAlignment.Left,
        };
        clearBtn.Click += async (_, _) =>
        {
            var done = new List<string>();
            if (historyCheck.IsChecked == true)
            {
                BrowserHistoryStore.Clear();
                HistoryStore.Clear();
                done.Add("riwayat");
            }
            if (cookieCheck.IsChecked == true)
            {
                var n = await Cef.GetGlobalCookieManager()
                    .DeleteCookiesAsync(null, null);
                done.Add(n + " cookie");
            }
            if (cacheCheck.IsChecked == true)
            {
                ToolsClearCache_Click(this, new RoutedEventArgs());
                done.Add("cache");
            }
            if (readingCheck.IsChecked == true)
            {
                ReadingListStore.Save([]);
                done.Add("daftar bacaan");
            }
            if (statsCheck.IsChecked == true)
            {
                BlockStatsStore.Clear();
                done.Add("statistik blokir");
            }
            if (bookmarkCheck.IsChecked == true)
            {
                var s = MjrSettings.Load();
                s.Bookmarks.Clear();
                s.Save();
                done.Add("bookmark");
            }
            win.Close();
            StatusText.Text = done.Count == 0
                ? "Tidak ada yang dipilih."
                : "Terhapus: " + string.Join(", ", done) + ".";
        };
        panel.Children.Add(clearBtn);
        win.Content = panel;
        win.ShowDialog();
    }
    // --- Tab browser + buka-ulang tab (paritas v1.1.20) ---
    /// <summary>Tab baru; tanpa URL = tab halaman awal (v0.7.0, port iOS showsStartPage).
    /// incognito = konteks request terpisah tanpa cache persisten (v0.6.0, port iOS).</summary>
    private BrowserTab NewTab(string? url = null, bool incognito = false, string? groupId = null)
    {
        ChromiumWebBrowser browser;
        if (incognito)
        {
            // RequestContext tanpa CachePath = penyimpanan in-memory (ala
            // incognito Chrome). Disetel SEBELUM Load — tidak bisa diganti
            // setelah browser dibuat.
            browser = new ChromiumWebBrowser();
            browser.RequestContext = new RequestContext(new RequestContextSettings { CachePath = "" });
        }
        else
        {
            browser = new ChromiumWebBrowser();
        }
        // v0.8.2: tangkap Ctrl+ saat fokus di halaman (OnKeyDown WPF tidak
        // menerima tombol saat CEF fokus — lihat MjrKeyboardHandler).
        browser.KeyboardHandler = new MjrKeyboardHandler(this);
        var bridge = new BrowserBridge(browser);
        var tab = new BrowserTab { Id = Guid.NewGuid(), Browser = browser, Bridge = bridge, IsIncognito = incognito, GroupId = groupId, IsStartPage = url == null };
        bridge.Scope = tab.Id.ToString();
        bridge.MediaFound += json => Dispatcher.Invoke(() =>
        {
            // Media tab latar tidak boleh menguasai tombol "Unduh video".
            if (_activeTab != tab) return;
            if (json.Contains("\"panel\""))
            {
                // Panel melayang ala IDM di halaman (v0.8.18):
                // alur sama tombol Unduh video toolbar.
                _lastMediaJson = "";
                DownloadVideo_Click(this, new RoutedEventArgs());
                return;
            }
            _lastMediaJson = json;
            StatusText.Text = "Media ditemukan: " + json;
        });
        bridge.ShareRequested += json =>
            Dispatcher.Invoke(() => StatusText.Text = "Share Terabox: " + json);
        bridge.DevToolsMessage += json => DevToolsStore.Instance.RecordFromJson(tab.Id.ToString(), json);
        bridge.MeterMessage += json => Dispatcher.Invoke(() => ShowMeterConfirmation(tab, json));
        bridge.LoginSubmitted += sub =>
            Dispatcher.Invoke(() => OnLoginSubmitted(tab, sub));
        bridge.LoadFinished += (url, status) => Dispatcher.Invoke(() =>
        {
            if (_activeTab != tab) { tab.PendingLoadError = status >= 400 ? LoadErrorInfo.ForHttpStatus(status, url) : null; return; }
            if (status >= 400) OnLoadError(tab, LoadErrorInfo.ForHttpStatus(status, url));
            else tab.PendingLoadError = null;
        });
        browser.LoadError += (_, e) => Dispatcher.Invoke(() =>
        {
            // Hanya frame utama; ERR_ABORTED (navigasi dibatalkan) bukan error halaman.
            try { if (e.Frame != null && !e.Frame.IsMain) return; } catch { }
            var info = LoadErrorInfo.ForNetworkError((int)e.ErrorCode, e.FailedUrl);
            if (!LoadErrorInfo.ShouldShowNetworkError((int)e.ErrorCode)) return;
            OnLoadError(tab, info);
        });
        bridge.LogMessage += msg => Dispatcher.Invoke(() =>
        {
            if (msg.StartsWith("MJR_HIDE|")) OnHideSelector(msg[9..]);
            else StatusText.Text = msg;
        });
        browser.AddressChanged += (_, e) => Dispatcher.Invoke(() =>
        {
            var newAddr = e.NewValue as string ?? string.Empty;
            RecordNavHistory(tab, newAddr);
            if (_activeTab != tab) return;
            var addr = newAddr;
            _currentAddress = addr;
            UpdateAddressPill();
            // Navigasi baru membersihkan error muat sebelumnya (seperti iOS clearLoadError).
            tab.PendingLoadError = null;
            if (addr.Length > 0 && tab.IsStartPage)
            {
                tab.IsStartPage = false;
                StartPagePanel.Visibility = Visibility.Collapsed;
            }
            ApplySiteSettings(tab);
        });
        browser.TitleChanged += (_, e) => Dispatcher.Invoke(() =>
        {
            var title = e.NewValue?.ToString();
            tab.Title = string.IsNullOrWhiteSpace(title) ? tab.Browser.Address : title!;
            RefreshTabStrip();
        });
        browser.StatusMessage += (_, e) => Dispatcher.Invoke(() =>
        {
            if (_activeTab != tab) return;
            StatusText.Text = e.Value ?? string.Empty;
        });
        browser.LoadingStateChanged += (_, e) => Dispatcher.Invoke(() =>
        {
            if (_activeTab != tab) return;
            // Status tidak nyangkut: selesai = kosong (hover tautan
            // tetap tampil lewat StatusMessage).
            StatusText.Text = e.IsLoading ? "Memuat…" : string.Empty;
            BackButton.IsEnabled = e.CanGoBack;
            ForwardButton.IsEnabled = e.CanGoForward;
            UpdateAddressPill();
            // v0.7.0: halaman selesai dimuat = terapkan zoom per situs +
            // perbaikan viewport pinch-zoom + catat riwayat browser.
            if (!e.IsLoading && !tab.IsIncognito && !string.IsNullOrEmpty(tab.Browser.Address)
                && tab.Browser.Address != "about:blank")
            {
                ApplyZoom(tab);
                BrowserHistoryStore.Add(tab.Title, tab.Browser.Address);
            }
            // v0.7.0 Batch D: push aturan intercept ke halaman (juga tab
            // incognito — intercept itu alat, bukan riwayat).
            if (!e.IsLoading && !string.IsNullOrEmpty(tab.Browser.Address)
                && tab.Browser.Address != "about:blank")
            {
                tab.Browser.GetMainFrame()?.ExecuteJavaScriptAsync(_interceptRules.BuildPushScript());
                ApplyHideRules(tab);
                if (tab.IsMuted) ApplyMute(tab);
                // v0.8.8 freeze timer per situs: bersihkan interval
                // lama + lumpuhkan timer baru di halaman ini.
                var host = SiteSettingsStore.HostOf(tab.Browser.Address);
                if (host != null && SiteSettingsStore.GetForHost(
                        MjrSettings.Load().SiteSettings, host).FreezeTimers)
                {
                    tab.Browser.GetMainFrame()?.ExecuteJavaScriptAsync(
                        "(function(){if(window.__mjrFrozen)return;window.__mjrFrozen=1;"
                        + "for(var i=1;i<10000;i++){clearInterval(i);clearTimeout(i);}"
                        + "window.setTimeout=function(){return 0;};"
                        + "window.setInterval=function(){return 0;};})();");
                }
            }
        });
        if (url != null) browser.Load(url);
        _tabs.Add(tab);
        _tabLastUsedAt[tab.Id] = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        BrowserHost.Children.Add(browser);
        browser.Visibility = Visibility.Collapsed;
        ActivateTab(tab);
        PersistTabs();
        return tab;
    }

    private void ActivateTab(BrowserTab tab)
    {
        _activeTab = tab;
        _tabLastUsedAt[tab.Id] = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        if (_splitTab != null && _splitTab != tab) LayoutSplit();
        else foreach (var t in _tabs) t.Browser.Visibility = t == tab ? Visibility.Visible : Visibility.Collapsed;
        _currentAddress = tab.IsStartPage ? string.Empty : (tab.Browser.Address ?? string.Empty);
        UpdateAddressPill();
        StartPagePanel.Visibility = tab.IsStartPage ? Visibility.Visible : Visibility.Collapsed;
        if (tab.IsStartPage) BuildStartPage();
        RefreshTabStrip();
        PersistTabs();
        ShowPendingLoadError(tab);
    }

    /// <summary>Tampilkan sheet error yang tertunda untuk tab ini (sekali, lalu dibersihkan).</summary>
    private void ShowPendingLoadError(BrowserTab tab)
    {
        var pending = tab.PendingLoadError;
        if (pending == null) return;
        tab.PendingLoadError = null;
        var win = new LoadErrorWindow(pending, () => tab.Browser.Reload()) { Owner = this };
        win.ShowDialog();
    }

    /// <summary>Catat error muat untuk tab; tampilkan sheet-nya bila tab sedang aktif.</summary>
    private void OnLoadError(BrowserTab tab, LoadErrorInfo info)
    {
        tab.PendingLoadError = info;
        if (_activeTab != tab) return;
        ShowPendingLoadError(tab);
    }

    // --- Persistensi tab (F5, port Android TabStore Batch C / iOS saveTabs) ---
    /// <summary>
    /// Simpan tab biasa ke disk (TabStore). Tab incognito dan tab halaman
    /// awal dibuang oleh TabStore.Serialize — tidak pernah tertulis.
    /// Gagal tulis tidak mengganggu tab yang sedang berjalan.
    /// </summary>
    private void PersistTabs()
    {
        try
        {
            var records = _tabs.Select(t => new SavedTabRecord(
                t.Id.ToString(),
                t.Title,
                t.IsStartPage ? "" : (t.Browser.Address ?? ""),
                t.GroupId,
                _tabLastUsedAt.TryGetValue(t.Id, out var at) ? at : DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
                t.IsIncognito,
                t.IsPinned)).ToList();
            TabStore.Save(records, _activeTab?.Id.ToString());
        }
        catch { }
    }

    /// <summary>
    /// Pulihkan tab tersimpan saat launch. Mengembalikan true bila ada
    /// tab yang dipulihkan (tab dimuat segar dari URL-nya — state CEF
    /// tidak disimpan di disk, sama seperti iOS reload segar; riwayat
    /// back/forward tidak dipulihkan). False = tidak ada file/isi:
    /// pemanggil memakai jalur tab awal lama.
    /// </summary>
    private bool RestorePersistedTabs()
    {
        SavedTabSession session;
        try { session = TabStore.Load(); } catch { return false; }
        if (session.Tabs.Count == 0) return false;
        BrowserTab? active = null;
        foreach (var r in session.Tabs)
        {
            var tab = NewTab(r.Url, groupId: r.GroupId);
            tab.Title = r.Title;
            tab.IsPinned = r.IsPinned;
            _tabLastUsedAt[tab.Id] = r.LastUsedAtUnixMs;
            if (r.Id == session.ActiveTabId) active = tab;
        }
        if (active != null) ActivateTab(active);
        RefreshTabStrip();
        PersistTabs();
        return true;
    }

    // --- Baca meter tahap E1 (F5, port Android MeterOcrFlow) ---
    /// <summary>
    /// Terima pesan bridge MjrMeterOCR dari auto-normal.js (hanya host
    /// inspeksi yang boleh membuka konfirmasi — pertahanan kedua di
    /// samping gate JS). Foto hanya di memori; isi/batal dieksekusi
    /// lewat __mjrMeterFill/__mjrMeterDone setelah pengguna memutuskan.
    /// </summary>
    private void ShowMeterConfirmation(BrowserTab tab, string json)
    {
        var request = MeterRequestParser.Parse(json);
        if (request == null) return;
        var address = tab.Browser.Address ?? "";
        if (!MeterInspection.IsInspectionUrl(address)) return;
        var photoBytes = MeterPhoto.DecodeDataUrl(request.ImageDataUrl);
        var win = new MeterConfirmWindow(
            request,
            photoBytes,
            fill =>
            {
                tab.Browser.GetMainFrame()?.ExecuteJavaScriptAsync(MeterFillScript.BuildFillScript(request, fill));
            },
            () =>
            {
                tab.Browser.GetMainFrame()?.ExecuteJavaScriptAsync(MeterFillScript.BuildDoneScript(request));
            })
        { Owner = this };
        win.ShowDialog();
    }

    /// <summary>Cache favicon per host (tab pil + halaman awal).</summary>
    private readonly Dictionary<string, System.Windows.Media.ImageSource?> _faviconCache = new();

    /// <summary>Favicon situs dari /favicon.ico origin-nya sendiri
    /// (tanpa layanan pihak ketiga). Null = pakai ikon globe.</summary>
    private System.Windows.Media.ImageSource? FaviconFor(string? url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)
            || uri.Scheme is not ("http" or "https"))
            return null;
        if (_faviconCache.TryGetValue(uri.Host, out var cached)) return cached;
        System.Windows.Media.ImageSource? image = null;
        try
        {
            var bmp = new System.Windows.Media.Imaging.BitmapImage();
            bmp.BeginInit();
            bmp.UriSource = new Uri(uri.GetLeftPart(UriPartial.Authority) + "/favicon.ico");
            bmp.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
            bmp.DecodePixelWidth = 32;
            bmp.EndInit();
            image = bmp;
        }
        catch
        {
            image = null;
        }
        _faviconCache[uri.Host] = image;
        return image;
    }

    /// <summary>Tab pil melayang ala Safari (H1): favicon + judul +
    /// tombol tutup dalam satu pil; aktif = kartu terang, grup =
    /// garis warna di bawah pil.</summary>
    private void RefreshTabStrip()
    {
        TabStrip.Children.Clear();
        var groups = MjrSettings.Load().TabGroups;
        foreach (var tab in _tabs.OrderByDescending(t => t.IsPinned))
        {
            var active = tab == _activeTab;
            var group = tab.GroupId == null ? null : groups.FirstOrDefault(g => g.Id == tab.GroupId);

            var content = new StackPanel { Orientation = Orientation.Horizontal };
            var favicon = FaviconFor(tab.Browser.Address);
            if (favicon != null && !tab.IsIncognito)
            {
                content.Children.Add(new Image
                {
                    Source = favicon,
                    Width = 16,
                    Height = 16,
                    Margin = new Thickness(0, 0, 6, 0),
                    VerticalAlignment = VerticalAlignment.Center,
                });
            }
            else
            {
                // Fallback favicon: inisial huruf berwarna (v0.8.18),
                // tidak pernah kotak kosong.
                var initial = tab.IsIncognito ? "P"
                    : (tab.Title.Length > 0 ? tab.Title[..1].ToUpperInvariant() : "M");
                var chip = new Border
                {
                    Width = 16, Height = 16, CornerRadius = new CornerRadius(4),
                    Margin = new Thickness(0, 0, 6, 0),
                    Background = new System.Windows.Media.SolidColorBrush(
                        System.Windows.Media.Color.FromRgb(15, 118, 110)),
                    Child = new TextBlock
                    {
                        Text = initial, FontSize = 10, FontWeight = FontWeights.Bold,
                        Foreground = System.Windows.Media.Brushes.White,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center,
                    },
                };
                content.Children.Add(chip);
            }
            if (tab.IsMuted)
            {
                var muteBtn = new Button
                {
                    Content = "\uE74F",
                    FontFamily = (System.Windows.Media.FontFamily)FindResource("MjrIconFont"),
                    FontSize = 11, Width = 20, Height = 20,
                    Background = System.Windows.Media.Brushes.Transparent,
                    BorderThickness = new Thickness(0),
                    ToolTip = I18n.Tr("Bunyikan lagi"),
                };
                var mt = tab;
                muteBtn.Click += (_, _) => ToggleMute(mt);
                content.Children.Add(muteBtn);
            }
            if (!tab.IsPinned) content.Children.Add(new TextBlock
            {
                Text = tab.Title.Length > 24 ? tab.Title[..24] + "…" : tab.Title,
                FontWeight = active ? FontWeights.SemiBold : FontWeights.Normal,
                VerticalAlignment = VerticalAlignment.Center,
                MaxWidth = 180,
                TextTrimming = TextTrimming.CharacterEllipsis,
            });

            var t = tab;
            var close = new Button
            {
                Content = "×",
                FontFamily = (System.Windows.Media.FontFamily)FindResource("MjrIconFont"),
                FontSize = 10,
                Width = 22,
                Height = 22,
                Margin = new Thickness(6, 0, 0, 0),
                Padding = new Thickness(0),
                Background = System.Windows.Media.Brushes.Transparent,
                BorderThickness = new Thickness(0),
                ToolTip = "Tutup tab (Ctrl+W)",
            };
            close.Click += (_, _) => CloseTab(t);
            if (!tab.IsPinned) content.Children.Add(close);

            var pill = new Border
            {
                Child = content,
                Background = (System.Windows.Media.Brush)FindResource(
                    active ? "MjrTabActive" : "MjrTabInactive"),
                BorderBrush = (System.Windows.Media.Brush)FindResource("MjrBorder"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(15),
                Padding = new Thickness(12, 5, 6, 5),
                Margin = new Thickness(0, 0, 6, 0),
                Cursor = System.Windows.Input.Cursors.Hand,
                ToolTip = tab.Browser.Address,
            };
            var tabMenu = new ContextMenu();
            tabMenu.Items.Add(MenuEntry("Duplikat tab", () =>
            {
                var addr = tab.Browser.Address;
                NewTab(string.IsNullOrEmpty(addr) || addr == "about:blank"
                    ? null : addr, tab.IsIncognito, tab.GroupId);
            }));
            tabMenu.Items.Add(MenuEntry("Tutup tab", () => CloseTab(tab)));
            tabMenu.Items.Add(MenuEntry("Tutup semua tab", CloseAllTabs));
            pill.ContextMenu = tabMenu;
            if (group != null)
            {
                try
                {
                    pill.BorderBrush = (System.Windows.Media.Brush)
                        new System.Windows.Media.BrushConverter().ConvertFromString(group.Color)!;
                    pill.BorderThickness = new Thickness(1, 1, 1, 3);
                }
                catch { }
            }
            pill.MouseLeftButtonUp += (_, e) =>
            {
                if (e.OriginalSource is not Button) ActivateTab(t);
            };
            pill.ContextMenu = BuildTabMenu(t);
            TabStrip.Children.Add(pill);
        }
        ReopenTabButton.IsEnabled = _closedTabs.Count > 0;
    }

    /// <summary>Menu klik-kanan tab (v0.6.0): pindah grup / grup baru / kelola grup.</summary>
    private ContextMenu BuildTabMenu(BrowserTab tab)
    {
        var menu = new ContextMenu();
        var settings = MjrSettings.Load();
        var moveItem = new MenuItem { Header = "Pindah ke grup" };
        var noGroup = new MenuItem { Header = "Tanpa grup" };
        noGroup.Click += (_, _) => { tab.GroupId = null; RefreshTabStrip(); };
        moveItem.Items.Add(noGroup);
        foreach (var g in settings.TabGroups)
        {
            var item = new MenuItem { Header = $"{g.Name}" };
            var gid = g.Id;
            item.Click += (_, _) => { tab.GroupId = gid; RefreshTabStrip(); };
            moveItem.Items.Add(item);
        }
        menu.Items.Add(moveItem);
        var newGroup = new MenuItem { Header = "Grup baru…" };
        newGroup.Click += (_, _) => ShowNewGroupDialog(tab);
        menu.Items.Add(newGroup);
        var manage = new MenuItem { Header = "Kelola grup…" };
        manage.Click += (_, _) => ShowManageGroupsDialog();
        menu.Items.Add(manage);
        menu.Items.Add(new Separator());
        menu.Items.Add(MenuEntry(I18n.Tr(tab.IsPinned ? "Lepas sematan" : "Sematkan tab"),
            () => TogglePin(tab)));
        menu.Items.Add(MenuEntry(I18n.Tr(tab.IsMuted ? "Bunyikan lagi" : "Bisukan tab"),
            () => ToggleMute(tab)));
        menu.Items.Add(MenuEntry(I18n.Tr(_splitTab == tab ? "Keluar split view" : "Split view dengan tab ini"),
            () => ToggleSplit(tab)));
        menu.Items.Add(MenuEntry(I18n.Tr("Tutup tab"), () => CloseTab(tab, force: true)));
        return menu;
    }

    private void CloseTab(BrowserTab tab, bool force = false)
    {
        // Tab tersemat tidak tertutup tidak sengaja (Ctrl+W/tombol
        // tutup); menu klik-kanan tetap bisa (force).
        if (tab.IsPinned && !force) return;
        if (_splitTab == tab) _splitTab = null;
        // Tab halaman awal tidak dicatat (ala iOS: tab start page tidak
        // pernah masuk tumpukan tab yang ditutup). Tab incognito juga tidak
        // dicatat (v0.6.0).
        if (!tab.IsIncognito && !tab.IsStartPage && tab.Browser.Address is { Length: > 0 } addr)
            _closedTabs.Record(tab.Title, addr);
        if (_tabs.Count == 1)
        {
            // Tab terakhir: reset jadi halaman awal yang segar (ala iOS),
            // bukan menutup jendela.
            ShowStartPage(tab);
            PersistTabs();
            return;
        }
        var idx = _tabs.IndexOf(tab);
        _tabs.Remove(tab);
        _tabLastUsedAt.Remove(tab.Id);
        BrowserHost.Children.Remove(tab.Browser);
        tab.Browser.Dispose();
        ActivateTab(_tabs[Math.Max(0, idx - 1)]);
        PersistTabs();
    }

    private void ReopenClosedTab()
    {
        var closed = _closedTabs.Reopen();
        if (closed == null) return;
        NewTab(closed.Url);
        RefreshTabStrip();
    }

    private void NewTab_Click(object sender, RoutedEventArgs e) => NewTab();

    private void NewIncognitoTab_Click(object sender, RoutedEventArgs e) => NewTab(incognito: true);

    private void ReopenTab_Click(object sender, RoutedEventArgs e) => ReopenClosedTab();

    /// <summary>Tab yang DevTools Chromium-nya sedang terbuka (F12) — untuk toggle per tab.</summary>
    private readonly HashSet<Guid> _devToolsOpen = new();

    /// <summary>F12 ala Chrome: buka/tutup DevTools Chromium asli di jendelanya sendiri (bukan DevTools kustom MJR).</summary>
    private void ToggleDevTools()
    {
        var tab = _activeTab;
        if (tab == null) return;
        if (_devToolsOpen.Contains(tab.Id))
        {
            tab.Browser.CloseDevTools();
            _devToolsOpen.Remove(tab.Id);
        }
        else
        {
            tab.Browser.ShowDevTools();
            _devToolsOpen.Add(tab.Id);
        }
        // Catatan: kalau jendela DevTools ditutup pakai tombol X-nya sendiri,
        // set ini ketinggalan satu langkah — F12 berikutnya menutup (no-op)
        // lalu F12 setelahnya membuka lagi.
    }

    /// <summary>v0.7.0 Batch D: tampilkan dialog breakpoint berikutnya
    /// (satu sekali jalan). Resolve dieval di tab asal request.</summary>
    private void ShowNextBreakpoint()
    {
        if (_bpDialogOpen || _bpQueue.Count == 0) return;
        var (scope, ev) = _bpQueue.Dequeue();
        var bpId = ev.Detail["bpId"]?.GetValue<string>() ?? "";
        var tab = _tabs.FirstOrDefault(t => t.Id.ToString() == scope);
        if (tab == null || bpId.Length == 0)
        {
            // Tab sudah ditutup — JS auto-lanjut sendiri setelah 60 dtk.
            ShowNextBreakpoint();
            return;
        }
        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (ev.Detail["reqHeaders"] is JsonObject reqH)
        {
            foreach (var kv in reqH) headers[kv.Key] = kv.Value?.GetValue<string>() ?? "";
        }
        var body = ev.Detail["reqBody"]?.GetValue<string>() ?? "";
        _bpDialogOpen = true;
        var dialog = new BreakpointDialog(ev.Detail["message"]?.GetValue<string>() ?? "Breakpoint",
            ev.Method, ev.Url, headers, body,
            (action, newUrl, newHeaders, newBody) =>
                tab.Browser.GetMainFrame()?.ExecuteJavaScriptAsync(
                    InterceptRuleStore.BuildResolveScript(bpId, action, newUrl, newHeaders, newBody)));
        dialog.Owner = this;
        dialog.Closed += (_, _) => { _bpDialogOpen = false; ShowNextBreakpoint(); };
        dialog.ShowDialog();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        // v0.8.2: pintasan lewat pemetaan bersama (Mjr.Core.KeyboardShortcuts).
        // Berfungsi saat fokus di kontrol WPF (address bar, find bar, dll);
        // saat fokus di halaman, MjrKeyboardHandler (CEF) yang menangkap.
        if (_focusMode && e.Key == Key.Escape)
        { ToggleFocusMode(); e.Handled = true; return; }
        if (Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Shift)
            && e.Key == Key.O)
        { ToggleBookmarksBar(); e.Handled = true; return; }
        if (Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Shift)
            && e.Key == Key.S && _activeTab != null)
        {
            var other = _tabs.FirstOrDefault(t => t != _activeTab);
            if (other != null) ToggleSplit(other);
            e.Handled = true; return;
        }
        var key = NormalizeWpfKey(e.Key);
        if (key != null)
        {
            var mods = Keyboard.Modifiers;
            var match = KeyboardShortcuts.Resolve(
                (mods & ModifierKeys.Control) != 0,
                (mods & ModifierKeys.Shift) != 0,
                (mods & ModifierKeys.Alt) != 0,
                key);
            if (match != null) { e.Handled = HandleShortcut(match.Value); }
        }
        if (!e.Handled) base.OnKeyDown(e);
    }

    /// <summary>WPF Key → nama kunci ternormalisasi (sama seperti KeyboardShortcuts.Resolve).</summary>
    private static string? NormalizeWpfKey(Key key) => key switch
    {
        Key.T => "t", Key.W => "w", Key.R => "r", Key.L => "l", Key.F => "f",
        Key.D => "d", Key.P => "p", Key.N => "n", Key.J => "j", Key.I => "i", Key.C => "c",
        Key.B => "b",
        Key.D0 => "0", Key.D1 => "1", Key.D2 => "2", Key.D3 => "3", Key.D4 => "4", Key.D5 => "5",
        Key.OemOpenBrackets => "[", Key.OemCloseBrackets => "]", Key.OemComma => ",",
        Key.OemMinus => "-", Key.OemPlus => "=",
        Key.Left => "left", Key.Right => "right", Key.F12 => "f12",
        _ => null,
    };

    /// <summary>
    /// Dispatcher pintasan keyboard (v0.8.2): dipakai OnKeyDown WPF +
    /// MjrKeyboardHandler CEF. Dipanggil dari thread CEF — marshal ke UI.
    /// </summary>
    internal bool HandleShortcut(ShortcutMatch match)
    {
        if (!Dispatcher.CheckAccess()) return Dispatcher.Invoke(() => HandleShortcut(match));
        switch (match.Action)
        {
            case ShortcutAction.NewTab: NewTab(); return true;
            case ShortcutAction.CloseTab: if (_activeTab != null) CloseTab(_activeTab); return true;
            case ShortcutAction.ReopenClosedTab: ReopenClosedTab(); return true;
            case ShortcutAction.NewIncognitoTab: NewTab(incognito: true); return true;
            case ShortcutAction.NewDownload: ShowDownloadsWithLinkFocus(); return true;
            case ShortcutAction.Reload: ActiveBrowser.Reload(); return true;
            case ShortcutAction.HardReload: ActiveBrowser.Reload(ignoreCache: true); return true;
            case ShortcutAction.FocusAddress: AddressBox.Focus(); AddressBox.SelectAll(); return true;
            case ShortcutAction.Find: ShowFindBar(); return true;
            case ShortcutAction.Bookmark: Bookmark_Click(this, new RoutedEventArgs()); return true;
            case ShortcutAction.Print: Print_Click(this, new RoutedEventArgs()); return true;
            case ShortcutAction.GoBack: if (ActiveBrowser.CanGoBack) ActiveBrowser.Back(); return true;
            case ShortcutAction.GoForward: if (ActiveBrowser.CanGoForward) ActiveBrowser.Forward(); return true;
            case ShortcutAction.Downloads: ShowPage("Downloads"); return true;
            case ShortcutAction.Settings: Settings_Click(this, new RoutedEventArgs()); return true;
            case ShortcutAction.ZoomIn: AdjustZoom(SiteZoom.Step); return true;
            case ShortcutAction.ZoomOut: AdjustZoom(-SiteZoom.Step); return true;
            case ShortcutAction.ZoomReset: SetZoomScale(1.0); return true;
            case ShortcutAction.ToggleDevTools: ToggleDevTools(); return true;
            case ShortcutAction.ToggleSidebar: SidebarToggle_Click(this, new RoutedEventArgs()); return true;
            case ShortcutAction.PrevTab: SwitchTabRelative(-1); return true;
            case ShortcutAction.NextTab: SwitchTabRelative(1); return true;
            case ShortcutAction.SwitchTab:
                if (match.TabIndex >= 1 && match.TabIndex <= _tabs.Count) ActivateTab(_tabs[match.TabIndex - 1]);
                return true;
            default: return false;
        }
    }

    /// <summary>Zoom per situs untuk tab aktif (v0.8.2; pola sama seperti dialog zoom situs).</summary>
    private void AdjustZoom(double delta)
    {
        if (_activeTab == null) return;
        var host = SiteSettingsStore.HostOf(_activeTab.Browser.Address);
        if (string.IsNullOrWhiteSpace(host)) return;
        SetZoomScale(SiteZoom.Adjust(SiteZoom.ZoomScaleFor(host, MjrSettings.Load().SiteZoom), delta));
    }

    private void SetZoomScale(double scale)
    {
        if (_activeTab == null) return;
        var host = SiteSettingsStore.HostOf(_activeTab.Browser.Address);
        if (string.IsNullOrWhiteSpace(host)) return;
        var s = MjrSettings.Load();
        if (scale == 1.0) s.SiteZoom.Remove(SiteZoom.CleanHost(host));
        else s.SiteZoom[SiteZoom.CleanHost(host)] = scale;
        s.Save();
        ApplyZoom(_activeTab);
    }

    /// <summary>Pindah tab aktif maju/mundur (v0.8.2, parity iOS Cmd+Option+Panah).</summary>
    private void SwitchTabRelative(int delta)
    {
        if (_tabs.Count == 0 || _activeTab == null) return;
        var idx = (_tabs.IndexOf(_activeTab) + delta + _tabs.Count) % _tabs.Count;
        ActivateTab(_tabs[idx]);
    }

    private void Back_Click(object sender, RoutedEventArgs e) { if (ActiveBrowser.CanGoBack) ActiveBrowser.Back(); }
    private void Forward_Click(object sender, RoutedEventArgs e) { if (ActiveBrowser.CanGoForward) ActiveBrowser.Forward(); }
    private void Reload_Click(object sender, RoutedEventArgs e) => ActiveBrowser.Reload();

    private void AddressBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) Navigate();
    }

    private void Navigate()
    {
        var text = AddressBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(text)) return;
        var url = SearchEngine.ResolveAddressInput(text, MjrSettings.Load().SearchEngine);
        if (url == null) return;
        if (_activeTab != null)
        {
            _activeTab.IsStartPage = false;
            StartPagePanel.Visibility = Visibility.Collapsed;
        }
        ActiveBrowser.Load(url);
    }

    // --- Halaman awal / bookmark / daftar bacaan / cetak (v0.7.0) ---
    private void Home_Click(object sender, RoutedEventArgs e)
    {
        if (_activeTab != null) ShowStartPage(_activeTab);
    }

    /// <summary>Ubah tab jadi tab halaman awal (ala iOS): hentikan muatan, tampilkan panel.</summary>
    private void ShowStartPage(BrowserTab tab)
    {
        tab.IsStartPage = true;
        tab.Title = "Tab baru";
        try { tab.Browser.Stop(); } catch { }
        AddressBox.Text = string.Empty;
        StartPagePanel.Visibility = Visibility.Visible;
        BuildStartPage();
        RefreshTabStrip();
        ActivateTab(tab);
    }

    private void Bookmark_Click(object sender, RoutedEventArgs e)
    {
        var url = _activeTab?.Browser.Address;
        if (string.IsNullOrWhiteSpace(url) || _activeTab?.IsStartPage == true)
        {
            StatusText.Text = "Buka dulu halaman web untuk disimpan ke favorit.";
            return;
        }
        var settings = MjrSettings.Load();
        if (settings.Bookmarks.Any(b => b.Url == url))
        {
            StatusText.Text = "Sudah ada di favorit.";
            return;
        }
        settings.Bookmarks.Add(new Bookmark(Guid.NewGuid().ToString(), _activeTab!.Title, url));
        settings.Save();
        BuildBookmarksBar();
        StatusText.Text = "Ditambahkan ke favorit.";
    }

    private void Print_Click(object sender, RoutedEventArgs e)
    {
        if (_activeTab == null || _activeTab.IsStartPage || string.IsNullOrEmpty(_activeTab.Browser.Address))
        {
            StatusText.Text = "Buka dulu halaman web untuk mencetak.";
            return;
        }
        try
        {
            ActiveBrowser.Print();
            StatusText.Text = "Dialog cetak dibuka.";
        }
        catch (Exception ex)
        {
            StatusText.Text = "Cetak gagal: " + ex.Message;
        }
    }

    /// <summary>Terapkan zoom per situs + perbaikan viewport pinch-zoom (v0.7.0, port iOS applyZoom).</summary>
    private void ApplyZoom(BrowserTab tab)
    {
        try
        {
            var host = SiteSettingsStore.HostOf(tab.Browser.Address);
            if (string.IsNullOrWhiteSpace(host)) return;
            var scale = SiteZoom.ZoomScaleFor(host, MjrSettings.Load().SiteZoom);
            // CefSharp 156: ExecuteJavaScriptAsync ada di IFrame, bukan di browser langsung.
            tab.Browser.GetMainFrame()?.ExecuteJavaScriptAsync(SiteZoom.ApplyZoomScript(scale));
            tab.Browser.GetMainFrame()?.ExecuteJavaScriptAsync(SiteZoom.PinchZoomScript);
        }
        catch { }
    }

    /// <summary>Halaman tonton YouTube (watch/shorts/live/youtu.be)
    /// yang harus lewat resolver, bukan detektor media.</summary>
    private static bool IsYouTubeWatchUrl(string? url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)) return false;
        var host = uri.Host.ToLowerInvariant();
        if (host is "youtu.be" or "www.youtu.be") return uri.AbsolutePath.Length > 1;
        if (!host.EndsWith("youtube.com") && !host.EndsWith("youtube-nocookie.com"))
            return false;
        var path = uri.AbsolutePath;
        return path.StartsWith("/watch") || path.StartsWith("/shorts/")
            || path.StartsWith("/live/") || path.StartsWith("/embed/");
    }

    private void DownloadVideo_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrEmpty(_lastMediaJson))
        {
            // v0.8.7 (audit Wine): halaman YouTube memakai MSE
            // (blob:) sehingga detektor media tidak pernah menangkap
            // URL. Jalur benar = resolver link yang sama seperti
            // Tempel Link (InnerTube), bukan detektor.
            if (IsYouTubeWatchUrl(_currentAddress))
            {
                LinkInput.Text = _currentAddress;
                ShowPage("Downloads");
                ResolveLink_Click(this, new RoutedEventArgs());
                return;
            }
            StatusText.Text = "Belum ada media terdeteksi di halaman ini. "
                + "Coba putar videonya dulu, atau tempel link-nya di halaman Unduh.";
            return;
        }
        try
        {
            using var doc = JsonDocument.Parse(_lastMediaJson);
            var root = doc.RootElement;
            var url = root.TryGetProperty("url", out var u) ? u.GetString() ?? "" : "";
            var type = root.TryGetProperty("type", out var t) ? t.GetString() ?? "video" : "video";
            if (url.Length == 0)
            {
                StatusText.Text = "Media terdeteksi tapi tanpa URL.";
                return;
            }
            var title = TitleFromUrl(url);
            var ext = ExtFromUrl(url);
            _downloads.Enqueue(title, url, ext, 0, type == "video" ? "Video" : "Link");
            StatusText.Text = "Ditambahkan ke antrean: " + title;
            // Pindah ke tab Unduh supaya progresnya langsung kelihatan.
            ShowPage("Downloads");
        }
        catch (JsonException)
        {
            StatusText.Text = "Media terakhir tidak bisa dibaca: " + _lastMediaJson;
        }
    }

    private static string TitleFromUrl(string url)
    {
        try
        {
            var uri = new Uri(url);
            var last = Uri.UnescapeDataString(uri.Segments.LastOrDefault() ?? "video");
            var q = last.IndexOf('?');
            if (q >= 0) last = last[..q];
            if (last.Length == 0) last = uri.Host;
            return DownloadPaths.SanitizeName(last);
        }
        catch
        {
            return "video";
        }
    }

    private static string ExtFromUrl(string url)
    {
        try
        {
            var path = new Uri(url).AbsolutePath;
            var dot = path.LastIndexOf('.');
            if (dot < 0) return "";
            var ext = path[(dot + 1)..];
            if (ext.Length is < 1 or > 5 || !ext.All(char.IsLetterOrDigit)) return "";
            return ext.ToLowerInvariant();
        }
        catch
        {
            return "";
        }
    }

    // --- Tab Unduh: tabel + detail (paritas v1.1.20 MacDownloadsView). ---
    // Pekerjaan sedikit (antrean maks puluhan), rebuild penuh tiap 250 ms
    // lebih sederhana dan aman daripada binding INotifyPropertyChanged.
    private DownloadFilter _dlFilter = DownloadFilter.All;
    private DownloadSort _dlSort = DownloadSort.Newest;
    private DownloadCategory? _dlCategory;

    /// <summary>Deteksi link clipboard (v0.6.0, port iOS): tiap link ditawarkan sekali — isi LinkInput + status.</summary>
    private ClipboardLinkWatcher? _clipboardWatcher;

    /// <summary>Penonton folder antrean job ekstensi browser (bagian 3b, aditif).</summary>
    private ExtensionJobWatcher? _extensionJobWatcher;

    /// <summary>
    /// Mulai penonton folder job ekstensi (bagian 3b, aditif): drain file
    /// tertunda + pantau file baru. Kegagalan apa pun ditelan — watcher
    /// tidak pernah menggagalkan startup. TIDAK ada popup penawaran
    /// ekstensi di startup (bagian 3e: penawaran hanya dari Tools /
    /// sekali setelah registrasi di jendela Ekstensi Browser).
    /// </summary>
    private void StartExtensionJobWatcher()
    {
        try
        {
            _extensionJobWatcher = new ExtensionJobWatcher(_downloads,
                msg => Dispatcher.Invoke(() => StatusText.Text = msg));
            _extensionJobWatcher.Start();
        }
        catch
        {
            // Watcher gagal — app tetap jalan.
        }
    }

    private void StartClipboardWatcher(MjrSettings settings)
    {
        _clipboardWatcher = new ClipboardLinkWatcher(
            () =>
            {
                try { return System.Windows.Clipboard.GetText(); }
                catch { return null; }
            },
            settings.ClipboardOfferedLinks);
        _clipboardWatcher.LinkDetected += url => Dispatcher.Invoke(() =>
        {
            var s = MjrSettings.Load();
            s.ClipboardOfferedLinks = _clipboardWatcher!.Offered.ToList();
            s.Save();
            if (string.IsNullOrWhiteSpace(LinkInput.Text))
            {
                LinkInput.Text = url;
                ResolveStatus.Text = "Link terdeteksi dari clipboard — tekan Cari untuk melihat pilihan.";
            }
            StatusText.Text = "Link terdeteksi dari clipboard: " + url;
        });
        var timer = new System.Windows.Threading.DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(2),
        };
        timer.Tick += (_, _) => _clipboardWatcher?.Poll();
        timer.Start();
    }

    private void DlCategory_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded) return;
        _dlCategory = DlCategoryBox.SelectedIndex switch
        {
            1 => DownloadCategory.Video,
            2 => DownloadCategory.Music,
            3 => DownloadCategory.Documents,
            4 => DownloadCategory.Compressed,
            5 => DownloadCategory.Programs,
            6 => DownloadCategory.Images,
            7 => DownloadCategory.Torrents,
            8 => DownloadCategory.Other,
            _ => null,
        };
        RefreshDownloads();
    }
    private string? _selectedJobId;

    private void DlFilter_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded) return;
        _dlFilter = DlFilterBox.SelectedIndex switch
        {
            1 => DownloadFilter.Active,
            2 => DownloadFilter.Queued,
            3 => DownloadFilter.Paused,
            4 => DownloadFilter.Completed,
            5 => DownloadFilter.Failed,
            _ => DownloadFilter.All,
        };
        RefreshDownloads();
    }

    private void DlSort_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded) return;
        _dlSort = DlSortBox.SelectedIndex switch
        {
            1 => DownloadSort.Oldest,
            2 => DownloadSort.Name,
            3 => DownloadSort.Largest,
            _ => DownloadSort.Newest,
        };
        RefreshDownloads();
    }

    private void DlSearch_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (!IsLoaded) return;
        RefreshDownloads();
    }

    private void PauseAll_Click(object sender, RoutedEventArgs e) => _downloads.PauseAll();
    private void ResumeAll_Click(object sender, RoutedEventArgs e) => _downloads.StartAll();

    private void RefreshDownloads()
    {
        var jobs = DownloadTableQuery.Apply(_downloads.Jobs, _dlFilter, DlSearchBox?.Text, _dlSort, _dlCategory);
        var running = _downloads.Jobs.Count(j => j.Status == DownloadStatus.Downloading);
        var queued = _downloads.Jobs.Count(j => j.Status == DownloadStatus.Queued);
        var summary = _downloads.Jobs.Count == 0
            ? "Belum ada unduhan. Buka halaman video, lalu tekan “Unduh video”."
            : $"{running} {I18n.Tr("berjalan")}, {queued} {I18n.Tr("antre")}, {_downloads.Jobs.Count} total";
        if (_downloads.Scheduler.Enabled && !_downloads.Scheduler.IsWithinWindow(DateTime.Now))
            summary += $" • Di luar jadwal unduhan ({_downloads.Scheduler.Start:hh\\:mm}–{_downloads.Scheduler.End:hh\\:mm}) — antrean menunggu";
        DownloadsSummary.Text = summary;
        DownloadsListView.Items.Clear();
        ListViewItem? selected = null;
        foreach (var job in jobs)
        {
            var item = new ListViewItem { Content = BuildDownloadRow(job), Tag = job.Id };
            item.ContextMenu = BuildDownloadMenu(job);
            if (job.Id == _selectedJobId) selected = item;
            DownloadsListView.Items.Add(item);
        }
        if (selected != null) selected.IsSelected = true;
        RefreshDownloadDetail();
    }

    /// <summary>Satu baris tabel (ala MacDownloadsView): ikon status, nama + host•ukuran, % + kecepatan/status, bilah progres tipis.</summary>
    private static UIElement BuildDownloadRow(DownloadJob job)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(28) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(84) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(110) });
        var (glyph, color) = job.Status switch
        {
            // Glyph Segoe Fluent (bukan emoji): shaping emoji di
            // font yang tidak ada bisa FailFast (QA Wine v0.8.9).
            DownloadStatus.Downloading => ("\uE896", System.Windows.Media.Brushes.DodgerBlue),
            DownloadStatus.Queued => ("\uE823", System.Windows.Media.Brushes.Gray),
            DownloadStatus.Paused => ("\uE769", System.Windows.Media.Brushes.Orange),
            DownloadStatus.Completed => ("\uE73E", System.Windows.Media.Brushes.Green),
            DownloadStatus.Failed => ("\uE711", System.Windows.Media.Brushes.Red),
            _ => ("?", System.Windows.Media.Brushes.Gray),
        };
        var icon = new TextBlock
        {
            Text = glyph, Foreground = color, FontSize = 14,
            VerticalAlignment = VerticalAlignment.Center,
            FontFamily = new System.Windows.Media.FontFamily(
                "Segoe Fluent Icons, Segoe MDL2 Assets, Segoe UI Symbol, Segoe UI"),
        };
        Grid.SetColumn(icon, 0);
        grid.Children.Add(icon);
        var nameStack = new StackPanel();
        nameStack.Children.Add(new TextBlock { Text = job.Title, FontWeight = FontWeights.Bold, TextTrimming = TextTrimming.CharacterEllipsis });
        var host = JobHost(job);
        nameStack.Children.Add(new TextBlock
        {
            Text = host + " • " + (job.Size > 0 ? DownloadEngine.FormatBytes(job.Size) : "Ukuran tidak diketahui"),
            Foreground = System.Windows.Media.Brushes.Gray,
            TextTrimming = TextTrimming.CharacterEllipsis,
        });
        Grid.SetColumn(nameStack, 1);
        grid.Children.Add(nameStack);
        var rightStack = new StackPanel { HorizontalAlignment = HorizontalAlignment.Right };
        rightStack.Children.Add(new TextBlock { Text = $"{job.Progress:P0}", HorizontalAlignment = HorizontalAlignment.Right });
        var rightText = job.Status == DownloadStatus.Downloading && job.SpeedBps > 0
            ? DownloadEngine.FormatBytes(job.SpeedBps) + "/s"
            : StatusLabel(job.Status);
        rightStack.Children.Add(new TextBlock { Text = rightText, Foreground = System.Windows.Media.Brushes.Gray, HorizontalAlignment = HorizontalAlignment.Right });
        Grid.SetColumn(rightStack, 2);
        grid.Children.Add(rightStack);
        var bar = new ProgressBar
        {
            Minimum = 0, Maximum = 1, Value = job.Progress, Height = 8,
            VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0),
        };
        if (job.Status == DownloadStatus.Failed) bar.Foreground = System.Windows.Media.Brushes.Red;
        Grid.SetColumn(bar, 3);
        grid.Children.Add(bar);
        return grid;
    }

    private static string JobHost(DownloadJob job)
    {
        try
        {
            var host = new Uri(job.Url).Host;
            if (host.Length > 0) return host;
        }
        catch { }
        return string.IsNullOrEmpty(job.PlatformLabel) ? "—" : job.PlatformLabel;
    }

    private static string StatusLabel(DownloadStatus status) => status switch
    {
        DownloadStatus.Downloading => I18n.Tr("Mengunduh"),
        DownloadStatus.Queued => I18n.Tr("Antre"),
        DownloadStatus.Paused => I18n.Tr("Jeda"),
        DownloadStatus.Completed => I18n.Tr("Selesai"),
        DownloadStatus.Failed => I18n.Tr("Gagal"),
        _ => status.ToString(),
    };

    private ContextMenu BuildDownloadMenu(DownloadJob job)
    {
        var menu = new ContextMenu();
        if (job.Status == DownloadStatus.Downloading)
            menu.Items.Add(MenuItem("Jeda", () => _downloads.Pause(job)));
        if (job.Status != DownloadStatus.Downloading && job.Status != DownloadStatus.Completed)
            menu.Items.Add(MenuItem("Mulai / Lanjutkan", () => _downloads.Resume(job)));
        if (job.Status == DownloadStatus.Failed)
            menu.Items.Add(MenuItem("Coba lagi", () => _downloads.Resume(job)));
        if (menu.Items.Count > 0) menu.Items.Add(new Separator());
        var openItem = MenuItem("Buka File", () => OpenPath(job.FilePath!));
        openItem.IsEnabled = job.FilePath != null && File.Exists(job.FilePath);
        menu.Items.Add(openItem);
        menu.Items.Add(MenuItem("Tampilkan di folder", () => ShowInFolder(job)));
        // v0.6.0: ekstrak arsip hasil unduhan (ZIP/TAR) ke subfolder senama.
        if (job.Status == DownloadStatus.Completed && job.FilePath != null
            && ArchiveExtractor.IsArchive(job.FilePath) && File.Exists(job.FilePath))
        {
            menu.Items.Add(MenuItem("Ekstrak di sini", () => ExtractArchive(job)));
        }
        menu.Items.Add(new Separator());
        menu.Items.Add(MenuItem("Hapus", () => _downloads.Cancel(job)));
        return menu;
    }

    /// <summary>Ekstrak arsip (v0.6.0) ke subfolder senama di folder unduhan.</summary>
    private void ExtractArchive(DownloadJob job)
    {
        if (job.FilePath == null) return;
        try
        {
            var dest = Path.Combine(DownloadPaths.DownloadFolder,
                Path.GetFileNameWithoutExtension(job.FilePath));
            var files = ArchiveExtractor.Extract(job.FilePath, dest);
            StatusText.Text = $"Diekstrak: {files.Count} file ke {dest}";
            RefreshHistory();
        }
        catch (Exception ex)
        {
            StatusText.Text = "Ekstrak gagal: " + ex.Message;
        }
    }

    private static MenuItem MenuItem(string header, Action onClick)
    {
        var item = new MenuItem { Header = header };
        item.Click += (_, _) => onClick();
        return item;
    }

    private static void ShowInFolder(DownloadJob job)
    {
        try
        {
            if (job.FilePath != null && File.Exists(job.FilePath))
            {
                Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{job.FilePath}\"") { UseShellExecute = true });
                return;
            }
            OpenPath(DownloadPaths.DownloadFolder);
        }
        catch { }
    }

    private void DownloadsListView_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (DownloadsListView.SelectedItem is ListViewItem item && item.Tag is string id)
        {
            _selectedJobId = id;
            RefreshDownloadDetail();
        }
    }

    /// <summary>Panel detail (ala MacDownloadsView): info + aksi job yang dipilih, atau empty state.</summary>
    private void RefreshDownloadDetail()
    {
        DownloadDetail.Children.Clear();
        var job = _selectedJobId == null ? null : _downloads.Jobs.FirstOrDefault(j => j.Id == _selectedJobId);
        if (job == null)
        {
            DownloadDetail.Children.Add(new TextBlock
            {
                Text = I18n.Tr("Pilih download"), FontSize = 16, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 8, 0, 4),
            });
            DownloadDetail.Children.Add(new TextBlock
            {
                Text = "Pilih salah satu unduhan di daftar untuk melihat detailnya.",
                Foreground = System.Windows.Media.Brushes.Gray, TextWrapping = TextWrapping.Wrap,
            });
            return;
        }
        DownloadDetail.Children.Add(new TextBlock { Text = job.Title, FontSize = 16, FontWeight = FontWeights.Bold, TextWrapping = TextWrapping.Wrap });
        DownloadDetail.Children.Add(new TextBlock { Text = JobHost(job) + " • " + (job.Size > 0 ? DownloadEngine.FormatBytes(job.Size) : "Ukuran tidak diketahui"), Foreground = System.Windows.Media.Brushes.Gray, Margin = new Thickness(0, 4, 0, 0), TextWrapping = TextWrapping.Wrap });
        DownloadDetail.Children.Add(new TextBlock { Text = job.Url, Foreground = System.Windows.Media.Brushes.Gray, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) });
        DownloadDetail.Children.Add(new TextBlock { Text = $"Status: {StatusLabel(job.Status)} • {job.Progress:P0} • Diterima {DownloadEngine.FormatBytes(job.Received)}" + (job.SpeedBps > 0 ? $" • {DownloadEngine.FormatBytes(job.SpeedBps)}/s" : ""), Margin = new Thickness(0, 8, 0, 0), TextWrapping = TextWrapping.Wrap });
        if (job.Error != null)
            DownloadDetail.Children.Add(new TextBlock { Text = "Gagal: " + job.Error, Foreground = System.Windows.Media.Brushes.Red, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) });
        if (job.FilePath != null)
            DownloadDetail.Children.Add(new TextBlock { Text = job.FilePath, Foreground = System.Windows.Media.Brushes.Gray, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) });
        // v0.6.0: kategori + checksum yang diharapkan.
        DownloadDetail.Children.Add(new TextBlock { Text = "Kategori: " + DownloadCategoryHelper.Label(job.Category), Foreground = System.Windows.Media.Brushes.Gray, Margin = new Thickness(0, 4, 0, 0) });
        if (!string.IsNullOrWhiteSpace(job.ExpectedChecksum))
            DownloadDetail.Children.Add(new TextBlock { Text = $"Checksum {job.ChecksumAlgorithm}: {job.ExpectedChecksum}", Foreground = System.Windows.Media.Brushes.Gray, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) });
        DownloadDetail.Children.Add(new ProgressBar { Minimum = 0, Maximum = 1, Value = job.Progress, Height = 8, Margin = new Thickness(0, 8, 0, 8) });
        if (BuildSegmentBar(job) is { } segmentBar)
            DownloadDetail.Children.Add(segmentBar);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal };
        if (job.Status == DownloadStatus.Downloading)
            buttons.Children.Add(MakeJobButton("Jeda", () => _downloads.Pause(job)));
        if (job.Status != DownloadStatus.Downloading && job.Status != DownloadStatus.Completed)
            buttons.Children.Add(MakeJobButton("Mulai / Lanjutkan", () => _downloads.Resume(job)));
        if (job.Status == DownloadStatus.Failed)
            buttons.Children.Add(MakeJobButton("Coba lagi", () => _downloads.Resume(job)));
        if (job.FilePath != null && File.Exists(job.FilePath))
        {
            var path = job.FilePath;
            buttons.Children.Add(MakeJobButton("Buka file", () => OpenPath(path)));
            buttons.Children.Add(MakeJobButton("Tampilkan di folder", () => ShowInFolder(job)));
            if (job.Status == DownloadStatus.Completed && ArchiveExtractor.IsArchive(path))
                buttons.Children.Add(MakeJobButton("Ekstrak di sini", () => ExtractArchive(job)));
        }
        if (job.Status is DownloadStatus.Paused or DownloadStatus.Failed
            or DownloadStatus.Completed)
            buttons.Children.Add(MakeJobButton("Ulang dari awal",
                () => RetryFromScratch(job)));
        if (job.Status == DownloadStatus.Completed)
            buttons.Children.Add(MakeJobButton("Gabung audio…",
                () => MergeAudioFromDetail(job)));
        if (buttons.Children.Count > 0) DownloadDetail.Children.Add(buttons);
        var delBtn = MakeJobButton("Hapus", () => _downloads.Cancel(job));
        delBtn.Margin = new Thickness(0, 8, 0, 0);
        DownloadDetail.Children.Add(delBtn);
    }

    private static Button MakeJobButton(string label, Action onClick)
    {
        var b = new Button { Content = label, Margin = new Thickness(0, 4, 8, 0), Padding = new Thickness(8, 2, 8, 2) };
        b.Click += (_, _) => onClick();
        return b;
    }

    private void ClearCompleted_Click(object sender, RoutedEventArgs e) => _downloads.ClearCompleted();

    /// <summary>Tempel Link (slice 3): resolve di thread pool → kandidat di panel Unduh.</summary>
    private async void ResolveLink_Click(object sender, RoutedEventArgs e)
    {
        var raw = LinkInput.Text.Trim();
        if (raw.Length == 0)
        {
            ResolveStatus.Text = "Tempel dulu linknya.";
            return;
        }
        ResolveStatus.Text = "Mencari…";
        CandidatesList.Children.Clear();
        var settings = MjrSettings.Load();
        ResolveResult result;
        try
        {
            result = await LinkResolver.ResolveLinkAsync(raw, settings.TeraboxNdus, settings.CobaltInstance);
        }
        catch (Exception ex)
        {
            ResolveStatus.Text = "Gagal: " + ex.Message;
            RefreshDownloads();
            return;
        }
        if (result.NeedsTeraboxLogin)
        {
            ResolveStatus.Text = result.Note ?? "Terabox butuh login.";
            RefreshDownloads();
            return;
        }
        if (result.Candidates.Count == 0)
        {
            ResolveStatus.Text = result.Note ?? "Tidak ada media yang bisa diunduh dari link ini.";
            RefreshDownloads();
            return;
        }
        ResolveStatus.Text = LinkResolver.PlatformLabel(result.Platform) + " — " + result.Candidates.Count + " pilihan:";
        foreach (var c in result.Candidates)
        {
            var panel = new StackPanel { Margin = new Thickness(0, 8, 0, 8) };
            panel.Children.Add(new TextBlock
            {
                Text = c.Title, FontWeight = FontWeights.Bold, TextWrapping = TextWrapping.Wrap
            });
            panel.Children.Add(new TextBlock
            {
                Text = c.Quality + " • " + c.Ext +
                    (c.Size > 0 ? " • " + DownloadEngine.FormatBytes(c.Size) : ""),
                Foreground = System.Windows.Media.Brushes.Gray
            });
            var btn = new Button { Content = c.IsVideoOnly ? "Unduh + Gabung" : "Unduh", Margin = new Thickness(0, 4, 0, 0), Padding = new Thickness(16, 4, 16, 4) };
            btn.Click += (_, _) =>
            {
                DownloadJob job;
                if (c.IsVideoOnly && c.AudioUrl != null)
                {
                    // v0.6.0: video-only + audio digabung jadi satu MP4 (butuh ffmpeg).
                    if (!MediaMerger.IsAvailable())
                    {
                        StatusText.Text = "ffmpeg tidak ditemukan — install ffmpeg dulu untuk gabung video+audio.";
                        return;
                    }
                    var pair = _downloads.EnqueueMergePair(c.Title, c.Url, c.AudioUrl,
                        LinkResolver.PlatformLabel(result.Platform), c.Quality);
                    ApplyChecksum(pair.Video);
                    StatusText.Text = "Ditambahkan ke antrean (video+audio, digabung otomatis): " + pair.Video.Title;
                    LinkInput.Text = "";
                    ChecksumInput.Text = "";
                    CandidatesList.Children.Clear();
                    ResolveStatus.Text = "";
                    RefreshDownloads();
                    return;
                }
                if (c.IsMegaEncrypted && c.MegaLink != null)
                {
                    job = _downloads.Enqueue(c.Title, c.Url, c.Ext, c.Size, "MEGA", c.Quality,
                        isMegaEncrypted: true, megaNodeId: c.MegaLink.NodeId,
                        megaKeyB64: Convert.ToBase64String(c.MegaLink.Key));
                }
                else
                {
                    job = _downloads.Enqueue(c.Title, c.Url, c.Ext, c.Size, LinkResolver.PlatformLabel(result.Platform), c.Quality);
                }
                ApplyChecksum(job);
                StatusText.Text = "Ditambahkan ke antrean: " + job.Title;
                LinkInput.Text = "";
                ChecksumInput.Text = "";
                CandidatesList.Children.Clear();
                ResolveStatus.Text = "";
                RefreshDownloads();
            };
            panel.Children.Add(btn);
            CandidatesList.Children.Add(panel);
        }
        RefreshDownloads();
    }

    /// <summary>Checksum dari kolom Tempel Link (v0.6.0): algoritma ditebak dari panjang hex (32 MD5, 40 SHA-1, 64 SHA-256).</summary>
    private void ApplyChecksum(DownloadJob job)
    {
        var raw = ChecksumInput.Text.Trim().ToLowerInvariant();
        if (raw.Length == 0) return;
        if (!System.Text.RegularExpressions.Regex.IsMatch(raw, "^[0-9a-f]+$")) return;
        job.ChecksumAlgorithm = raw.Length switch
        {
            32 => "MD5",
            40 => "SHA1",
            64 => "SHA256",
            _ => "SHA256",
        };
        job.ExpectedChecksum = raw;
    }

    /// <summary>Pengaturan minimal: cookie ndus Terabox + instance Cobalt.</summary>
    private void Settings_Click(object sender, RoutedEventArgs e)
    {
        var settings = MjrSettings.Load();
        var win = new Window
        {
            Title = "Pengaturan",
            Width = 480,
            Height = 480,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Owner = this,
            Content = new StackPanel { Margin = new Thickness(16) }
        };
        var panel = (StackPanel)win.Content;
        panel.Children.Add(new TextBlock { Text = "Cookie ndus Terabox (login di terabox.com, salin dari DevTools → Cookies):", TextWrapping = TextWrapping.Wrap });
        var ndusBox = new TextBox { Margin = new Thickness(0, 4, 0, 12), Text = settings.TeraboxNdus ?? "" };
        panel.Children.Add(ndusBox);
        panel.Children.Add(new TextBlock { Text = "Instance Cobalt (untuk link sosial):" });
        var cobaltBox = new TextBox { Margin = new Thickness(0, 4, 0, 12), Text = settings.CobaltInstance };
        panel.Children.Add(cobaltBox);
        // v0.6.0: jadwal unduhan (port iOS scheduler window).
        panel.Children.Add(new TextBlock { Text = "Jadwal unduhan (unduhan baru hanya mulai di dalam jendela):", FontWeight = FontWeights.Bold, TextWrapping = TextWrapping.Wrap });
        var schedCheck = new CheckBox { Content = "Aktifkan jadwal", IsChecked = settings.SchedulerEnabled, Margin = new Thickness(0, 4, 0, 4) };
        panel.Children.Add(schedCheck);
        var schedRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 12) };
        schedRow.Children.Add(new TextBlock { Text = "Mulai (HH:mm):", VerticalAlignment = VerticalAlignment.Center });
        var schedStart = new TextBox { Width = 70, Margin = new Thickness(6, 0, 12, 0), Text = settings.SchedulerStart };
        schedRow.Children.Add(schedStart);
        schedRow.Children.Add(new TextBlock { Text = "Selesai (HH:mm):", VerticalAlignment = VerticalAlignment.Center });
        var schedEnd = new TextBox { Width = 70, Margin = new Thickness(6, 0, 0, 0), Text = settings.SchedulerEnd };
        schedRow.Children.Add(schedEnd);
        panel.Children.Add(schedRow);
        // v0.6.0: file sementara (port iOS cache management).
        var tempSize = TempCleaner.TempSize(DownloadPaths.DownloadFolder);
        var tempLabel = new TextBlock { Text = $"File sementara (.part/.enc): {DownloadEngine.FormatBytes(tempSize)}", TextWrapping = TextWrapping.Wrap };
        panel.Children.Add(tempLabel);
        var cleanBtn = new Button { Content = "Bersihkan file sementara", Margin = new Thickness(0, 4, 0, 12), Padding = new Thickness(12, 4, 12, 4), HorizontalAlignment = HorizontalAlignment.Left };
        cleanBtn.Click += (_, _) =>
        {
            var (count, freed) = TempCleaner.CleanOrphans(DownloadPaths.DownloadFolder, _downloads.LiveTempPaths());
            tempLabel.Text = $"File sementara (.part/.enc): {DownloadEngine.FormatBytes(TempCleaner.TempSize(DownloadPaths.DownloadFolder))}";
            StatusText.Text = count == 0 ? "Tidak ada file sementara yatim." : $"Dibersihkan {count} file ({DownloadEngine.FormatBytes(freed)}).";
        };
        panel.Children.Add(cleanBtn);
        var saveBtn = new Button { Content = "Simpan", Padding = new Thickness(16, 4, 16, 4), HorizontalAlignment = HorizontalAlignment.Left };
        saveBtn.Click += (_, _) =>
        {
            settings.TeraboxNdus = string.IsNullOrWhiteSpace(ndusBox.Text) ? null : ndusBox.Text.Trim();
            settings.CobaltInstance = string.IsNullOrWhiteSpace(cobaltBox.Text) ? "api.cobalt.tools" : cobaltBox.Text.Trim();
            settings.SchedulerEnabled = schedCheck.IsChecked == true;
            if (TimeSpan.TryParse(schedStart.Text.Trim(), out var st)) settings.SchedulerStart = st.ToString(@"hh\:mm");
            if (TimeSpan.TryParse(schedEnd.Text.Trim(), out var en)) settings.SchedulerEnd = en.ToString(@"hh\:mm");
            settings.Save();
            _downloads.Scheduler = DownloadScheduler.FromSettings(settings);
            win.Close();
            StatusText.Text = "Pengaturan disimpan.";
            RefreshDownloads();
        };
        panel.Children.Add(saveBtn);
        win.ShowDialog();
    }

    // --- Tab Riwayat + File Saya ---
    private void RefreshHistory()
    {
        HistoryList.Children.Clear();
        var items = HistoryStore.Load();
        if (items.Count == 0)
        {
            HistoryList.Children.Add(new TextBlock
            {
                Text = "Belum ada riwayat unduhan.",
                Foreground = System.Windows.Media.Brushes.Gray,
            });
        }
        foreach (var item in items)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 4) };
            row.Children.Add(new TextBlock
            {
                Text = $"{item.Title} • {DownloadEngine.FormatBytes(item.Size)} • {item.Date:dd MMM yyyy HH:mm} • {item.Platform}",
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
                MaxWidth = 640,
            });
            if (item.Path.Length > 0)
            {
                var path = item.Path;
                row.Children.Add(MakeJobButton("Buka", () => OpenPath(path)));
            }
            HistoryList.Children.Add(row);
        }

        RefreshMyFiles();
    }

    // --- File Saya (slice 5): manajer file folder unduhan — telusuri
    // subfolder, cari, urutkan, buka, salin path, hapus. Putar media
    // menunggu slice 4 (pemutar media ditunda); "Buka" memakai aplikasi
    // sistem untuk file media.
    private string _myFilesDir = DownloadPaths.DownloadFolder;
    private string _myFilesQuery = "";
    private int _myFilesSort; // 0 terbaru, 1 nama, 2 ukuran

    private void RefreshMyFiles()
    {
        MyFilesList.Children.Clear();
        var root = DownloadPaths.DownloadFolder;
        if (!DownloadFileOps.IsInside(root, _myFilesDir, true) || !Directory.Exists(_myFilesDir)) _myFilesDir = root;
        MyFilesPath.Text = _myFilesDir == root ? "Folder unduhan" : _myFilesDir[root.Length..].TrimStart(Path.DirectorySeparatorChar).Replace(Path.DirectorySeparatorChar, '/');
        MyFilesUpBtn.IsEnabled = _myFilesDir != root;
        List<FileSystemInfo> items = new();
        try
        {
            var dir = new DirectoryInfo(_myFilesDir);
            items.AddRange(dir.GetDirectories());
            items.AddRange(dir.GetFiles());
        }
        catch { }
        items = items.Where(i => DownloadFileOps.IsInside(root, i.FullName)).ToList();
        if (_myFilesQuery.Length > 0)
        {
            var q = _myFilesQuery.ToLowerInvariant();
            items = items.Where(i => i.Name.ToLowerInvariant().Contains(q)).ToList();
        }
        items.Sort((a, b) =>
        {
            var aDir = a is DirectoryInfo;
            var bDir = b is DirectoryInfo;
            if (aDir != bDir) return aDir ? -1 : 1;
            return _myFilesSort switch
            {
                1 => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase),
                2 => (b is FileInfo fb ? fb.Length : 0).CompareTo(a is FileInfo fa ? fa.Length : 0),
                _ => b.LastWriteTime.CompareTo(a.LastWriteTime),
            };
        });
        if (items.Count == 0)
        {
            MyFilesList.Children.Add(new TextBlock
            {
                Text = _myFilesQuery.Length > 0 ? "Tidak ada file yang cocok." : "Folder unduhan masih kosong.",
                Foreground = System.Windows.Media.Brushes.Gray,
            });
            return;
        }
        foreach (var item in items)
        {
            var isDir = item is DirectoryInfo;
            var size = item is FileInfo fi ? fi.Length : 0;
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 4) };
            if (!isDir && Mjr.Core.PackageIcon.TryExtractPng(item.FullName) is { } iconBytes)
            {
                try
                {
                    var bmp = new System.Windows.Media.Imaging.BitmapImage();
                    bmp.BeginInit();
                    bmp.StreamSource = new System.IO.MemoryStream(iconBytes);
                    bmp.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
                    bmp.EndInit();
                    row.Children.Add(new System.Windows.Controls.Image { Source = bmp, Width = 28, Height = 28, Margin = new Thickness(0, 0, 8, 0) });
                }
                catch { }
            }
            row.Children.Add(new TextBlock
            {
                Text = (isDir ? "[Folder] " : "") + item.Name +
                    (isDir ? " • Folder" : $" • {DownloadEngine.FormatBytes(size)} • {item.LastWriteTime:dd MMM yyyy HH:mm}"),
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
                MaxWidth = 560,
            });
            if (isDir)
            {
                var dir = (DirectoryInfo)item;
                row.Children.Add(MakeJobButton("Buka", () => { _myFilesDir = dir.FullName; RefreshMyFiles(); }));
                row.Children.Add(MakeJobButton(FileFavorites.Contains(dir.FullName) ? "★ Favorit" : "Favorit", () => ToggleFavorite(dir.FullName)));
            }
            else
            {
                var path = item.FullName;
                row.Children.Add(MakeJobButton("Buka", () => OpenPath(path)));
                row.Children.Add(MakeJobButton("Edit", () => ShowTextEditor(path)));
                row.Children.Add(MakeJobButton("Info", () => ShowFileInfo(path)));
                row.Children.Add(MakeJobButton("ZIP", () => CompressToZip(path)));
                if (MakeViewerButton(path) is { } viewerBtn)
                    row.Children.Add(viewerBtn);
                row.Children.Add(MakeJobButton("Buka sebagai…",
                    () => ShowOpenAsDialog(path)));
                row.Children.Add(MakeJobButton(
                    FileFavorites.Contains(path) ? "★ Favorit" : "Favorit",
                    () => ToggleFavorite(path)));
                row.Children.Add(MakeJobButton("Salin path", () => Clipboard.SetText(path)));
            }
            var target = item;
            row.Children.Add(MakeJobButton("Ubah nama", () => RenameDownloadFile(target.FullName)));
            row.Children.Add(MakeJobButton("Duplikat", () => {
                try { DownloadFileOps.Duplicate(root, target.FullName); RefreshMyFiles(); }
                catch (Exception ex) { StatusText.Text = ex.Message; }
            }));
            if (!isDir && Path.GetExtension(target.FullName).Equals(".zip", StringComparison.OrdinalIgnoreCase))
                row.Children.Add(MakeJobButton("Ekstrak ZIP", () => {
                    try { DownloadFileOps.ExtractZip(root, target.FullName); RefreshMyFiles(); }
                    catch (Exception ex) { StatusText.Text = ex.Message; }
                }));
            row.Children.Add(MakeJobButton("Pindah…", () => MoveMyFile(target)));
            row.Children.Add(MakeJobButton("Hapus", () => DeleteMyFile(target)));
            MyFilesList.Children.Add(row);
        }
    }

    private void DeleteMyFile(FileSystemInfo item)
    {
        var result = MessageBox.Show(
            "Pindah " + item.Name + " ke Baru Dihapus? Bisa dipulihkan dari sana.",
            "Hapus file", MessageBoxButton.YesNo, MessageBoxImage.Warning);
        if (result != MessageBoxResult.Yes) return;
        try { DownloadFileOps.Trash(DownloadPaths.DownloadFolder, item.FullName); StatusText.Text = item.Name + " dipindah ke Baru Dihapus."; }
        catch (Exception ex) { StatusText.Text = ex.Message; }
        RefreshMyFiles();
    }

    private void MyFilesSearch_TextChanged(object sender, TextChangedEventArgs e)
    {
        _myFilesQuery = MyFilesSearch.Text.Trim();
        RefreshMyFiles();
    }

    private void MyFilesSort_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        _myFilesSort = MyFilesSort.SelectedIndex;
        if (MyFilesList != null) RefreshMyFiles();
    }

    private void MyFilesUp_Click(object sender, RoutedEventArgs e)
    {
        var parent = Directory.GetParent(_myFilesDir);
        if (parent == null) return;
        _myFilesDir = parent.FullName;
        RefreshMyFiles();
    }

    private void MyFilesShare_Click(object sender, RoutedEventArgs e)
    {
        var win = new FileSharingWindow();
        win.Owner = this;
        win.ShowDialog();
    }

    private void OpenDownloadFolder_Click(object sender, RoutedEventArgs e) => OpenPath(DownloadPaths.DownloadFolder);

    private void ClearHistory_Click(object sender, RoutedEventArgs e)
    {
        HistoryStore.Clear();
        RefreshHistory();
    }

    private static void OpenPath(string path)
    {
        try
        {
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch
        {
            // File/folder sudah dipindah atau tidak bisa dibuka — abaikan.
        }
    }

    // --- Toolbar browser: isi kata sandi + forensik (slice 5) ---
    private void Autofill_Click(object sender, RoutedEventArgs e)
    {
        var site = ActiveBridge.AutofillForCurrentHost();
        StatusText.Text = site == null
            ? "Tidak ada kata sandi tersimpan untuk situs ini."
            : "Kata sandi diisi untuk " + site + ".";
    }

    private void Forensics_Click(object sender, RoutedEventArgs e)
    {
        var url = AddressBox.Text.Trim();
        if (url.Length == 0) url = "https://www.google.com";
        var win = new ForensicsWindow(url, js => ActiveBridge.EvalAsync(js),
            async u =>
            {
                try
                {
                    var cookies = await Cef.GetGlobalCookieManager().VisitUrlCookiesAsync(u, true);
                    return cookies.Select(c => (c.Name, c.Value)).ToList();
                }
                catch
                {
                    return new List<(string, string)>();
                }
            });
        win.Owner = this;
        win.ShowDialog();
        foreach (var t in _tabs) t.Bridge.RefreshInjectionScript();
    }

    // --- Tab AI (slice 5): chat OpenAI-compatible + sesi tersimpan ---
    private AiSettings _aiSettings = new();
    private List<AiSession> _aiSessions = new();
    private AiSession? _aiCurrent;
    private AiAttachment? _aiAttachment;
    /// <summary>Teks lampiran video/ZIP (v0.6.0): transkrip video / isi teks ZIP, dikirim bersama pesan.</summary>
    private string? _aiAttachmentText;
    private bool _aiBusy;
    private readonly VoiceInput _voiceInput = new();

    private void InitAi()
    {
        _aiSettings = AiSettings.Load();
        _aiSessions = AiSessionStore.Load();
        _aiCurrent = _aiSessions.Count > 0 ? _aiSessions[0] : NewAiSession(add: true);
        AiAgentCheck.IsChecked = MjrSettings.Load().AiAgentEnabled;
        InitAiProjects();
        RefreshAiSessionBox();
        RenderAiMessages();
    }

    private AiSession NewAiSession(bool add)
    {
        var s = new AiSession
        {
            Id = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds().ToString(),
            Title = "Percakapan baru",
            UpdatedAt = DateTime.Now,
        };
        if (add) _aiSessions.Insert(0, s);
        return s;
    }

    // Sadar filter proyek (v0.8.9 Agent D): indeks ComboBox !=
    // indeks _aiSessions saat filter aktif.
    private void RefreshAiSessionBox() => RefreshAiSessionBoxFiltered();

    private void RenderAiMessages()
    {
        AiMessages.Children.Clear();
        var messages = _aiCurrent?.Messages ?? new List<AiMessage>();
        if (messages.Count == 0)
        {
            var welcome = new StackPanel { MaxWidth = 560, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(8, 28, 8, 16) };
            welcome.Children.Add(new TextBlock
            {
                Text = AiWelcome.Greeting, FontSize = 30, FontWeight = FontWeights.Bold,
                TextWrapping = TextWrapping.Wrap,
            });
            welcome.Children.Add(new TextBlock
            {
                Text = _aiSettings.Configured ? "Tanya apa saja, atau mulai dari saran ini." : "Isi kunci API dan pilih model di Pengaturan.",
                Opacity = .75, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 14),
            });
            var model = new Button { Content = AiWelcome.ModelLabel(_aiSettings), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 8) };
            model.Click += AiSettings_Click;
            welcome.Children.Add(model);
            var suggestions = new StackPanel();
            foreach (var prompt in AiWelcome.Suggestions)
            {
                var button = new Button { Content = prompt + "  ›", HorizontalContentAlignment = HorizontalAlignment.Left, Padding = new Thickness(16, 10, 16, 10), Margin = new Thickness(0, 3, 0, 3) };
                button.Click += (_, _) => { AiInput.Text = prompt; AiInput.Focus(); AiInput.CaretIndex = AiInput.Text.Length; };
                suggestions.Children.Add(button);
            }
            welcome.Children.Add(suggestions);
            AiMessages.Children.Add(welcome);
            return;
        }
        foreach (var m in messages)
        {
            var isUser = m.Role == "user";
            var border = new Border
            {
                Background = isUser
                    ? System.Windows.Media.Brushes.LightBlue
                    : System.Windows.Media.Brushes.WhiteSmoke,
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(12),
                Margin = new Thickness(0, 0, 0, 8),
                HorizontalAlignment = isUser ? HorizontalAlignment.Right : HorizontalAlignment.Left,
                MaxWidth = 720,
            };
            var stack = new StackPanel();
            if (m.AttachmentName != null)
            {
                stack.Children.Add(new TextBlock
                {
                    Text = "📎 " + m.AttachmentName,
                    FontStyle = FontStyles.Italic,
                    FontSize = 12,
                    Foreground = System.Windows.Media.Brushes.Gray,
                });
            }
            stack.Children.Add(new TextBlock { Text = m.Content, TextWrapping = TextWrapping.Wrap });
            if (!isUser)
            {
                // v0.6.0: jawaban AI dirender sebagai Markdown.
                stack.Children.Clear();
                if (m.AttachmentName != null)
                {
                    stack.Children.Add(new TextBlock
                    {
                        Text = "📎 " + m.AttachmentName,
                        FontStyle = FontStyles.Italic,
                        FontSize = 12,
                        Foreground = System.Windows.Media.Brushes.Gray,
                    });
                }
                stack.Children.Add(BuildMarkdownPanel(m.Content));
            }
            if (!isUser && (m.PromptTokens != null || m.CompletionTokens != null || m.ThinkingTokens != null))
            {
                stack.Children.Add(new TextBlock
                {
                    Text = $"Token: {m.PromptTokens?.ToString() ?? "?"} in / {m.CompletionTokens?.ToString() ?? "?"} out" +
                        (m.ThinkingTokens != null ? $" + {m.ThinkingTokens} berpikir" : ""),
                    FontSize = 11,
                    Foreground = System.Windows.Media.Brushes.Gray,
                    Margin = new Thickness(0, 6, 0, 0),
                });
            }
            border.Child = stack;
            AiMessages.Children.Add(border);
        }
        if (_aiBusy)
        {
            AiMessages.Children.Add(new TextBlock
            {
                Text = "AI sedang mengetik…",
                Foreground = System.Windows.Media.Brushes.Gray,
                Margin = new Thickness(0, 4, 0, 0),
            });
        }
    }

    /// <summary>Render subset Markdown ke WPF (v0.6.0, port iOS): judul, paragraf
    /// (tebal/miring/kode/link), blok kode, daftar, kutipan, garis.</summary>
    private static StackPanel BuildMarkdownPanel(string markdown)
    {
        var panel = new StackPanel();
        foreach (var block in MarkdownParser.Parse(markdown))
        {
            switch (block)
            {
                case MarkdownParser.HeadingBlock h:
                    var ht = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 4) };
                    AddInlines(ht, h.Inlines);
                    ht.FontWeight = FontWeights.Bold;
                    ht.FontSize = h.Level == 1 ? 18 : h.Level == 2 ? 16 : 14;
                    panel.Children.Add(ht);
                    break;
                case MarkdownParser.ParagraphBlock p:
                    var pt = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 6) };
                    AddInlines(pt, p.Inlines);
                    panel.Children.Add(pt);
                    break;
                case MarkdownParser.CodeBlock c:
                    panel.Children.Add(new TextBlock
                    {
                        Text = c.Code,
                        FontFamily = new System.Windows.Media.FontFamily("Consolas, Cascadia Mono, Courier New, Segoe UI"),
                        Background = System.Windows.Media.Brushes.LightGray,
                        Padding = new Thickness(8),
                        TextWrapping = TextWrapping.Wrap,
                        Margin = new Thickness(0, 0, 0, 6),
                    });
                    break;
                case MarkdownParser.ListBlock l:
                    for (var i = 0; i < l.Items.Count; i++)
                    {
                        var lt = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(16, 0, 0, 2) };
                        lt.Inlines.Add(new Run(l.Ordered ? $"{i + 1}. " : "• "));
                        AddInlines(lt, l.Items[i]);
                        panel.Children.Add(lt);
                    }
                    break;
                case MarkdownParser.QuoteBlock q:
                    var qt = new TextBlock { TextWrapping = TextWrapping.Wrap, FontStyle = FontStyles.Italic, Margin = new Thickness(12, 0, 0, 6) };
                    AddInlines(qt, q.Inlines);
                    panel.Children.Add(qt);
                    break;
                case MarkdownParser.HrBlock:
                    panel.Children.Add(new Separator { Margin = new Thickness(0, 6, 0, 6) });
                    break;
            }
        }
        return panel;
    }

    private static void AddInlines(TextBlock tb, List<MarkdownParser.Inline> inlines)
    {
        foreach (var inline in inlines)
        {
            switch (inline)
            {
                case MarkdownParser.TextRun t:
                    tb.Inlines.Add(new Run(t.Text));
                    break;
                case MarkdownParser.BoldRun b:
                    var br = new Run(MarkdownParser.InlineText(b.Children)) { FontWeight = FontWeights.Bold };
                    tb.Inlines.Add(br);
                    break;
                case MarkdownParser.ItalicRun i:
                    var ir = new Run(MarkdownParser.InlineText(i.Children)) { FontStyle = FontStyles.Italic };
                    tb.Inlines.Add(ir);
                    break;
                case MarkdownParser.CodeRun c:
                    var cr = new Run(c.Code) { FontFamily = new System.Windows.Media.FontFamily("Consolas, Cascadia Mono, Courier New, Segoe UI"), Background = System.Windows.Media.Brushes.LightGray };
                    tb.Inlines.Add(cr);
                    break;
                case MarkdownParser.LinkRun link:
                    // v0.8.7 (audit keamanan): hanya http/https yang jadi
                    // hyperlink yang bisa diklik. Skema lain (file:, ms-*:
                    // dll. dari prompt injection di jawaban AI) tampil
                    // sebagai teks biasa — jangan pernah di-Process.Start
                    // dengan UseShellExecute.
                    if (Uri.TryCreate(link.Url, UriKind.Absolute, out var linkUri)
                        && (linkUri.Scheme == Uri.UriSchemeHttp
                            || linkUri.Scheme == Uri.UriSchemeHttps))
                    {
                        var hl = new Hyperlink(new Run(link.Text)) { NavigateUri = linkUri };
                        hl.RequestNavigate += (_, e) =>
                        {
                            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true }); } catch { }
                        };
                        tb.Inlines.Add(hl);
                    }
                    else
                    {
                        tb.Inlines.Add(new Run(link.Text));
                    }
                    break;
            }
        }
    }

    private async void AiSend_Click(object sender, RoutedEventArgs e) => await SendAiAsync();

    private async void AiInput_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) await SendAiAsync();
    }

    private async Task SendAiAsync()
    {
        var text = AiInput.Text.Trim();
        if ((text.Length == 0 && _aiAttachment == null && _aiAttachmentText == null) || _aiBusy) return;
        if (!new AiClient(_aiSettings).Configured)
        {
            ShowAiSettings();
            StatusText.Text = "Isi base URL + kunci API dulu (tab AI → Pengaturan).";
            return;
        }
        var session = _aiCurrent ?? NewAiSession(add: true);
        _aiCurrent = session;
        var attachment = _aiAttachment;
        var attachmentText = _aiAttachmentText;
        var fullText = attachmentText != null
            ? (text.Length > 0 ? text + "\n\n" + attachmentText : attachmentText)
            : text;
        var userMsg = new AiMessage
        {
            Role = "user",
            Content = fullText.Length > 0 ? fullText : (attachment != null ? "Lampiran: " + attachment.Name : ""),
            AttachmentName = attachment?.Name,
            AttachmentMime = attachment?.Mime,
            AttachmentB64 = attachment?.B64,
        };
        session.Messages.Add(userMsg);
        if (session.Messages.Count == 1 && text.Length > 0)
        {
            session.Title = text.Length > 40 ? text[..40] + "…" : text;
        }
        AiInput.Text = "";
        _aiAttachment = null;
        _aiAttachmentText = null;
        AiAttachmentRow.Visibility = Visibility.Collapsed;
        _aiBusy = true;
        RenderAiMessages();
        RefreshAiSessionBox();
        try
        {
            using var client = new AiClient(_aiSettings);
            string reply;
            int? promptTokens = null, completionTokens = null, thinkingTokens = null;
            if (MjrSettings.Load().AiAgentEnabled)
            {
                // v0.6.0: mode agen — alat dipanggil model, tiap alat minta izin.
                var agent = new AiAgent(client, BuildAiTools(), ConfirmAiToolCallAsync);
                reply = await agent.RunAsync(fullText.Length > 0 ? fullText : "Lampiran: " + (attachment?.Name ?? ""), session.Messages.Take(session.Messages.Count - 1).ToList());
            }
            else
            {
                var result = await client.ChatAsync(session.Messages,
                    attachment: attachment != null && userMsg.AttachmentB64 == null ? attachment : null);
                reply = result.Text;
                promptTokens = result.PromptTokens;
                completionTokens = result.CompletionTokens;
                thinkingTokens = result.ThinkingTokens;
            }
            session.Messages.Add(new AiMessage
            {
                Role = "assistant",
                Content = reply.Length == 0 ? "(AI tidak mengembalikan teks.)" : reply,
                PromptTokens = promptTokens,
                CompletionTokens = completionTokens,
                ThinkingTokens = thinkingTokens,
            });
        }
        catch (Exception ex)
        {
            session.Messages.Add(new AiMessage
            {
                Role = "assistant",
                Content = "Gagal: " + ex.Message,
            });
        }
        _aiBusy = false;
        await PersistAiAsync();
        RenderAiMessages();
    }

    /// <summary>Alat mode agen (v0.6.0): hanya baca + antre/jeda/lanjut unduhan.</summary>
    /// <summary>Alat mode agen (v0.7.0 Batch B): 26 alat, port iOS AgentTool.all.</summary>
    private List<AiTool> BuildAiTools() => AiToolsFactory.Build(new WindowsAiToolContext(this)).ToList();

    /// <summary>Konfirmasi per panggilan alat (v0.6.0): MessageBox Ya/Tidak di UI thread.</summary>
    private Task<bool> ConfirmAiToolCallAsync(AiToolCall call)
    {
        var args = string.Join(", ", call.Args.Select(kv => $"{kv.Key}={kv.Value}"));
        var result = MessageBox.Show(
            $"Alat: {call.Name}\nArgumen: {args}\n\nIzinkan AI memakai alat ini?",
            "AI meminta izin memakai alat",
            MessageBoxButton.YesNo, MessageBoxImage.Question);
        return Task.FromResult(result == MessageBoxResult.Yes);
    }

    private void AiAgentCheck_Changed(object sender, RoutedEventArgs e)
    {
        var settings = MjrSettings.Load();
        settings.AiAgentEnabled = AiAgentCheck.IsChecked == true;
        settings.Save();
        StatusText.Text = settings.AiAgentEnabled
            ? "Mode agen aktif — tiap alat AI minta izin dulu."
            : "Mode agen mati.";
    }

    // --- Input suara (v0.6.0): rekam mic lewat ffmpeg, transkrip via Whisper ---

    private async void AiMic_Click(object sender, RoutedEventArgs e)
    {
        if (_voiceInput.IsRecording)
        {
            AiMicButton.Content = "🎙";
            StatusText.Text = "Mentranskrip rekaman…";
            var whisper = new WhisperClient(_aiSettings);
            var (text, error) = await _voiceInput.StopAndTranscribeAsync(whisper);
            if (error != null)
            {
                StatusText.Text = "Input suara gagal: " + error;
                return;
            }
            if (!string.IsNullOrWhiteSpace(text))
            {
                AiInput.Text = AiInput.Text.Length == 0 ? text : AiInput.Text + " " + text;
                AiInput.CaretIndex = AiInput.Text.Length;
            }
            StatusText.Text = "Transkrip selesai.";
            return;
        }
        if (!new AiClient(_aiSettings).Configured)
        {
            ShowAiSettings();
            StatusText.Text = "Isi base URL + kunci API dulu (tab AI → Pengaturan) — transkrip memakai provider yang sama.";
            return;
        }
        var (ok, startError) = await _voiceInput.StartRecordingAsync();
        if (!ok)
        {
            StatusText.Text = "Input suara gagal: " + startError;
            return;
        }
        AiMicButton.Content = "⏹";
        StatusText.Text = "Merekam… ketuk ⏹ untuk berhenti dan transkrip.";
    }

    private async Task PersistAiAsync()
    {
        if (_aiCurrent == null) return;
        _aiCurrent.UpdatedAt = DateTime.Now;
        if (!_aiSessions.Any(s => s.Id == _aiCurrent.Id)) _aiSessions.Insert(0, _aiCurrent);
        _aiSessions.Sort((a, b) => b.UpdatedAt.CompareTo(a.UpdatedAt));
        await Task.Run(() => AiSessionStore.Save(_aiSessions));
    }

    private async void AiAttach_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Lampirkan foto/file",
            Filter = "Semua file|*.*|Gambar|*.jpg;*.jpeg;*.png;*.webp;*.heic|Video|*.mp4;*.mov;*.webm;*.mkv;*.m4v|ZIP|*.zip|Teks|*.txt;*.md;*.json;*.csv;*.log;*.dart;*.swift;*.py;*.js",
        };
        if (dlg.ShowDialog() != true) return;
        var ext = Path.GetExtension(dlg.FileName).ToLowerInvariant();
        try
        {
            // v0.6.0: lampiran video (frame kunci + transkrip) / ZIP (teks dari entri).
            if (ext is ".mp4" or ".mov" or ".webm" or ".mkv" or ".m4v")
            {
                AiAttachmentName.Text = "📎 " + Path.GetFileName(dlg.FileName) + " — memproses video…";
                AiAttachmentRow.Visibility = Visibility.Visible;
                var whisper = new WhisperClient(_aiSettings);
                var prepared = await AttachmentProcessor.PrepareVideoAsync(dlg.FileName, whisper);
                _aiAttachment = prepared.Images.FirstOrDefault();
                _aiAttachmentText = prepared.TextContent;
                AiAttachmentName.Text = "📎 " + Path.GetFileName(dlg.FileName) + $" ({prepared.Images.Count} frame" +
                    (prepared.TextContent != null ? " + transkrip)" : ")");
                if (_aiAttachment == null && _aiAttachmentText == null)
                    StatusText.Text = "Video tidak bisa diproses (butuh ffmpeg + Whisper).";
            }
            else if (ext == ".zip")
            {
                AiAttachmentName.Text = "📎 " + Path.GetFileName(dlg.FileName) + " — mengekstrak ZIP…";
                AiAttachmentRow.Visibility = Visibility.Visible;
                var prepared = await AttachmentProcessor.PrepareZipAsync(dlg.FileName);
                _aiAttachment = null;
                _aiAttachmentText = prepared.TextContent;
                AiAttachmentName.Text = "📎 " + Path.GetFileName(dlg.FileName) + " (teks ZIP)";
            }
            else
            {
                _aiAttachment = AiAttachment.Prepare(dlg.FileName);
                _aiAttachmentText = null;
                AiAttachmentName.Text = "📎 " + _aiAttachment.Name;
                AiAttachmentRow.Visibility = Visibility.Visible;
            }
        }
        catch (Exception ex)
        {
            StatusText.Text = "Gagal membaca lampiran: " + ex.Message;
        }
    }

    private void AiClearAttachment_Click(object sender, RoutedEventArgs e)
    {
        _aiAttachment = null;
        _aiAttachmentText = null;
        AiAttachmentRow.Visibility = Visibility.Collapsed;
    }

    private void AiSessionBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        => AiSessionBox_SelectionChangedFiltered();

    private async void AiNewSession_Click(object sender, RoutedEventArgs e)
    {
        _aiCurrent = NewAiSession(add: true);
        AssignNewAiSessionToFilter(_aiCurrent);
        RefreshAiProjectBox();
        RefreshAiSessionBox();
        RenderAiMessages();
        await PersistAiAsync();
    }

    private async void AiDeleteSession_Click(object sender, RoutedEventArgs e)
    {
        if (_aiCurrent == null) return;
        _aiSessions.RemoveAll(s => s.Id == _aiCurrent.Id);
        _aiProjectStore.Prune(_aiSessions.Select(s => s.Id));
        RefreshAiProjectBox();
        _aiCurrent = _aiSessions.Count > 0 ? _aiSessions[0] : null;
        RefreshAiSessionBox();
        RenderAiMessages();
        await Task.Run(() => AiSessionStore.Save(_aiSessions));
    }

    private void AiSettings_Click(object sender, RoutedEventArgs e) => ShowAiSettings();

    /// <summary>
    /// Pengaturan AI (port Android AiFragment Batch A): pilih provider
    /// bernama, kunci per provider (SecretStore), model per provider,
    /// katalog dari AiProviders. Custom = perilaku lama (base URL +
    /// model + kunci generik, default). Berpindah provider memuat
    /// draf/kunci/model provider itu; draf yang belum disimpan tidak
    /// hilang saat bolak-balik provider. Base URL hanya bisa diubah
    /// untuk Custom — provider bernama memakai endpoint tetapnya.
    /// </summary>
    private void ShowAiSettings()
    {
        var stored = MjrSettings.Load();
        var drafts = new Dictionary<string, (string Base, string Key, string Model)>();
        (string Base, string Key, string Model) DraftFor(AiProvider p)
        {
            if (drafts.TryGetValue(p.DisplayName, out var d)) return d;
            var baseUrl = p.FixedBaseUrl ?? (string.IsNullOrEmpty(stored.AiBaseUrl) ? AiDefaults.BaseUrl : stored.AiBaseUrl);
            var key = AiSettings.LoadKeyFor(p) ?? "";
            var model = p == AiProviders.Custom
                ? (stored.AiModel ?? "")
                : (stored.AiModelsByProvider.TryGetValue(p.DisplayName, out var m) ? m : p.DefaultModel);
            var draft = (baseUrl, key, model);
            drafts[p.DisplayName] = draft;
            return draft;
        }

        var win = new Window
        {
            Title = "Pengaturan AI",
            Width = 520,
            Height = 480,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Owner = this,
        };
        var panel = new StackPanel { Margin = new Thickness(16) };
        win.Content = new ScrollViewer { Content = panel };

        panel.Children.Add(new TextBlock { Text = "Provider AI:" });
        var providerBox = new ComboBox { Margin = new Thickness(0, 4, 0, 12) };
        foreach (var p in AiProviders.All) providerBox.Items.Add(p.DisplayName);
        panel.Children.Add(providerBox);

        var noteText = new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = System.Windows.Media.Brushes.Gray, Margin = new Thickness(0, 0, 0, 12) };
        panel.Children.Add(noteText);

        panel.Children.Add(new TextBlock { Text = "Base URL:" });
        var baseBox = new TextBox { Margin = new Thickness(0, 4, 0, 12) };
        panel.Children.Add(baseBox);
        panel.Children.Add(new TextBlock { Text = "Kunci API:" });
        var keyBox = new PasswordBox { Margin = new Thickness(0, 4, 0, 12) }; // v0.8.7: kunci API tersembunyi
        panel.Children.Add(keyBox);
        panel.Children.Add(new TextBlock { Text = "Model:" });
        var modelBox = new TextBox { Margin = new Thickness(0, 4, 0, 12) };
        panel.Children.Add(modelBox);
        panel.Children.Add(new TextBlock
        {
            Text = "Model apa pun bisa diketik manual. \"Muat daftar model\" membaca daftar live dari provider bila tersedia; bila gagal, isi manual / pilih dari katalog provider di bawah.",
            TextWrapping = TextWrapping.Wrap,
            Foreground = System.Windows.Media.Brushes.Gray,
            Margin = new Thickness(0, 0, 0, 8),
        });
        var catalogBox = new ComboBox { Margin = new Thickness(0, 0, 0, 12) };
        panel.Children.Add(catalogBox);

        AiProvider SelectedProvider() => AiProviders.All[providerBox.SelectedIndex < 0 ? 0 : providerBox.SelectedIndex];
        void LoadDraftIntoBoxes(AiProvider p)
        {
            var d = DraftFor(p);
            baseBox.Text = d.Base;
            keyBox.Password = d.Key;
            modelBox.Text = d.Model;
            baseBox.IsEnabled = p == AiProviders.Custom;
            noteText.Text = p.Note + (p.FixedBaseUrl == null && p != AiProviders.Custom
                ? " Endpoint: https://api.anthropic.com/v1 (Messages API)."
                : p.FixedBaseUrl == null ? "" : " Endpoint tetap: " + p.FixedBaseUrl);
            catalogBox.Items.Clear();
            foreach (var m in p.Catalog) catalogBox.Items.Add(m.Id + " — " + m.Name);
            catalogBox.IsEnabled = p.Catalog.Count > 0;
        }
        void StashCurrent()
        {
            var p = SelectedProvider();
            drafts[p.DisplayName] = (baseBox.Text.Trim(), keyBox.Password.Trim(), modelBox.Text.Trim());
        }
        // Bolak-balik provider: stash edit provider lama dulu (dari
        // kotak yang sedang tampil), baru muat draf provider baru.
        var lastProviderName = "";
        providerBox.SelectionChanged += (_, _) =>
        {
            if (lastProviderName.Length > 0 && AiProviders.FromDisplayName(lastProviderName) is var prev)
            {
                drafts[prev.DisplayName] = (baseBox.Text.Trim(), keyBox.Password.Trim(), modelBox.Text.Trim());
            }
            lastProviderName = SelectedProvider().DisplayName;
            LoadDraftIntoBoxes(SelectedProvider());
        };
        // Stash draf saat fokus meninggalkan kotak (supaya bolak-balik
        // provider tidak menghilangkan edit yang belum disimpan).
        baseBox.LostFocus += (_, _) => StashCurrent();
        keyBox.LostFocus += (_, _) => StashCurrent();
        modelBox.LostFocus += (_, _) => StashCurrent();
        catalogBox.SelectionChanged += (_, _) =>
        {
            if (catalogBox.SelectedItem is string item)
            {
                var id = item.Split(" — ")[0];
                modelBox.Text = id;
            }
        };

        providerBox.SelectedIndex = Math.Max(0, AiProviders.All.ToList().FindIndex(p => p.DisplayName == (stored.AiProvider ?? "Custom")));
        LoadDraftIntoBoxes(SelectedProvider());

        var row = new StackPanel { Orientation = Orientation.Horizontal };
        var loadBtn = new Button { Content = "Muat daftar model", Padding = new Thickness(12, 4, 12, 4) };
        var saveBtn = new Button { Content = "Simpan", Padding = new Thickness(16, 4, 16, 4), Margin = new Thickness(8, 0, 0, 0) };
        row.Children.Add(loadBtn);
        row.Children.Add(saveBtn);
        panel.Children.Add(row);
        var msg = new TextBlock { Margin = new Thickness(0, 12, 0, 0), Foreground = System.Windows.Media.Brushes.Gray, TextWrapping = TextWrapping.Wrap };
        panel.Children.Add(msg);
        loadBtn.Click += async (_, _) =>
        {
            StashCurrent();
            var p = SelectedProvider();
            var tmp = AiSettings.Load();
            tmp.ProviderName = p.DisplayName;
            tmp.BaseUrl = baseBox.Text.Trim();
            tmp.ApiKey = keyBox.Password.Trim();
            tmp.Model = modelBox.Text.Trim();
            using var client = new AiClient(tmp);
            var models = await client.ListModelsAsync();
            if (models.Count == 0)
            {
                msg.Text = "Tidak bisa memuat daftar model — isi model manual.";
                return;
            }
            var pick = new Window
            {
                Title = "Pilih model",
                Width = 420,
                Height = 400,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Owner = win,
            };
            var list = new ListBox { Margin = new Thickness(8) };
            foreach (var m in models) list.Items.Add(m);
            list.MouseDoubleClick += (_, _) =>
            {
                if (list.SelectedItem is string s) modelBox.Text = s;
                pick.Close();
            };
            pick.Content = list;
            pick.ShowDialog();
        };
        saveBtn.Click += (_, _) =>
        {
            StashCurrent();
            var selected = SelectedProvider();
            var s = MjrSettings.Load();
            foreach (var (name, draft) in drafts)
            {
                var p = AiProviders.FromDisplayName(name);
                if (p == AiProviders.Custom)
                {
                    s.AiBaseUrl = draft.Base;
                    s.AiModel = draft.Model;
                }
                else
                {
                    s.AiModelsByProvider[p.DisplayName] = draft.Model;
                }
                AiSettings.SaveKeyFor(p, draft.Key);
            }
            s.AiProvider = selected.DisplayName;
            s.Save();
            _aiSettings = AiSettings.Load();
            RenderAiMessages();
            win.Close();
            StatusText.Text = "Pengaturan AI disimpan.";
        };
        panel.Children.Add(new TextBlock
        {
            Text = "Kunci disimpan aman di perangkat (satu kunci per provider). Provider tidak dibundel — pakai kunci API sendiri.",
            FontSize = 12,
            Foreground = System.Windows.Media.Brushes.Gray,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 12, 0, 0),
        });
        win.ShowDialog();
    }

    // --- Tab Tools: workspace kategori + kartu (paritas v1.1.20 MacToolsView) ---
    private static readonly (string Name, string Note)[] PlatformNotesData =
    {
        ("Terabox", "Daftar file butuh login. Isi cookie ndus sekali di bawah ini; tanpa login, unduhan video masih bisa lewat segmen HLS."),
        ("MEGA", "Link publik saja (tanpa akun). File dan folder di-resolve lalu diunduh dengan dekripsi AES-128-CTR; kuota gratis 509 menghentikan unduhan dengan pesan jelas."),
        ("YouTube", "Video + audio diunduh lalu digabung jadi satu .mp4 (H.264). Baris made-for-kids tidak bisa diambil tanpa login."),
        ("Facebook / Instagram / Threads / X / TikTok", "Diambil lewat server Cobalt. Kalau server bawaan mati, ganti instansinya di bawah ini."),
        ("Dropbox / Google Drive / MediaFire / PixelDrain / GoFile", "Link file langsung di-resolve ke URL unduhan final, termasuk token konfirmasi Google Drive."),
        ("Short link", "bit.ly, ouo.io, linkvertise, dan pemendek lain di-follow sampai ke link final sebelum diunduh."),
    };

    /// <summary>Satu kartu workspace. Hanya tujuan yang BENAR-BENAR ada yang ditampilkan (aturan iOS: tanpa placeholder) — Musik (slice 4 parkir) dan Tambah Torrent (tidak ada UI tambah torrent) tidak ada di sini.</summary>
    private sealed record ToolCard(string Icon, string Title, string Subtitle, string Category, string? Pill, Action OnClick);

    private readonly Dictionary<DebridService, PasswordBox> _debridKeyBoxes = new();

    private List<ToolCard> BuildToolCards()
    {
        var s = MjrSettings.Load();
        var debridCount = Enum.GetValues<DebridService>().Count(svc => s.GetDebridKey(svc) != null);
        return new()
        {
            new("\uE714", "Video Grabber", "Deteksi media di halaman → unduh.", "Unduhan", null, () => ShowPage("Browser")),
            new("\uE753", "Terabox", "Tempel link → resolve → unduh.", "Unduhan", null, ShowDownloadsWithLinkFocus),
            new("\uE768", "YouTube", "Tempel link video → unduh .mp4.", "Unduhan", null, ShowDownloadsWithLinkFocus),
            new("\uE753", "MEGA", "Tempel link publik → dekripsi + unduh.", "Unduhan", null, ShowDownloadsWithLinkFocus),
            new("\uE71B", "Debrid", "Kunci API layanan debrid.", "Unduhan", $"{debridCount}/5 Key", () => _debridKeyBoxes[DebridService.RealDebrid].Focus()),
            new("\uE7C3", "Log Diagnostik", "Rekaman jaringan + ekspor HAR / JSON / HTML.", "Developer", null, () => Forensics_Click(this, new RoutedEventArgs())),
            new("\uED14", "Pindai QR", "Ketik teks jadi QR, atau pindai dari gambar PNG.", "Developer", null, () =>
            {
                var win = new QrWindow(url => ActiveBrowser.Load(url));
                win.Owner = this;
                win.ShowDialog();
            }),
            new("\uE9F5", "API Tester", "Kirim request HTTP, simpan + lihat respons.", "Developer", null, () =>
            {
                var win = new ApiTesterWindow();
                win.Owner = this;
                win.ShowDialog();
            }),
            new("\uE90F", "DevTools", "Console + REPL, inspect elemen, network, storage.", "Developer", null, () =>
            {
                var win = new DevToolsWindow(() => _activeTab);
                win.Owner = this;
                win.Show();
            }),
            new("\uE74E", "Backup & Restore", "Satu file .tgz terenkripsi passphrase berisi semua data app.", "Data", null, () =>
            {
                var tabs = _tabs
                    .Where(t => !t.IsStartPage && !t.IsIncognito && !string.IsNullOrEmpty(t.Browser.Address) && t.Browser.Address != "about:blank")
                    .Select(t => new BackupTab(t.Id.ToString(), t.Title, t.Browser.Address, t.GroupId))
                    .ToList();
                var win = new BackupRestoreWindow(tabs, restoredTabs =>
                {
                    foreach (var t in restoredTabs) NewTab(t.Url, groupId: t.GroupId);
                });
                win.Owner = this;
                win.ShowDialog();
            }),
            new("\uE7BA", "Intercept", "Aturan intercept + breakpoint request fetch/XHR.", "Developer", null, () =>
            {
                var win = new InterceptRulesWindow(_interceptRules, () =>
                {
                    var tab = _activeTab;
                    if (tab != null) tab.Browser.GetMainFrame()?.ExecuteJavaScriptAsync(_interceptRules.BuildPushScript());
                });
                win.Owner = this;
                win.ShowDialog();
            }),
            new("\uEA18", "AdBlock & Ekstensi", "Saklar script + impor .js.", "Privasi", null, () =>
            {
                var win = new UserscriptsWindow();
                win.Owner = this;
                win.ShowDialog();
                foreach (var t in _tabs) t.Bridge.RefreshInjectionScript();
            }),
            new("\uE72E", "Kata Sandi", "Simpan + isi otomatis di browser.", "Privasi", null, async () =>
            {
                if (!await HelloGate.RequestUnlockAsync(this)) return;
                var win = new PasswordsWindow();
                win.Owner = this;
                win.ShowDialog();
            }),
            new("\uE701", "Berbagi Berkas", "Server file LAN + kode QR untuk perangkat lain.", "Jaringan", null, () =>
            {
                var win = new FileSharingWindow(new DownloadManagerRemoteControl(_downloads));
                win.Owner = this;
                win.ShowDialog();
            }),
            new("\uE713", "Remote Control", "Tambah / jeda / lanjut unduhan dari perangkat lain di WiFi yang sama.", "Jaringan", null, () =>
            {
                var win = new FileSharingWindow(new DownloadManagerRemoteControl(_downloads));
                win.Owner = this;
                win.ShowDialog();
            }),
            new("\uEA86", "Ekstensi Chrome", "Pasang ekstensi dari Chrome Web Store + Load Unpacked.", "Browser", null, () =>
            {
                var win = new ExtensionsWindow(CefProfileDir, () =>
                    _activeTab?.Browser.GetBrowser().GetHost().RequestContext);
                win.Owner = this;
                win.ShowDialog();
            }),
            new("\uE8B7", "Impor Ekstensi", "Pasang ekstensi dari berkas .zip, .crx, atau folder.", "Browser", null, () =>
            {
                var win = new ExtensionImportWindow();
                win.Owner = this;
                win.ShowDialog();
            }),
            // Kartu BARU bagian 3g (aditif — kartu yang ada tidak diubah):
            // Ekstensi Browser (host native messaging + capture dari Chrome/Firefox).
            new("\uE703", "Ekstensi Browser", "Tangkap unduhan dari Chrome & Firefox + status host.", "Browser", null, () =>
            {
                var win = new BrowserExtensionWindow();
                win.Owner = this;
                win.ShowDialog();
            }),
            new("\uE72E", "Widevine (DRM)", "Status CDM + pasang untuk video ber-DRM (Spotify, dll.).", "Browser", null, () =>
            {
                var win = new WidevineWindow(CefProfileDir, url => NewTab(url));
                win.Owner = this;
                win.ShowDialog();
            }),
            new("\uE774", "Proxy & DNS", "Proxy HTTP/SOCKS5 + DNS kustom (tersimpan).", "Jaringan", null, () =>
            {
                var win = new ProxyWindow();
                win.Owner = this;
                win.ShowDialog();
            }),
            new("\uE896", "Add Torrent", "Tambah magnet link atau file .torrent ke antrean unduhan.", "Unduhan", null,
                ShowAddTorrentDialog),
        };
    }

    private void BuildToolsPage()
    {
        foreach (var n in new[] { 8, 16, 32, 48, 60 })
        {
            var b = new Button
            {
                Content = n.ToString(),
                Padding = new Thickness(16, 4, 16, 4),
                Margin = new Thickness(0, 0, 8, 0),
            };
            var value = n;
            b.Click += (_, _) =>
            {
                var s = MjrSettings.Load();
                s.Connections = value;
                s.Save();
                _downloads.Connections = value;
                RefreshToolsPage();
                StatusText.Text = "Koneksi paralel: " + value;
            };
            ConnectionsRow.Children.Add(b);
        }
        foreach (var (name, note) in PlatformNotesData)
        {
            PlatformNotes.Children.Add(new TextBlock
            {
                Text = name,
                FontWeight = FontWeights.Bold,
                Margin = new Thickness(0, 8, 0, 0),
            });
            PlatformNotes.Children.Add(new TextBlock
            {
                Text = note,
                TextWrapping = TextWrapping.Wrap,
                Foreground = System.Windows.Media.Brushes.Gray,
            });
        }
        foreach (var svc in Enum.GetValues<DebridService>())
        {
            DebridKeysBox.Children.Add(new TextBlock { Text = svc.Label(), Margin = new Thickness(0, 8, 0, 0) });
            var box = new PasswordBox { Margin = new Thickness(0, 4, 0, 0) }; // v0.8.7: kunci debrid tersembunyi
            _debridKeyBoxes[svc] = box;
            DebridKeysBox.Children.Add(box);
        }
        ToolsAbout.Text = "MJR Browser v" + MjrVersion.Current + " — port native (Windows WPF, Linux GTK, Android Kotlin) dari MJR Browser iOS (Swift/SwiftUI).\n\nYang sudah ada: browser + downloader (YouTube, MEGA, Terabox, sosial via Cobalt, cloud, short-link resolver) + riwayat unduhan + AI + kata sandi + QR + forensik + berbagi file WiFi.\n\nYang belum di-port: pemutar media / musik (slice 4, ditunda atas arahan Ruslim).";
        RefreshToolsCards();
        RefreshToolsPage();
    }

    private void ToolsCategory_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded) return;
        RefreshToolsCards();
    }

    private void ToolsSearch_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (!IsLoaded) return;
        RefreshToolsCards();
    }

    private void RefreshToolsCards()
    {
        var category = ToolsCategoryList.SelectedIndex switch
        {
            1 => "Unduhan",
            2 => "Developer",
            3 => "Privasi",
            4 => "Jaringan",
            _ => null,
        };
        var q = ToolsSearchBox.Text.Trim();
        ToolsCardGrid.Children.Clear();
        foreach (var card in BuildToolCards())
        {
            if (category != null && card.Category != category) continue;
            if (q.Length > 0
                && !card.Title.Contains(q, StringComparison.OrdinalIgnoreCase)
                && !card.Subtitle.Contains(q, StringComparison.OrdinalIgnoreCase)) continue;
            var b = new Button
            {
                Width = 220,
                Margin = new Thickness(0, 0, 12, 12),
                Padding = new Thickness(12, 10, 12, 10),
                HorizontalContentAlignment = HorizontalAlignment.Left,
            };
            // Redesain profesional: ikon vektor lingkaran pastel
            // gaya Perkakas iOS di kiri, judul + subjudul di kanan.
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            var icon = MjrDesign.PastelIcon(MjrDesign.IconForTitle(card.Title));
            icon.Margin = new Thickness(0, 0, 12, 0);
            row.Children.Add(icon);
            var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Width = 140 };
            stack.Children.Add(new TextBlock { Text = card.Title, FontWeight = FontWeights.Bold, FontSize = 14 });
            stack.Children.Add(new TextBlock { Text = card.Subtitle, Foreground = System.Windows.Media.Brushes.Gray, TextWrapping = TextWrapping.Wrap, FontSize = 12, Margin = new Thickness(0, 2, 0, 0) });
            row.Children.Add(stack);
            if (card.Pill != null)
                stack.Children.Add(new TextBlock { Text = card.Pill, Foreground = System.Windows.Media.Brushes.DodgerBlue, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 6, 0, 0) });
            b.Content = row;
            b.Click += (_, _) => card.OnClick();
            ToolsCardGrid.Children.Add(b);
        }
    }

    private void ShowPage(string tag)
    {
        foreach (var item in NavList.Items)
        {
            if (item is ListBoxItem lbi && lbi.Tag?.ToString() == tag)
            {
                NavList.SelectedItem = lbi;
                break;
            }
        }
    }

    private void ShowDownloadsWithLinkFocus()
    {
        ShowPage("Downloads");
        LinkInput.Focus();
    }

    private static void SelectComboTag(ComboBox box, string tag)
    {
        foreach (var item in box.Items)
            if (item is ComboBoxItem { Tag: string t } && t == tag)
            {
                box.SelectedItem = item;
                return;
            }
    }

    private void ToolsScaleSlider_Changed(object sender,
        RoutedPropertyChangedEventArgs<double> e)
    {
        if (!IsLoaded) return;
        var scale = InterfaceScale.Clamp(e.NewValue / 100.0);
        ToolsScaleLabel.Text = $"{scale * 100:0}%";
        InterfaceScale.Apply(RootGrid, scale);
        InterfaceScale.Save(scale);
    }

    private void ToolsThemeBox_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded) return;
        if (ToolsThemeBox.SelectedItem is ComboBoxItem { Tag: string tag })
        {
            if (tag == "system") ThemeManager.Apply(ThemeManager.IsDark);
            PremiumTheme.SetVariant(tag);
        }
    }

    private void ToolsLangBox_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded) return;
        if (ToolsLangBox.SelectedItem is ComboBoxItem { Tag: string tag })
        {
            I18n.SetLanguage(tag);
            RootGrid.FlowDirection = I18n.IsRtl
                ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
            I18n.ApplyTo(RootGrid);
            StatusText.Text = I18n.Tr("Bahasa diubah.");
        }
    }

    private void RefreshToolsPage()
    {
        var s = MjrSettings.Load();
        ToolsNdusBox.Password = s.TeraboxNdus ?? "";
        ToolsCobaltBox.Text = s.CobaltInstance;
        foreach (var (svc, box) in _debridKeyBoxes) box.Password = s.GetDebridKey(svc) ?? "";
        var count = HistoryStore.Load().Count;
        ToolsClearHistoryBtn.Content = I18n.Tr("Hapus semua riwayat") + " (" + count + ")";
        ToolsClearHistoryBtn.IsEnabled = count > 0;
        RefreshStorageInfo();
        // v0.8.9 Agent E: tampilan.
        ToolsScaleSlider.Value = InterfaceScale.Load() * 100;
        ToolsScaleLabel.Text = $"{InterfaceScale.Load() * 100:0}%";
        SelectComboTag(ToolsThemeBox, PremiumTheme.Current);
        SelectComboTag(ToolsLangBox, I18n.Current);
        ToolsDlAutoResume.IsChecked = s.DownloadAutoResume;
        ToolsDlStartPaused.IsChecked = s.DownloadStartPaused;
        ToolsDlFastMode.IsChecked = s.DownloadFastMode;
        ToolsDlShutdown.IsChecked = s.DownloadShutdownAfter;
        ToolsDlMaxBox.Text = s.DownloadMaxConcurrent.ToString();
        ToolsDlSpeedBox.Text = s.DownloadSpeedLimitKbps.ToString();
        // v0.7.0: mesin pencari + seksi halaman awal.
        ToolsSearchEngineBox.SelectedIndex = Math.Max(0, Array.IndexOf(SearchEngine.All, s.SearchEngine));
        StartPageSectionsBox.Children.Clear();
        foreach (var section in s.StartPageSections)
        {
            var title = StartPageSections.Titles.TryGetValue(section.Id, out var t) ? t : section.Id;
            var check = new CheckBox { Content = title, IsChecked = section.Visible, Margin = new Thickness(0, 0, 0, 4) };
            var id = section.Id;
            check.Checked += (_, _) => SetStartPageSectionVisible(id, true);
            check.Unchecked += (_, _) => SetStartPageSectionVisible(id, false);
            StartPageSectionsBox.Children.Add(check);
        }
        var bhCount = BrowserHistoryStore.Load().Count;
        ToolsClearBrowserHistoryBtn.Content = "Hapus riwayat browser (" + bhCount + ")";
        ToolsClearBrowserHistoryBtn.IsEnabled = bhCount > 0;
        foreach (var child in ConnectionsRow.Children)
        {
            if (child is Button b && int.TryParse(b.Content.ToString(), out var n))
            {
                b.FontWeight = n == s.Connections ? FontWeights.Bold : FontWeights.Normal;
            }
        }
    }

    private void SetStartPageSectionVisible(string id, bool visible)
    {
        var s = MjrSettings.Load();
        var idx = s.StartPageSections.FindIndex(x => x.Id == id);
        if (idx < 0) return;
        s.StartPageSections[idx] = s.StartPageSections[idx] with { Visible = visible };
        s.Save();
        if (_activeTab?.IsStartPage == true) BuildStartPage();
    }

    private void ToolsSave_Click(object sender, RoutedEventArgs e)
    {
        var s = MjrSettings.Load();
        s.TeraboxNdus = string.IsNullOrWhiteSpace(ToolsNdusBox.Password) ? null : ToolsNdusBox.Password.Trim();
        s.CobaltInstance = string.IsNullOrWhiteSpace(ToolsCobaltBox.Text) ? "api.cobalt.tools" : ToolsCobaltBox.Text.Trim();
        foreach (var (svc, box) in _debridKeyBoxes) s.SetDebridKey(svc, box.Password);
        if (ToolsSearchEngineBox.SelectedItem is ComboBoxItem engineItem)
            s.SearchEngine = engineItem.Content?.ToString() ?? "Google";
        s.Save();
        RefreshToolsCards();
        StatusText.Text = "Pengaturan disimpan.";
    }

    private void ToolsClearBrowserHistory_Click(object sender, RoutedEventArgs e)
    {
        BrowserHistoryStore.Clear();
        RefreshToolsPage();
        if (_activeTab?.IsStartPage == true) BuildStartPage();
        StatusText.Text = "Riwayat browser dihapus.";
    }

    private void ToolsClearHistory_Click(object sender, RoutedEventArgs e)
    {
        HistoryStore.Clear();
        RefreshHistory();
        RefreshToolsPage();
    }

    // --- Gap batch 4a (v0.8.8): pemutar musik & video ---
    private readonly List<string> _musicFiles = new();
    private int _musicIndex = -1;
    private bool _musicPlaying;
    private bool _musicSeeking;
    private System.Windows.Threading.DispatcherTimer? _musicTimer;

    private static readonly string[] MusicExtensions =
        [".mp3", ".m4a", ".aac", ".wav", ".flac", ".ogg", ".wma",
         ".mp4", ".m4v", ".mov", ".mkv", ".webm", ".avi"];

    private void RefreshMusicLibrary()
    {
        _musicFiles.Clear();
        try
        {
            var dir = DownloadPaths.DownloadFolder;
            if (Directory.Exists(dir))
            {
                _musicFiles.AddRange(Directory
                    .EnumerateFiles(dir, "*", SearchOption.AllDirectories)
                    .Where(f => MusicExtensions.Contains(
                        Path.GetExtension(f).ToLowerInvariant()))
                    .OrderByDescending(f => File.GetLastWriteTime(f))
                    .Take(500));
            }
        }
        catch { }
        MusicList.Items.Clear();
        foreach (var f in _musicFiles)
        {
            var stack = new StackPanel();
            stack.Children.Add(new TextBlock
            {
                Text = Path.GetFileName(f),
                TextTrimming = TextTrimming.CharacterEllipsis,
            });
            stack.Children.Add(new TextBlock
            {
                Text = DownloadEngine.FormatBytes(new FileInfo(f).Length)
                    + " • " + Path.GetExtension(f).TrimStart('.').ToUpperInvariant(),
                Foreground = (System.Windows.Media.Brush)FindResource("MjrMuted"),
                FontSize = 11,
            });
            MusicList.Items.Add(new ListBoxItem
            {
                Content = stack, Tag = f,
                ContextMenu = BuildMusicItemMenu(f),
            });
        }
        if (_musicFiles.Count == 0)
            MusicNowPlaying.Text =
                "Pustaka kosong — unduh audio/video dulu, atau Buka berkas.";
    }

    private void MusicRefresh_Click(object sender, RoutedEventArgs e)
        => RefreshMusicLibrary();

    private void MusicOpenFile_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Filter = "Audio/Video|*.mp3;*.m4a;*.aac;*.wav;*.flac;*.ogg;*.wma;*.mp4;*.m4v;*.mov;*.mkv;*.webm;*.avi|Semua file (*.*)|*.*",
        };
        if (dlg.ShowDialog() != true) return;
        if (!_musicFiles.Contains(dlg.FileName))
        {
            _musicFiles.Insert(0, dlg.FileName);
            RefreshMusicLibraryKeepSelection(dlg.FileName);
        }
        PlayMusicFile(dlg.FileName);
    }

    private void RefreshMusicLibraryKeepSelection(string keep)
    {
        var files = _musicFiles.ToList();
        RefreshMusicLibrary();
        foreach (var f in files)
            if (!_musicFiles.Contains(f)) _musicFiles.Insert(0, f);
        MusicList.Items.Clear();
        foreach (var f in _musicFiles)
            MusicList.Items.Add(new ListBoxItem
            {
                Content = Path.GetFileName(f),
                Tag = f,
            });
    }

    private void MusicList_DoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (MusicList.SelectedItem is ListBoxItem { Tag: string f })
            PlayMusicFile(f);
    }

    private void PlayMusicFile(string path)
    {
        _musicIndex = _musicFiles.IndexOf(path);
        MusicPlayer.Source = new Uri(path);
        MusicPlayer.Volume = MusicVolume.Value;
        MusicPlayer.Play();
        _musicPlaying = true;
        MusicPlayBtn.Content = "\uE769";
        MusicNowPlaying.Text = Path.GetFileName(path);
        _musicTimer ??= new System.Windows.Threading.DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(500),
        };
        _musicTimer.Tick -= MusicTimer_Tick;
        _musicTimer.Tick += MusicTimer_Tick;
        _musicTimer.Start();
        OnMusicStarted(path);
    }

    private void MusicTimer_Tick(object? sender, EventArgs e)
    {
        if (!MusicPlayer.NaturalDuration.HasTimeSpan) return;
        var total = MusicPlayer.NaturalDuration.TimeSpan;
        var pos = MusicPlayer.Position;
        MusicTime.Text = FormatTime(pos) + " / " + FormatTime(total);
        if (!_musicSeeking && total.TotalSeconds > 0)
            MusicSeek.Value = pos.TotalSeconds / total.TotalSeconds * 100;
    }

    private static string FormatTime(TimeSpan t) =>
        t.TotalHours >= 1
            ? $"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}"
            : $"{t.Minutes}:{t.Seconds:00}";

    private void MusicPlayer_Opened(object sender, RoutedEventArgs e)
        => MusicTimer_Tick(null, EventArgs.Empty);

    private void MusicPlayer_Ended(object sender, RoutedEventArgs e)
        => MusicEndedExt();

    private void MusicPlayer_Failed(object sender,
        System.Windows.ExceptionRoutedEventArgs e)
    {
        _musicPlaying = false;
        MusicPlayBtn.Content = "\uE768";
        MusicNowPlaying.Text = "Tidak bisa memutar berkas ini: "
            + (e.ErrorException?.Message ?? "format tidak didukung");
    }

    private void MusicPlayPause_Click(object sender, RoutedEventArgs e)
    {
        if (MusicPlayer.Source == null)
        {
            if (_musicFiles.Count > 0) PlayMusicFile(_musicFiles[0]);
            return;
        }
        if (_musicPlaying)
        {
            MusicPlayer.Pause();
            _musicPlaying = false;
            MusicPlayBtn.Content = "\uE768";
        }
        else
        {
            MusicPlayer.Play();
            _musicPlaying = true;
            MusicPlayBtn.Content = "\uE769";
        }
    }

    private void MusicStop_Click(object sender, RoutedEventArgs e)
    {
        MusicPlayer.Stop();
        _musicPlaying = false;
        MusicPlayBtn.Content = "\uE768";
        MusicSeek.Value = 0;
        UpdateMiniPlayer();
    }

    private void MusicNext_Click(object sender, RoutedEventArgs e)
        => MusicNextExt();

    private void MusicPrev_Click(object sender, RoutedEventArgs e)
        => MusicPrevExt();

    private void MusicSeek_Changed(object sender,
        RoutedPropertyChangedEventArgs<double> e)
    {
        if (!MusicPlayer.NaturalDuration.HasTimeSpan) return;
        // Hanya seek saat pengguna menggeser (bukan dari timer):
        // timer menyetel nilai yang sama dengan posisi sekarang.
        var total = MusicPlayer.NaturalDuration.TimeSpan;
        var target = TimeSpan.FromSeconds(e.NewValue / 100 * total.TotalSeconds);
        if (Math.Abs((target - MusicPlayer.Position).TotalSeconds) > 2)
        {
            _musicSeeking = true;
            MusicPlayer.Position = target;
            _musicSeeking = false;
        }
    }

    private void MusicVolume_Changed(object sender,
        RoutedPropertyChangedEventArgs<double> e)
        => MusicPlayer.Volume = e.NewValue;

    // --- Gap batch 4b (v0.8.8): editor File Saya ---
    private void ShowTextEditor(string path)
    {
        var info = new FileInfo(path);
        if (info.Length > 2 * 1024 * 1024)
        {
            StatusText.Text = "Berkas terlalu besar untuk editor teks (>2 MB).";
            return;
        }
        string text;
        try { text = DownloadFileOps.ReadText(DownloadPaths.DownloadFolder, path); }
        catch (Exception ex)
        {
            StatusText.Text = "Tidak bisa membaca berkas: " + ex.Message;
            return;
        }
        var win = new Window
        {
            Title = "Edit — " + Path.GetFileName(path),
            Width = 760,
            Height = 560,
            Owner = this,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = (System.Windows.Media.Brush)FindResource("MjrBackground"),
        };
        var root = new DockPanel { Margin = new Thickness(12) };
        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Margin = new Thickness(0, 8, 0, 0),
        };
        DockPanel.SetDock(buttons, Dock.Bottom);
        var editor = new TextBox
        {
            Text = text,
            AcceptsReturn = true,
            AcceptsTab = true,
            FontFamily = new System.Windows.Media.FontFamily("Consolas, Cascadia Mono, monospace"),
            FontSize = 13,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            TextWrapping = TextWrapping.NoWrap,
        };
        root.Children.Add(buttons);
        root.Children.Add(editor);
        var saveBtn = new Button { Content = "Simpan", Padding = new Thickness(16, 4, 16, 4) };
        saveBtn.Click += (_, _) =>
        {
            try
            {
                DownloadFileOps.SaveText(DownloadPaths.DownloadFolder, path, text, editor.Text);
                StatusText.Text = Path.GetFileName(path) + " disimpan.";
                win.Close();
                RefreshMyFiles();
            }
            catch (Exception ex)
            {
                StatusText.Text = "Gagal menyimpan: " + ex.Message;
            }
        };
        buttons.Children.Add(saveBtn);
        win.Content = root;
        win.ShowDialog();
    }

    private async void ShowFileInfo(string path)
    {
        var info = new FileInfo(path);
        var sha = "menghitung…";
        var win = new Window
        {
            Title = "Info — " + info.Name,
            Width = 520,
            Height = 300,
            Owner = this,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = (System.Windows.Media.Brush)FindResource("MjrBackground"),
        };
        var label = new TextBlock
        {
            Margin = new Thickness(16),
            TextWrapping = TextWrapping.Wrap,
            Text = "Nama: " + info.Name
                + "\nUkuran: " + DownloadEngine.FormatBytes(info.Length)
                + " (" + info.Length + " byte)"
                + "\nDiubah: " + info.LastWriteTime.ToString("dd MMM yyyy HH:mm:ss")
                + "\nPath: " + path
                + "\nSHA-256: " + sha,
        };
        win.Content = label;
        win.Show();
        try
        {
            await using var stream = File.OpenRead(path);
            var hash = await System.Security.Cryptography.SHA256.HashDataAsync(stream);
            sha = Convert.ToHexString(hash).ToLowerInvariant();
        }
        catch (Exception ex)
        {
            sha = "gagal: " + ex.Message;
        }
        label.Text = "Nama: " + info.Name
            + "\nUkuran: " + DownloadEngine.FormatBytes(info.Length)
            + " (" + info.Length + " byte)"
            + "\nDiubah: " + info.LastWriteTime.ToString("dd MMM yyyy HH:mm:ss")
            + "\nPath: " + path
            + "\nSHA-256: " + sha;
    }

    private void CompressToZip(string path)
    {
        var zipPath = DownloadPaths.UniqueTargetPath(
            Path.GetFileNameWithoutExtension(path) + ".zip");
        try
        {
            using var zip = System.IO.Compression.ZipFile.Open(
                zipPath, System.IO.Compression.ZipArchiveMode.Create);
            System.IO.Compression.ZipFileExtensions.CreateEntryFromFile(
                zip, path, Path.GetFileName(path));
            StatusText.Text = "ZIP dibuat: " + Path.GetFileName(zipPath);
            RefreshMyFiles();
        }
        catch (Exception ex)
        {
            StatusText.Text = "Kompres ZIP gagal: " + ex.Message;
        }
    }

    private void MyFilesNewFolder_Click(object sender, RoutedEventArgs e)
    {
        var name = "Folder baru";
        var target = Path.Combine(_myFilesDir, name);
        var n = 1;
        while (Directory.Exists(target) || File.Exists(target))
            target = Path.Combine(_myFilesDir, name + " (" + (++n) + ")");
        try
        {
            Directory.CreateDirectory(target);
            RefreshMyFiles();
        }
        catch (Exception ex)
        {
            StatusText.Text = "Gagal membuat folder: " + ex.Message;
        }
    }

    private void MyFilesImport_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Filter = "Semua file (*.*)|*.*",
            Multiselect = true,
        };
        if (dlg.ShowDialog() != true) return;
        var copied = 0;
        foreach (var src in dlg.FileNames)
        {
            try
            {
                var dest = Path.Combine(_myFilesDir, Path.GetFileName(src));
                var n = 1;
                while (File.Exists(dest))
                    dest = Path.Combine(_myFilesDir,
                        Path.GetFileNameWithoutExtension(src) + " (" + (++n) + ")"
                        + Path.GetExtension(src));
                File.Copy(src, dest);
                copied++;
            }
            catch { }
        }
        StatusText.Text = copied + " berkas diimpor.";
        RefreshMyFiles();
    }

    private void MyFilesLargest_Click(object sender, RoutedEventArgs e)
    {
        var root = DownloadPaths.DownloadFolder;
        List<FileInfo> files;
        try
        {
            files = DownloadFileOps.WalkFiles(root)
                .OrderByDescending(f => f.Length)
                .Take(20).ToList();
        }
        catch
        {
            files = [];
        }
        ShowTextListDialog("Berkas terbesar",
            files.Select(f => DownloadEngine.FormatBytes(f.Length)
                + "  •  " + Path.GetRelativePath(root, f.FullName)));
    }

    private async void MyFilesDuplicates_Click(object sender, RoutedEventArgs e)
    {
        StatusText.Text = "Mencari duplikat…";
        var root = DownloadPaths.DownloadFolder;
        var lines = await Task.Run(() =>
        {
            var result = new List<string>();
            try
            {
                var bySize = DownloadFileOps.WalkFiles(root)
                    .Where(f => f.Length > 0)
                    .GroupBy(f => f.Length)
                    .Where(g => g.Count() > 1);
                foreach (var group in bySize)
                {
                    var byHash = new Dictionary<string, List<FileInfo>>();
                    foreach (var f in group)
                    {
                        try
                        {
                            using var stream = File.OpenRead(f.FullName);
                            var hash = Convert.ToHexString(
                                System.Security.Cryptography.SHA256.HashData(stream));
                            if (!byHash.TryGetValue(hash, out var list))
                                byHash[hash] = list = new List<FileInfo>();
                            list.Add(f);
                        }
                        catch { }
                    }
                    foreach (var dup in byHash.Values.Where(v => v.Count > 1))
                    {
                        result.Add(DownloadEngine.FormatBytes(dup[0].Length)
                            + " × " + dup.Count + ":");
                        foreach (var f in dup)
                            result.Add("    " + Path.GetRelativePath(root, f.FullName));
                    }
                }
            }
            catch { }
            return result;
        });
        StatusText.Text = string.Empty;
        ShowTextListDialog("Duplikat (isi identik)",
            lines.Count > 0 ? lines : ["Tidak ada duplikat."]);
    }

    private void ShowTextListDialog(string title, IEnumerable<string> lines)
    {
        var win = new Window
        {
            Title = title,
            Width = 640,
            Height = 480,
            Owner = this,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = (System.Windows.Media.Brush)FindResource("MjrBackground"),
        };
        var list = new ListBox { Margin = new Thickness(12) };
        foreach (var line in lines) list.Items.Add(line);
        win.Content = list;
        win.ShowDialog();
    }

    protected override void OnClosed(EventArgs e)
    {
        Cef.Shutdown();
        base.OnClosed(e);
    }
}
