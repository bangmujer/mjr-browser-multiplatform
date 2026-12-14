using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using CefSharp;
using Mjr.Core;

namespace Mjr.Windows;

/// <summary>
/// Tab Overview grid (Agent C, port iOS TabOverviewView +
/// InactiveTabsView + TabSearch + GroupDetailView kolase favicon).
/// Menggantikan menu daftar TabOverview_Click lama: kartu per tab
/// (snapshot opsional, favicon, judul, host, tombol tutup, klik =
/// aktifkan), pencarian, seksi grup dengan kolase favicon, seksi
/// tab tidak aktif &gt;21 hari (TabStore.IsInactive — lastUsed sudah
/// persisten lewat PersistTabs/_tabLastUsedAt, tidak perlu store
/// baru) + tutup semua tab tidak aktif.
///
/// Snapshot: CefSharp CaptureScreenshotAsync hanya andal untuk tab
/// yang sedang dirender; tab tersembunyi (Visibility.Collapsed)
/// bisa gagal/hitam. Karena itu snapshot dicoba async dengan
/// timeout pendek dan kartu teks adalah fallback normal, bukan
/// error. Incognito tidak pernah di-snapshot (privasi).
/// </summary>
public partial class MainWindow
{
    private void ShowTabOverviewDialog()
    {
        var win = new Window
        {
            Title = "Semua Tab",
            Width = 900,
            Height = 640,
            MinWidth = 560,
            MinHeight = 420,
            Owner = this,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
        };
        win.SetResourceReference(BackgroundProperty, "MjrBackground");

        string? groupFilter = null;

        var root = new DockPanel { Margin = new Thickness(16) };

        // --- Bar atas: pencarian + aksi ---
        var top = new StackPanel { Orientation = Orientation.Horizontal };
        DockPanel.SetDock(top, Dock.Top);
        var search = new TextBox
        {
            Width = 300,
            Margin = new Thickness(0, 0, 8, 0),
            ToolTip = "Cari tab (judul atau alamat)",
        };
        var newTabBtn = new Button
        {
            Content = "Tab baru",
            Padding = new Thickness(14, 4, 14, 4),
            Margin = new Thickness(0, 0, 8, 0),
        };
        newTabBtn.Click += (_, _) => { NewTab(); win.Close(); };
        var closeInactiveBtn = new Button
        {
            Content = "Tutup tab tidak aktif",
            Padding = new Thickness(14, 4, 14, 4),
        };
        top.Children.Add(search);
        top.Children.Add(newTabBtn);
        top.Children.Add(closeInactiveBtn);
        root.Children.Add(top);

        var body = new StackPanel { Margin = new Thickness(0, 12, 0, 0) };
        root.Children.Add(new ScrollViewer
        {
            Content = body,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        });

        long LastUsed(BrowserTab t) => _tabLastUsedAt.TryGetValue(t.Id, out var at)
            ? at
            : DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        bool IsInactiveTab(BrowserTab t) =>
            TabStore.IsInactive(LastUsed(t), t == _activeTab);

        void Rebuild()
        {
            body.Children.Clear();
            var groups = MjrSettings.Load().TabGroups;
            var query = search.Text;
            var visible = _tabs
                .Where(t => TabOverviewLogic.Matches(query, t.Title, t.Browser.Address))
                .Where(t => groupFilter == null || t.GroupId == groupFilter)
                .ToList();
            var inactive = visible.Where(IsInactiveTab).ToList();
            var active = visible.Where(t => !IsInactiveTab(t)).ToList();

            closeInactiveBtn.IsEnabled = _tabs.Any(IsInactiveTab);
            closeInactiveBtn.Content =
                $"Tutup tab tidak aktif ({_tabs.Count(IsInactiveTab)})";

            // --- Seksi grup: kartu kolase favicon ---
            var groupsWithTabs = groups
                .Select(g => (Group: g, Tabs: _tabs.Where(t => t.GroupId == g.Id).ToList()))
                .Where(x => x.Tabs.Count > 0)
                .ToList();
            if (groupsWithTabs.Count > 0 && string.IsNullOrWhiteSpace(query))
            {
                body.Children.Add(SectionTitle(
                    groupFilter == null ? "Grup" : "Grup — ketuk lagi untuk semua tab"));
                var wrap = new WrapPanel();
                foreach (var (group, tabs) in groupsWithTabs)
                    wrap.Children.Add(GroupCard(group, tabs,
                        selected: groupFilter == group.Id,
                        onClick: () =>
                        {
                            groupFilter = groupFilter == group.Id ? null : group.Id;
                            Rebuild();
                        }));
                body.Children.Add(wrap);
            }

            // --- Seksi semua tab (aktif) ---
            body.Children.Add(SectionTitle(
                groupFilter == null
                    ? $"Tab ({active.Count})"
                    : $"Tab grup ini ({active.Count})"));
            if (active.Count == 0)
                body.Children.Add(EmptyLabel("Tidak ada tab yang cocok."));
            else
            {
                var wrap = new WrapPanel();
                foreach (var tab in active)
                    wrap.Children.Add(TabCard(tab, win, Rebuild, inactive: false));
                body.Children.Add(wrap);
            }

            // --- Seksi tidak aktif >21 hari ---
            if (inactive.Count > 0)
            {
                body.Children.Add(SectionTitle(
                    $"Tidak aktif lebih dari 21 hari ({inactive.Count})"));
                var wrap = new WrapPanel();
                foreach (var tab in inactive)
                    wrap.Children.Add(TabCard(tab, win, Rebuild, inactive: true));
                body.Children.Add(wrap);
            }
        }

        closeInactiveBtn.Click += (_, _) =>
        {
            var targets = _tabs.Where(IsInactiveTab).ToList();
            if (targets.Count == 0) return;
            var answer = MessageBox.Show(
                $"Tutup {targets.Count} tab yang tidak aktif lebih dari 21 hari?",
                "Tutup tab tidak aktif",
                MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (answer != MessageBoxResult.Yes) return;
            foreach (var tab in targets) CloseTab(tab);
            Rebuild();
        };

        search.TextChanged += (_, _) => Rebuild();
        Rebuild();
        win.Content = root;
        win.ShowDialog();
    }

    private TextBlock SectionTitle(string text)
    {
        var label = new TextBlock
        {
            Text = text,
            FontSize = 15,
            FontWeight = FontWeights.SemiBold,
            Margin = new Thickness(0, 10, 0, 8),
        };
        label.SetResourceReference(TextBlock.ForegroundProperty, "MjrForeground");
        return label;
    }

    private TextBlock EmptyLabel(string text)
    {
        var label = new TextBlock { Text = text };
        label.SetResourceReference(TextBlock.ForegroundProperty, "MjrMuted");
        return label;
    }

    /// <summary>Kartu grup: kolase maks 4 favicon (2×2) + nama + jumlah tab.</summary>
    private Border GroupCard(
        TabGroup group, List<BrowserTab> tabs, bool selected, Action onClick)
    {
        var collage = new UniformGridPlaceholder();
        var hosts = TabOverviewLogic.CollageHosts(tabs.Select(t => t.Browser.Address));
        for (var i = 0; i < 4; i++)
        {
            FrameworkElement cell;
            var favicon = i < hosts.Count
                ? FaviconFor("https://" + hosts[i] + "/")
                : null;
            if (favicon != null)
                cell = new Image { Source = favicon, Width = 26, Height = 26 };
            else
                cell = Glyph("\uE774", 16, "MjrMuted");
            cell.HorizontalAlignment = HorizontalAlignment.Center;
            cell.VerticalAlignment = VerticalAlignment.Center;
            collage.Children.Add(new Border
            {
                Width = 44,
                Height = 44,
                Child = cell,
            });
        }

        var stack = new StackPanel();
        stack.Children.Add(collage);
        var name = new TextBlock
        {
            Text = TabOverviewLogic.CardTitle(group.Name, 24),
            FontWeight = FontWeights.SemiBold,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Margin = new Thickness(0, 8, 0, 0),
        };
        name.SetResourceReference(TextBlock.ForegroundProperty, "MjrForeground");
        stack.Children.Add(name);
        var count = new TextBlock { Text = $"{tabs.Count} tab" };
        count.SetResourceReference(TextBlock.ForegroundProperty, "MjrMuted");
        stack.Children.Add(count);

        var card = new Border
        {
            Width = 150,
            Padding = new Thickness(12),
            Margin = new Thickness(0, 0, 10, 10),
            CornerRadius = new CornerRadius(14),
            BorderThickness = new Thickness(selected ? 2 : 1),
            Cursor = Cursors.Hand,
            Child = stack,
            ToolTip = selected
                ? "Menampilkan grup ini — ketuk untuk semua tab"
                : "Lihat tab grup " + group.Name,
        };
        card.SetResourceReference(Border.BackgroundProperty, "MjrCard");
        if (selected)
            card.SetResourceReference(Border.BorderBrushProperty, "MjrAccent");
        else
        {
            try
            {
                card.BorderBrush = (Brush)new BrushConverter()
                    .ConvertFromString(group.Color)!;
            }
            catch
            {
                card.SetResourceReference(Border.BorderBrushProperty, "MjrBorder");
            }
        }
        card.MouseLeftButtonUp += (_, _) => onClick();
        return card;
    }

    /// <summary>Kartu satu tab: snapshot/fallback, favicon+judul, host, tutup.</summary>
    private Border TabCard(
        BrowserTab tab, Window owner, Action rebuild, bool inactive)
    {
        var isActive = tab == _activeTab;
        var stack = new StackPanel();

        // Area snapshot (fallback ikon globe/incognito).
        var snapshotHost = new Border
        {
            Height = 86,
            CornerRadius = new CornerRadius(8),
            Margin = new Thickness(0, 0, 0, 8),
            Child = Glyph(tab.IsIncognito ? "\uE727" : "\uE774", 28, "MjrMuted"),
        };
        snapshotHost.SetResourceReference(Border.BackgroundProperty, "MjrPill");
        ((FrameworkElement)snapshotHost.Child).HorizontalAlignment =
            HorizontalAlignment.Center;
        ((FrameworkElement)snapshotHost.Child).VerticalAlignment =
            VerticalAlignment.Center;
        stack.Children.Add(snapshotHost);
        if (!tab.IsIncognito && !tab.IsStartPage)
            _ = FillSnapshotAsync(tab, snapshotHost);

        // Baris favicon + judul + tombol tutup.
        var titleRow = new DockPanel();
        var close = new Button
        {
            Content = "\uE711",
            FontSize = 10,
            Width = 24,
            Height = 24,
            Padding = new Thickness(0),
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            ToolTip = "Tutup tab",
        };
        close.SetResourceReference(
            Control.FontFamilyProperty, "MjrIconFont");
        close.SetResourceReference(Control.ForegroundProperty, "MjrMuted");
        DockPanel.SetDock(close, Dock.Right);
        close.Click += (_, e) =>
        {
            e.Handled = true;
            CloseTab(tab);
            rebuild();
        };
        titleRow.Children.Add(close);

        var titleStack = new StackPanel { Orientation = Orientation.Horizontal };
        var favicon = tab.IsIncognito ? null : FaviconFor(tab.Browser.Address);
        if (favicon != null)
        {
            titleStack.Children.Add(new Image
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
            var glyph = Glyph(tab.IsIncognito ? "\uE727" : "\uE774", 12, "MjrMuted");
            glyph.Margin = new Thickness(0, 0, 6, 0);
            glyph.VerticalAlignment = VerticalAlignment.Center;
            titleStack.Children.Add(glyph);
        }
        var title = new TextBlock
        {
            Text = TabOverviewLogic.CardTitle(tab.Title),
            FontWeight = isActive ? FontWeights.SemiBold : FontWeights.Normal,
            TextTrimming = TextTrimming.CharacterEllipsis,
            MaxWidth = 150,
            VerticalAlignment = VerticalAlignment.Center,
        };
        title.SetResourceReference(TextBlock.ForegroundProperty, "MjrForeground");
        titleStack.Children.Add(title);
        titleRow.Children.Add(titleStack);
        stack.Children.Add(titleRow);

        var host = TabOverviewLogic.HostLabel(tab.Browser.Address, tab.IsStartPage);
        var sub = new TextBlock
        {
            Text = tab.IsIncognito
                ? "Incognito" + (host.Length > 0 ? " • " + host : "")
                : host,
            FontSize = 11,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Margin = new Thickness(0, 2, 0, 0),
        };
        sub.SetResourceReference(TextBlock.ForegroundProperty, "MjrMuted");
        stack.Children.Add(sub);

        if (inactive && _tabLastUsedAt.TryGetValue(tab.Id, out var at))
        {
            var lastUsed = new TextBlock
            {
                Text = TabOverviewLogic.LastUsedLabel(TabStore.DaysAgo(at)),
                FontSize = 11,
                Margin = new Thickness(0, 2, 0, 0),
            };
            lastUsed.SetResourceReference(
                TextBlock.ForegroundProperty, "MjrMuted");
            stack.Children.Add(lastUsed);
        }

        var card = new Border
        {
            Width = 210,
            Padding = new Thickness(10),
            Margin = new Thickness(0, 0, 10, 10),
            CornerRadius = new CornerRadius(14),
            BorderThickness = new Thickness(isActive ? 2 : 1),
            Cursor = Cursors.Hand,
            Child = stack,
            ToolTip = tab.Browser.Address,
        };
        card.SetResourceReference(Border.BackgroundProperty, "MjrCard");
        card.SetResourceReference(
            Border.BorderBrushProperty, isActive ? "MjrAccent" : "MjrBorder");
        card.MouseLeftButtonUp += (_, _) =>
        {
            ActivateTab(tab);
            owner.Close();
        };
        return card;
    }

    private TextBlock Glyph(string glyph, double size, string brushKey)
    {
        var text = new TextBlock { Text = glyph, FontSize = size };
        text.SetResourceReference(TextBlock.FontFamilyProperty, "MjrIconFont");
        text.SetResourceReference(TextBlock.ForegroundProperty, brushKey);
        return text;
    }

    /// <summary>
    /// Snapshot opsional lewat DevTools Page.captureScreenshot
    /// (CefSharp.Wpf.ChromiumWebBrowser tidak punya
    /// CaptureScreenshotAsync — itu hanya varian HwndHost).
    /// Timeout 1,5 dtk; gagal/timeout/kosong = kartu teks tetap
    /// (fallback normal untuk tab tersembunyi). Tidak pernah melempar.
    /// </summary>
    private async Task FillSnapshotAsync(BrowserTab tab, Border host)
    {
        try
        {
            var client = new CefSharp.DevTools.Page.PageClient(
                tab.Browser.GetDevToolsClient());
            var shot = client.CaptureScreenshotAsync(
                CefSharp.DevTools.Page.CaptureScreenshotFormat.Png);
            var done = await Task.WhenAny(shot, Task.Delay(1500));
            if (done != shot) return;
            var response = await shot;
            var png = response?.Data;
            if (png == null || png.Length == 0) return;
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.StreamSource = new MemoryStream(png);
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.DecodePixelWidth = 380;
            bmp.EndInit();
            bmp.Freeze();
            await Dispatcher.InvokeAsync(() =>
            {
                host.Child = new Image
                {
                    Source = bmp,
                    Stretch = Stretch.UniformToFill,
                };
            });
        }
        catch
        {
            // Fallback kartu teks — bukan error yang perlu dilaporkan.
        }
    }

    /// <summary>Grid 2×2 sederhana untuk kolase favicon grup.</summary>
    private sealed class UniformGridPlaceholder
        : System.Windows.Controls.Primitives.UniformGrid
    {
        public UniformGridPlaceholder()
        {
            Rows = 2;
            Columns = 2;
            HorizontalAlignment = HorizontalAlignment.Left;
        }
    }
}
