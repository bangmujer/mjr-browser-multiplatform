using CefSharp;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Mjr.Core;

namespace Mjr.Windows;

/// <summary>
/// Fitur Chrome v0.8.13 (pilihan Ruslim 2026-12-15): pin tab,
/// mute tab, split view, bookmarks bar, DNS over HTTPS.
/// Semua teks lewat I18n.Tr (kamus 6 bahasa).
/// Batas jujur: CefSharp 156 tidak mengekspos SetAudioMuted CEF,
/// jadi mute diterapkan per elemen media via JS + MutationObserver
/// (media baru ikut bisu; audio WebAudio murni bisa lolos).
/// DoH diterapkan sebagai argumen CEF saat start — ubah = restart.
/// </summary>
public partial class MainWindow
{
    private BrowserTab? _splitTab;
    private Border? _bookmarksBar;

    // --- Pin tab ---
    private void TogglePin(BrowserTab tab)
    {
        tab.IsPinned = !tab.IsPinned;
        _tabs.Remove(tab);
        var insertAt = _tabs.TakeWhile(t => t.IsPinned).Count();
        _tabs.Insert(tab.IsPinned ? insertAt : insertAt, tab);
        RefreshTabStrip();
        PersistTabs();
    }

    // --- Mute tab (JS per elemen media; lihat ringkasan kelas) ---
    private void ToggleMute(BrowserTab tab)
    {
        tab.IsMuted = !tab.IsMuted;
        ApplyMute(tab);
        RefreshTabStrip();
    }

    private static void ApplyMute(BrowserTab tab)
    {
        var muted = tab.IsMuted ? "true" : "false";
        tab.Browser.GetMainFrame()?.ExecuteJavaScriptAsync(
            "(function(){var m=" + muted + ";"
            + "document.querySelectorAll('video,audio').forEach(function(e){e.muted=m;});"
            + "if(window.__mjrMuteObs)window.__mjrMuteObs.disconnect();"
            + "if(m){window.__mjrMuteObs=new MutationObserver(function(){"
            + "document.querySelectorAll('video,audio').forEach(function(e){e.muted=true;});});"
            + "window.__mjrMuteObs.observe(document.documentElement,{childList:true,subtree:true});}"
            + "})();");
    }

    // --- Split view: tab aktif kiri, _splitTab kanan ---
    private void ToggleSplit(BrowserTab other)
    {
        if (_splitTab == other || _activeTab == other)
        {
            ExitSplit();
            return;
        }
        _splitTab = other;
        LayoutSplit();
        RefreshTabStrip();
    }

    private void ExitSplit()
    {
        _splitTab = null;
        BrowserHost.ColumnDefinitions.Clear();
        foreach (var t in _tabs)
        {
            Grid.SetColumn(t.Browser, 0);
            t.Browser.Visibility = t == _activeTab
                ? Visibility.Visible : Visibility.Collapsed;
        }
        RefreshTabStrip();
    }

