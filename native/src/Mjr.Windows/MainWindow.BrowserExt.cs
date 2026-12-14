using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using Mjr.Core;

namespace Mjr.Windows;

/// <summary>
/// Ekstensi browser (staging Agent Browser-Ekstensi): tawaran
/// simpan login, QR halaman, Paste Link halaman awal, bagikan
/// sesi, lihat source, hub pengaturan searchable. UI Indonesia,
/// token Mjr* via DynamicResource. Titik tempel di INTEGRASI.md.
/// </summary>
public partial class MainWindow
{
    // ---------- (a) Tawaran simpan login ----------

    /// <summary>Dipanggil dari BrowserBridge.LoginSubmitted (patch
    /// BrowserBridge di INTEGRASI.md). Tab incognito dibuang di
    /// sini; host harus cocok dengan alamat tab saat ini dan lolos
    /// AutofillPolicy (HTTPS/loopback). Kata sandi tidak pernah
    /// ditulis ke status bar/log.</summary>
    private void OnLoginSubmitted(BrowserTab tab, LoginSubmission sub)
    {
        if (tab.IsIncognito) return;
        Uri uri;
        try { uri = new Uri(tab.Browser.Address); } catch { return; }
        if (!AutofillPolicy.IsSchemeAllowed(uri)) return;
        if (!string.Equals(uri.Host, sub.Host,
                StringComparison.OrdinalIgnoreCase))
            return;

        var settings = MjrSettings.Load();
        var entries = PasswordStore.Load();
        var offer = LoginCapture.Decide(
            sub, entries, settings.PasswordNeverSaveHosts);
        if (offer == LoginOffer.None) return;

        var update = offer == LoginOffer.UpdateExisting;
        var dialog = new Window
        {
            Title = update ? "Perbarui kata sandi?" : "Simpan kata sandi?",
            Width = 420,
            Height = 220,
            Owner = this,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
        };
        dialog.SetResourceReference(Window.BackgroundProperty, "MjrBackground");
        var root = new StackPanel { Margin = new Thickness(16) };
        var label = new TextBlock
        {
            Text = (update
                    ? "Kata sandi untuk "
                    : "Simpan login untuk ")
                + sub.Host
                + (sub.Username.Length > 0 ? " (" + sub.Username + ")" : "")
                + "?",
            TextWrapping = TextWrapping.Wrap,
            FontSize = 14,
        };
        label.SetResourceReference(TextBlock.ForegroundProperty, "MjrForeground");
        root.Children.Add(label);
        var note = new TextBlock
        {
            Text = "Tersimpan terenkripsi di perangkat ini saja.",
            Margin = new Thickness(0, 6, 0, 0),
        };
        note.SetResourceReference(TextBlock.ForegroundProperty, "MjrMuted");
        root.Children.Add(note);

        var row = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 18, 0, 0),
        };
        var neverBtn = new Button
        {
            Content = "Jangan tanya lagi",
            Margin = new Thickness(0, 0, 8, 0),
            Padding = new Thickness(12, 4, 12, 4),
        };
        neverBtn.Click += (_, _) =>
        {
            var s = MjrSettings.Load();
            if (!s.PasswordNeverSaveHosts.Contains(sub.Host))
            {
                s.PasswordNeverSaveHosts.Add(sub.Host);
                s.Save();
            }
            dialog.Close();
        };
        var noBtn = new Button
        {
            Content = "Tidak",
            Margin = new Thickness(0, 0, 8, 0),
            Padding = new Thickness(12, 4, 12, 4),
        };
        noBtn.Click += (_, _) => dialog.Close();
        var yesBtn = new Button
        {
            Content = update ? "Perbarui" : "Simpan",
            Padding = new Thickness(16, 4, 16, 4),
        };
        yesBtn.Click += (_, _) =>
        {
            var list = PasswordStore.Load();
            LoginCapture.Apply(list, sub);
            PasswordStore.Save(list);
            StatusText.Text = (update
                ? "Kata sandi diperbarui untuk "
                : "Login tersimpan untuk ") + sub.Host;
            dialog.Close();
        };
        row.Children.Add(neverBtn);
        row.Children.Add(noBtn);
        row.Children.Add(yesBtn);
        root.Children.Add(row);
        dialog.Content = root;
        dialog.Show();
    }

    // ---------- (c) QR halaman + Paste Link ----------

    /// <summary>QR code URL halaman aktif (pindai dari HP).</summary>
    private void ShowPageQr()
    {
        var url = _activeTab?.Browser.Address;
        if (string.IsNullOrEmpty(url) || url == "about:blank" ||
            _activeTab!.IsStartPage)
        {
            StatusText.Text = "Tidak ada halaman untuk dibuatkan QR.";
            return;
        }
        byte[] png;
        try { png = QrCode.PngBytes(url); }
        catch (Exception ex)
        {
            StatusText.Text = "QR gagal: " + ex.Message;
            return;
        }
        var image = new BitmapImage();
        using (var ms = new MemoryStream(png))
        {
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.StreamSource = ms;
            image.EndInit();
        }
        var dialog = new Window
        {
            Title = "QR halaman ini",
            Width = 340,
            Height = 420,
            Owner = this,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
        };
        dialog.SetResourceReference(Window.BackgroundProperty, "MjrBackground");
        var root = new StackPanel { Margin = new Thickness(16) };
        root.Children.Add(new Image
        {
            Source = image,
            Width = 260,
            Height = 260,
            HorizontalAlignment = HorizontalAlignment.Center,
        });
        var label = new TextBlock
        {
            Text = url,
            TextWrapping = TextWrapping.Wrap,
            TextAlignment = TextAlignment.Center,
            Margin = new Thickness(0, 10, 0, 0),
        };
        label.SetResourceReference(TextBlock.ForegroundProperty, "MjrMuted");
        root.Children.Add(label);
        var copyBtn = new Button
        {
            Content = "Salin tautan",
            Margin = new Thickness(0, 12, 0, 0),
            Padding = new Thickness(12, 4, 12, 4),
            HorizontalAlignment = HorizontalAlignment.Center,
        };
        copyBtn.Click += (_, _) =>
        {
            Clipboard.SetText(url);
            StatusText.Text = "Tautan disalin.";
        };
        root.Children.Add(copyBtn);
        dialog.Content = root;
        dialog.ShowDialog();
    }

    /// <summary>Baris Paste Link untuk halaman awal: tempel URL
    /// dari clipboard lalu buka. Dipanggil dari BuildStartPage
    /// sesudah baris cari (INTEGRASI.md).</summary>
    private UIElement BuildPasteLinkRow()
    {
        var row = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Margin = new Thickness(0, 0, 0, 16),
        };
        var btn = new Button
        {
            Content = "Tempel link dari clipboard",
            Padding = new Thickness(12, 4, 12, 4),
        };
        btn.Click += (_, _) =>
        {
            string text;
            try { text = Clipboard.GetText().Trim(); }
            catch { text = ""; }
            if (text.Length == 0)
            {
                StatusText.Text = "Clipboard kosong.";
                return;
            }
            StartPageSearch(text);
        };
        row.Children.Add(btn);
        return row;
    }

    // ---------- (d) Bagikan sesi + lihat source ----------

    private List<SessionTab> CurrentSessionTabs() =>
        _tabs.Select(t => new SessionTab(
            t.Title, t.Browser.Address ?? "", t.IsIncognito)).ToList();

    /// <summary>Ekspor daftar tab terbuka: salin teks atau simpan
    /// berkas .txt/.json. Incognito tidak pernah ikut.</summary>
    private void ShareSession()
    {
        var tabs = CurrentSessionTabs();
        if (SessionExport.Count(tabs) == 0)
        {
            StatusText.Text = "Tidak ada tab untuk dibagikan.";
            return;
        }
        var dialog = new Window
        {
            Title = "Bagikan sesi",
            Width = 520,
            Height = 440,
            Owner = this,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
        };
        dialog.SetResourceReference(Window.BackgroundProperty, "MjrBackground");
        var root = new DockPanel { Margin = new Thickness(16) };
        var row = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 12, 0, 0),
        };
        var copyBtn = new Button
        {
            Content = "Salin teks",
            Margin = new Thickness(0, 0, 8, 0),
            Padding = new Thickness(12, 4, 12, 4),
        };
        copyBtn.Click += (_, _) =>
        {
            Clipboard.SetText(SessionExport.ToText(tabs));
            StatusText.Text = "Sesi disalin (" +
                SessionExport.Count(tabs) + " tab).";
            dialog.Close();
        };
        var saveBtn = new Button
        {
            Content = "Simpan berkas…",
            Padding = new Thickness(12, 4, 12, 4),
        };
        saveBtn.Click += (_, _) =>
        {
            var dlg = new SaveFileDialog
            {
                Title = "Simpan sesi",
                FileName = "sesi-mjr-" +
                    DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".txt",
                Filter = "Teks (*.txt)|*.txt|JSON (*.json)|*.json",
            };
            if (dlg.ShowDialog(this) != true) return;
            var json = dlg.FileName.EndsWith(".json",
                StringComparison.OrdinalIgnoreCase);
            File.WriteAllText(dlg.FileName,
                json ? SessionExport.ToJson(tabs)
                     : SessionExport.ToText(tabs));
            StatusText.Text = "Sesi disimpan: " + dlg.FileName;
            dialog.Close();
        };
        row.Children.Add(copyBtn);
        row.Children.Add(saveBtn);
        DockPanel.SetDock(row, Dock.Bottom);
        root.Children.Add(row);
        root.Children.Add(new TextBox
        {
            Text = SessionExport.ToText(tabs),
            IsReadOnly = true,
            TextWrapping = TextWrapping.Wrap,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            FontFamily = new FontFamily("Consolas, Cascadia Mono, Courier New, Segoe UI"),
        });
        dialog.Content = root;
        dialog.ShowDialog();
    }

    /// <summary>Lihat source: DOM terserialisasi halaman aktif
    /// (outerHTML sesudah JS jalan — bukan HTML mentah server;
    /// untuk itu buka view-source: di tab baru dari tombol).</summary>
    private async void ShowPageSource()
    {
        if (_activeTab == null || _activeTab.IsStartPage)
        {
            StatusText.Text = "Tidak ada halaman untuk dilihat source-nya.";
            return;
        }
        var tab = _activeTab;
        var html = await tab.Bridge.EvalAsync(
            "document.documentElement.outerHTML", timeoutMs: 15000);
        if (string.IsNullOrEmpty(html))
        {
            StatusText.Text = "Source tidak bisa diambil dari halaman ini.";
            return;
        }
        var dialog = new Window
        {
            Title = "Source — " + tab.Browser.Address,
            Width = 820,
            Height = 560,
            Owner = this,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
        };
        dialog.SetResourceReference(Window.BackgroundProperty, "MjrBackground");
        var root = new DockPanel { Margin = new Thickness(12) };
        var row = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 10, 0, 0),
        };
        var rawBtn = new Button
        {
            Content = "Buka view-source: di tab baru",
            Margin = new Thickness(0, 0, 8, 0),
            Padding = new Thickness(12, 4, 12, 4),
        };
        rawBtn.Click += (_, _) =>
        {
            NewTab("view-source:" + tab.Browser.Address);
            dialog.Close();
        };
        var copyBtn = new Button
        {
            Content = "Salin",
            Margin = new Thickness(0, 0, 8, 0),
            Padding = new Thickness(12, 4, 12, 4),
        };
        copyBtn.Click += (_, _) =>
        {
            Clipboard.SetText(html);
            StatusText.Text = "Source disalin.";
        };
        var saveBtn = new Button
        {
            Content = "Simpan .html…",
            Padding = new Thickness(12, 4, 12, 4),
        };
        saveBtn.Click += (_, _) =>
        {
            var dlg = new SaveFileDialog
            {
                Title = "Simpan source",
                FileName = "source.html",
                Filter = "HTML (*.html)|*.html",
            };
            if (dlg.ShowDialog(this) == true)
            {
                File.WriteAllText(dlg.FileName, html);
                StatusText.Text = "Source disimpan: " + dlg.FileName;
            }
        };
        row.Children.Add(rawBtn);
        row.Children.Add(copyBtn);
        row.Children.Add(saveBtn);
        DockPanel.SetDock(row, Dock.Bottom);
        root.Children.Add(row);
        root.Children.Add(new TextBox
        {
            Text = html,
            IsReadOnly = true,
            TextWrapping = TextWrapping.NoWrap,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            FontFamily = new FontFamily("Consolas, Cascadia Mono, Courier New, Segoe UI"),
            FontSize = 12,
        });
        dialog.Content = root;
        dialog.Show();
    }

    // ---------- (e) Hub pengaturan searchable ----------

    /// <summary>Cari pengaturan lalu lompat ke halamannya. Batas:
    /// lompat ke halaman (Tools/Browser/AI), belum scroll ke
    /// kontrol persis di dalam Tools.</summary>
    private void ShowSettingsHub()
    {
        var dialog = new Window
        {
            Title = "Cari pengaturan",
            Width = 520,
            Height = 480,
            Owner = this,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
        };
        dialog.SetResourceReference(Window.BackgroundProperty, "MjrBackground");
        var root = new DockPanel { Margin = new Thickness(16) };
        var search = new TextBox
        {
            Margin = new Thickness(0, 0, 0, 10),
            ToolTip = "Ketik kata kunci, mis. proxy, tema, kata sandi…",
        };
        var list = new ListBox();
        void Refresh()
        {
            list.ItemsSource = SettingsCatalog.Search(search.Text)
                .Select(e => e.Title + "  —  " + e.Section)
                .ToList();
        }
        search.TextChanged += (_, _) => Refresh();
        Refresh();
        void Open()
        {
            var results = SettingsCatalog.Search(search.Text);
            if (list.SelectedIndex < 0 ||
                list.SelectedIndex >= results.Count)
                return;
            var entry = results[list.SelectedIndex];
            dialog.Close();
            if (entry.PageTag == "Browser")
                StatusText.Text = entry.Title +
                    ": ada di menu titik tiga halaman browser.";
            else
                ShowPage(entry.PageTag);
        }
        list.MouseDoubleClick += (_, _) => Open();
        var openBtn = new Button
        {
            Content = "Buka",
            Margin = new Thickness(0, 10, 0, 0),
            Padding = new Thickness(16, 4, 16, 4),
            HorizontalAlignment = HorizontalAlignment.Right,
        };
        openBtn.Click += (_, _) => Open();
        DockPanel.SetDock(search, Dock.Top);
        DockPanel.SetDock(openBtn, Dock.Bottom);
        root.Children.Add(search);
        root.Children.Add(openBtn);
        root.Children.Add(list);
        dialog.Content = root;
        dialog.ShowDialog();
    }
}