    private void LayoutSplit()
    {
        if (_splitTab == null || _activeTab == null) return;
        BrowserHost.ColumnDefinitions.Clear();
        BrowserHost.ColumnDefinitions.Add(
            new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        BrowserHost.ColumnDefinitions.Add(
            new ColumnDefinition { Width = GridLength.Auto });
        BrowserHost.ColumnDefinitions.Add(
            new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var splitter = new GridSplitter
        {
            Width = 6,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Stretch,
            Background = (System.Windows.Media.Brush)FindResource("MjrBorder"),
            ToolTip = I18n.Tr("Geser untuk mengubah lebar split"),
        };
        Grid.SetColumn(splitter, 1);
        BrowserHost.Children.Add(splitter);
        foreach (var t in _tabs)
        {
            if (t == _activeTab)
            {
                Grid.SetColumn(t.Browser, 0);
                t.Browser.Visibility = Visibility.Visible;
            }
            else if (t == _splitTab)
            {
                Grid.SetColumn(t.Browser, 2);
                t.Browser.Visibility = Visibility.Visible;
            }
            else t.Browser.Visibility = Visibility.Collapsed;
        }
        StartPagePanel.Visibility = Visibility.Collapsed;
    }

    // --- Bookmarks bar (Ctrl+Shift+O toggle; sidebar tetap Ctrl+Shift+B) ---
    private void InitBookmarksBar()
    {
        var s = MjrSettings.Load();
        if (!s.ShowBookmarksBar && s.Bookmarks.Count == 0) return;
        BuildBookmarksBar();
    }

    private void ToggleBookmarksBar()
    {
        var s = MjrSettings.Load();
        s.ShowBookmarksBar = _bookmarksBar == null;
        s.Save();
        if (s.ShowBookmarksBar) BuildBookmarksBar();
        else
        {
            BookmarksBarHost.Child = null;
            BookmarksBarHost.Visibility = Visibility.Collapsed;
            _bookmarksBar = null;
        }
    }

    private void BuildBookmarksBar()
    {
        BookmarksBarHost.Child = null;
        var strip = new StackPanel { Orientation = Orientation.Horizontal };
        var bookmarks = MjrSettings.Load().Bookmarks;
        if (bookmarks.Count == 0)
            strip.Children.Add(new TextBlock
            {
                Text = I18n.Tr("Belum ada bookmark — Ctrl+D untuk menambah"),
                Opacity = 0.6, VerticalAlignment = VerticalAlignment.Center,
            });
        foreach (var b in bookmarks)
        {
            var bookmark = b;
            var btn = new Button
            {
                Content = bookmark.Title.Length > 24
                    ? bookmark.Title[..24] + "…" : bookmark.Title,
                ToolTip = bookmark.Url,
                Margin = new Thickness(0, 0, 4, 0),
                Padding = new Thickness(8, 2, 8, 2),
            };
            btn.Click += (_, _) => NavigateActive(bookmark.Url);
            btn.MouseUp += (_, e) =>
            {
                if (e.ChangedButton == MouseButton.Middle)
                    NewTab(bookmark.Url);
            };
            var menu = new ContextMenu();
            menu.Items.Add(MenuEntry(I18n.Tr("Buka di tab baru"),
                () => NewTab(bookmark.Url)));
            menu.Items.Add(MenuEntry(I18n.Tr("Hapus bookmark"), () =>
            {
                var s = MjrSettings.Load();
                s.Bookmarks.RemoveAll(x => x.Id == bookmark.Id);
                s.Save();
                BuildBookmarksBar();
            }));
            btn.ContextMenu = menu;
            strip.Children.Add(btn);
        }
        _bookmarksBar = new Border
        {
            Child = new ScrollViewer
            {
                Content = strip,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            },
            Margin = new Thickness(10, 0, 10, 4),
        };
        BookmarksBarHost.Child = _bookmarksBar;
        BookmarksBarHost.Visibility = Visibility.Visible;
    }

    private void NavigateActive(string url)
    {
        if (_activeTab == null) { NewTab(url); return; }
        _activeTab.IsStartPage = false;
        StartPagePanel.Visibility = Visibility.Collapsed;
        _activeTab.Browser.Load(url);
    }

    // --- DNS over HTTPS (argumen CEF, berlaku sesudah restart) ---
    public static readonly (string Id, string Label, string Template)[] DohProviders =
    {
        ("off", "Mati (DNS sistem)", ""),
        ("google", "Google", "https://dns.google/dns-query{?dns}"),
        ("cloudflare", "Cloudflare", "https://cloudflare-dns.com/dns-query{?dns}"),
        ("quad9", "Quad9", "https://dns.quad9.net/dns-query{?dns}"),
    };

    private MenuItem BuildDohMenu()
    {
        var menu = new MenuItem { Header = I18n.Tr("DNS over HTTPS") };
        var current = MjrSettings.Load().DohProvider;
        foreach (var (id, label, _) in DohProviders)
        {
            var item = new MenuItem
            {
                Header = I18n.Tr(label),
                IsCheckable = true,
                IsChecked = current == id,
            };
            var captured = id;
            item.Click += (_, _) =>
            {
                var s = MjrSettings.Load();
                s.DohProvider = captured;
                s.Save();
                StatusText.Text = I18n.Tr(
                    "DNS over HTTPS diubah; berlaku sesudah restart aplikasi.");
            };
            menu.Items.Add(item);
        }
        return menu;
    }

    /// <summary>Argumen DoH untuk CefSettings saat start.
    /// Mode secure + template penyedia; LAN/localhost tetap
    /// diselesaikan Chromium secara lokal.</summary>
    internal static void ApplyDohArgs(CefSharp.Wpf.CefSettings settings)
    {
        var provider = MjrSettings.Load().DohProvider;
        var match = DohProviders.FirstOrDefault(p => p.Id == provider);
        if (match.Template.Length == 0) return;
        settings.CefCommandLineArgs["dns-over-https-mode"] = "secure";
        settings.CefCommandLineArgs["dns-over-https-templates"] = match.Template;
    }
}

public partial class MainWindow
{
    // --- MJR Sync UI (menu titik tiga) ---
    private void ShowSyncDialog()
    {
        var settings = MjrSettings.Load();
        var win = new Window
        {
            Title = I18n.Tr("MJR Sync"),
            Width = 440, Height = 380, Owner = this,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
        };
        var panel = new StackPanel { Margin = new Thickness(16) };
        TextBox Field(string label, string value)
        {
            panel.Children.Add(new TextBlock { Text = I18n.Tr(label), Margin = new Thickness(0, 8, 0, 2) });
            var box = new TextBox { Text = value };
            panel.Children.Add(box);
            return box;
        }
        var endpoint = Field("Endpoint Worker Cloudflare",
            settings.SyncEndpoint.Length > 0 ? settings.SyncEndpoint : MjrSync.DefaultEndpoint);
        var token = Field("Token perangkat", settings.SyncToken);
        // Token pairing tampil tersamar + tombol salin (keluhan Ruslim
        // 2026-12-15: token tersimpan tidak kelihatan di iPhone).
        var tokenRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 0) };
        var tokenMasked = new TextBlock
        {
            Text = settings.SyncToken.Length > 12
                ? settings.SyncToken[..6] + "…" + settings.SyncToken[^4..]
                : (settings.SyncToken.Length > 0 ? "tersimpan" : "belum pairing — terisi otomatis saat sync pertama"),
            Foreground = System.Windows.Media.Brushes.Gray,
            VerticalAlignment = VerticalAlignment.Center,
        };
        tokenRow.Children.Add(tokenMasked);
        var copyToken = new Button { Content = "Salin token", Margin = new Thickness(10, 0, 0, 0), Padding = new Thickness(10, 3, 10, 3) };
        copyToken.Click += (_, _) =>
        {
            var t = MjrSettings.Load().SyncToken;
            if (t.Length > 0) Clipboard.SetText(t);
        };
        tokenRow.Children.Add(copyToken);
        panel.Children.Add(tokenRow);
        panel.Children.Add(new TextBlock
        {
            Text = "Kolom token kosong = pairing otomatis saat sync pertama. Passphrase pilihanmu sendiri, sama di semua perangkat.",
            Foreground = System.Windows.Media.Brushes.Gray,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 6, 0, 0),
        });
        panel.Children.Add(new TextBlock { Text = I18n.Tr("Passphrase sync"), Margin = new Thickness(0, 8, 0, 2) });
        var pass = new PasswordBox();
        panel.Children.Add(pass);
        var last = settings.SyncLastUnixMs > 0
            ? DateTimeOffset.FromUnixTimeMilliseconds(settings.SyncLastUnixMs)
                .ToLocalTime().ToString("yyyy-MM-dd HH:mm")
            : "-";
        var status = new TextBlock
        {
            Text = I18n.Tr("Sync terakhir") + ": " + last,
            Margin = new Thickness(0, 12, 0, 0),
            TextWrapping = TextWrapping.Wrap,
        };
        panel.Children.Add(status);
        var syncBtn = new Button
        {
            Content = I18n.Tr("Sync sekarang"),
            Margin = new Thickness(0, 12, 0, 0),
            Padding = new Thickness(16, 6, 16, 6),
        };
        syncBtn.Click += async (_, _) =>
        {
            var s = MjrSettings.Load();
            s.SyncEndpoint = endpoint.Text.Trim();
            s.SyncToken = token.Text.Trim();
            if (string.IsNullOrEmpty(s.SyncDeviceId))
                s.SyncDeviceId = Environment.MachineName + "-" + Guid.NewGuid().ToString("N")[..6];
            s.Save();
            if (s.SyncEndpoint.Length == 0 || pass.Password.Length < 8)
            {
                status.Text = I18n.Tr("Isi endpoint dan passphrase (min. 8 karakter).");
                return;
            }
            syncBtn.IsEnabled = false;
            try
            {
                var client = new MjrSync.Client
                {
                    Endpoint = s.SyncEndpoint, Token = s.SyncToken,
                    Passphrase = pass.Password,
                };
                if (s.SyncToken.Length == 0)
                {
                    var (deviceId, pairedToken) = await client.PairAsync(
                        Environment.MachineName);
                    s.SyncDeviceId = deviceId;
                    s.SyncToken = pairedToken;
                    s.Save();
                    tokenMasked.Text = pairedToken.Length > 12
                        ? pairedToken[..6] + "…" + pairedToken[^4..] : "tersimpan";
                }
                foreach (var col in new[] { "bookmarks", "reading-list", "settings" })
                {
                    var remote = await client.PullAsync(col);
                    var baseVersion = remote?.Version ?? 0;
                    if (!await client.PushAsync(col,
                            MjrSync.LocalPayload(col), baseVersion))
                        throw new InvalidOperationException(
                            I18n.Tr("Konflik sync; coba lagi."));
                }
                s.SyncLastUnixMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                s.Save();
                status.Text = I18n.Tr("Sync selesai.");
                BuildBookmarksBar();
            }
            catch (Exception ex)
            {
                status.Text = I18n.Tr("Sync gagal") + ": " + ex.Message;
            }
            finally { syncBtn.IsEnabled = true; }
        };
        panel.Children.Add(syncBtn);
        win.Content = panel;
        win.ShowDialog();
    }
}
