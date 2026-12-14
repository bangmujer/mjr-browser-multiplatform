using CefSharp;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Mjr.Core;

namespace Mjr.Windows;

/// <summary>
/// Fitur Safari v0.8.15 (pilihan Ruslim 2026-12-15): Web Apps,
/// Hide Distracting Items, Profil, Handoff via MJR Sync, Ringkas
/// halaman AI, Mode Fokus, Sembunyikan IP (proxy+DoH, bukan
/// Private Relay Apple). Teks lewat I18n.Tr.
/// Batas jujur: ganti profil = restart aplikasi (cache CEF per
/// profil ditentukan saat Cef.Initialize); WebAuthn/passkey tidak
/// ada kode khusus — bergantung dukungan CEF/Chromium + Windows
/// Hello, belum terbukti di perangkat.
/// </summary>
public partial class MainWindow
{
    private bool _focusMode;
    private readonly List<(UIElement El, Visibility Vis)> _focusSaved = new();

    // --- Mode Fokus ---
    private void ToggleFocusMode()
    {
        _focusMode = !_focusMode;
        if (_focusMode)
        {
            _focusSaved.Clear();
            foreach (var el in new UIElement[]
                     { SidebarPanel, FindBar })
            {
                _focusSaved.Add((el, el.Visibility));
                el.Visibility = Visibility.Collapsed;
            }
            WindowStyle = WindowStyle.None;
            WindowState = WindowState.Maximized;
            StatusText.Text = I18n.Tr("Mode Fokus — Esc untuk keluar");
        }
        else
        {
            foreach (var (el, vis) in _focusSaved) el.Visibility = vis;
            WindowStyle = WindowStyle.SingleBorderWindow;
            WindowState = WindowState.Normal;
        }
    }

    // --- Hide Distracting Items ---
    private void StartHidePicker()
    {
        if (_activeTab == null) return;
        _activeTab.Browser.GetMainFrame()?.ExecuteJavaScriptAsync(
            "(function(){if(window.__mjrHide)return;window.__mjrHide=1;"
            + "var last=null;"
            + "function sel(e){var p=[];while(e&&e.nodeType===1&&p.length<4){"
            + "var s=e.tagName.toLowerCase();if(e.id)s+='#'+e.id;"
            + "else if(e.className&&typeof e.className==='string')"
            + "s+='.'+e.className.trim().split(/\\s+/).join('.');"
            + "p.unshift(s);e=e.parentElement;}return p.join(' > ');}"
            + "document.addEventListener('mouseover',function(ev){"
            + "if(last)last.style.outline='';last=ev.target;"
            + "last.style.outline='2px solid #0F766E';},true);"
            + "document.addEventListener('click',function(ev){"
            + "ev.preventDefault();ev.stopPropagation();"
            + "var s=sel(ev.target);ev.target.style.display='none';"
            + "if(window.MjrLog&&MjrLog.postMessage)MjrLog.postMessage('MJR_HIDE|'+s);window.__mjrHide=0;"
            + "if(last)last.style.outline='';},true);})();");
        StatusText.Text = I18n.Tr("Klik elemen yang mau disembunyikan");
    }

    internal void OnHideSelector(string selector)
    {
        if (_activeTab == null) return;
        var host = SiteSettingsStore.HostOf(_activeTab.Browser.Address);
        if (host == null) return;
        var s = MjrSettings.Load();
        if (!s.HideRules.TryGetValue(host, out var list))
            s.HideRules[host] = list = new List<string>();
        if (!list.Contains(selector)) list.Add(selector);
        s.Save();
        StatusText.Text = I18n.Tr("Elemen disembunyikan untuk situs ini");
    }

    internal void ApplyHideRules(BrowserTab tab)
    {
        var host = SiteSettingsStore.HostOf(tab.Browser.Address);
        if (host == null) return;
        var rules = MjrSettings.Load().HideRules;
        if (!rules.TryGetValue(host, out var list) || list.Count == 0) return;
        var css = string.Join(",", list) + "{display:none !important}";
        tab.Browser.GetMainFrame()?.ExecuteJavaScriptAsync(
            "(function(){var st=document.createElement('style');"
            + "st.textContent=" + System.Text.Json.JsonSerializer.Serialize(css)
            + ";document.documentElement.appendChild(st);})();");
    }

    private void ResetHideRules()
    {
        if (_activeTab == null) return;
        var host = SiteSettingsStore.HostOf(_activeTab.Browser.Address);
        if (host == null) return;
        var s = MjrSettings.Load();
        s.HideRules.Remove(host);
        s.Save();
        _activeTab.Browser.Reload();
    }

    // --- Web Apps ---
    private void InstallWebApp()
    {
        if (_activeTab == null || string.IsNullOrEmpty(_activeTab.Browser.Address))
            return;
        var name = _activeTab.Title;
        var url = _activeTab.Browser.Address;
        var s = MjrSettings.Load();
        s.WebApps.RemoveAll(w => w.Url == url);
        s.WebApps.Add(new WebAppEntry(name, url));
        s.Save();
        try
        {
            var desktop = Environment.GetFolderPath(
                Environment.SpecialFolder.DesktopDirectory);
            var exe = Environment.ProcessPath ?? "MJRBrowser.exe";
            File.WriteAllText(Path.Combine(desktop, name + ".url"),
                "[InternetShortcut]\r\nURL=" + url + "\r\n");
            var startMenu = Path.Combine(Environment.GetFolderPath(
                Environment.SpecialFolder.StartMenu), "Programs");
            File.WriteAllText(Path.Combine(startMenu, name + ".url"),
                "[InternetShortcut]\r\nURL=" + url + "\r\n");
            _ = exe;
        }
        catch { }
        StatusText.Text = I18n.Tr("Web app terpasang") + ": " + name;
    }

    private void ShowWebApps()
    {
        var s = MjrSettings.Load();
        var win = new Window
        {
            Title = I18n.Tr("Web Apps"), Width = 420, Height = 360,
            Owner = this, WindowStartupLocation = WindowStartupLocation.CenterOwner,
        };
        var list = new ListBox();
        foreach (var w in s.WebApps)
            list.Items.Add(new ListBoxItem { Content = w.Name + " — " + w.Url, Tag = w });
        list.MouseDoubleClick += (_, _) =>
        {
            if (list.SelectedItem is ListBoxItem { Tag: WebAppEntry w })
                NewTab(w.Url);
        };
        var del = new Button { Content = I18n.Tr("Hapus web app"), Margin = new Thickness(0, 8, 0, 0) };
        del.Click += (_, _) =>
        {
            if (list.SelectedItem is ListBoxItem { Tag: WebAppEntry w })
            {
                var st = MjrSettings.Load();
                st.WebApps.RemoveAll(x => x.Url == w.Url);
                st.Save();
                list.Items.Remove(list.SelectedItem);
            }
        };
        var panel = new DockPanel { Margin = new Thickness(12) };
        DockPanel.SetDock(del, Dock.Bottom);
        panel.Children.Add(del);
        panel.Children.Add(list);
        win.Content = panel;
        win.ShowDialog();
    }

    // --- Profil (ganti = restart, cache CEF per profil) ---
    internal static string CurrentProfile =>
        Environment.GetEnvironmentVariable("MJR_PROFILE") ?? "Pribadi";

    private void SwitchProfile(string profile)
    {
        var exe = Environment.ProcessPath;
        if (exe == null) return;
        var psi = new ProcessStartInfo(exe) { UseShellExecute = false };
        psi.Environment["MJR_PROFILE"] = profile;
        Process.Start(psi);
        Close();
    }

    private MenuItem BuildProfileMenu()
    {
        var menu = new MenuItem { Header = I18n.Tr("Profil") + ": " + CurrentProfile };
        var s = MjrSettings.Load();
        foreach (var p in s.Profiles)
        {
            var captured = p;
            menu.Items.Add(MenuEntry(p, () => SwitchProfile(captured)));
        }
        menu.Items.Add(MenuEntry(I18n.Tr("Profil baru…"), () =>
        {
            var name = PromptText(I18n.Tr("Nama profil baru"));
            if (string.IsNullOrWhiteSpace(name)) return;
            var st = MjrSettings.Load();
            if (!st.Profiles.Contains(name)) st.Profiles.Add(name);
            st.Save();
            SwitchProfile(name);
        }));
        return menu;
    }

    private string? PromptText(string label)
    {
        var win = new Window
        {
            Title = label, Width = 340, Height = 160, Owner = this,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
        };
        var box = new TextBox { Margin = new Thickness(12) };
        var ok = new Button { Content = "OK", IsDefault = true, Margin = new Thickness(12, 0, 12, 12) };
        ok.Click += (_, _) => { win.DialogResult = true; win.Close(); };
        var panel = new StackPanel();
        panel.Children.Add(box);
        panel.Children.Add(ok);
        win.Content = panel;
        return win.ShowDialog() == true ? box.Text.Trim() : null;
    }

    // --- Handoff via MJR Sync (koleksi tabs) ---
    private async void ShowHandoff()
    {
        var s = MjrSettings.Load();
        if (s.SyncToken.Length == 0)
        {
            StatusText.Text = I18n.Tr("Pasangkan MJR Sync dulu (menu titik tiga).");
            return;
        }
        var pass = PromptText(I18n.Tr("Passphrase sync"));
        if (string.IsNullOrEmpty(pass)) return;
        try
        {
            var client = new MjrSync.Client
            {
                Endpoint = s.SyncEndpoint.Length > 0
                    ? s.SyncEndpoint : MjrSync.DefaultEndpoint,
                Token = s.SyncToken, Passphrase = pass,
            };
            var remote = await client.PullAsync("tabs");
            if (remote == null)
            {
                StatusText.Text = I18n.Tr("Tidak ada tab perangkat lain.");
                return;
            }
            StatusText.Text = remote.Value.Plaintext.Length > 120
                ? remote.Value.Plaintext[..120] + "…"
                : remote.Value.Plaintext;
        }
        catch (Exception ex)
        {
            StatusText.Text = I18n.Tr("Handoff gagal") + ": " + ex.Message;
        }
    }

    // --- Ringkas halaman AI ---
    private async void SummarizePage()
    {
        if (_activeTab == null) return;
        if (!new AiClient(_aiSettings).Configured)
        {
            StatusText.Text = I18n.Tr("Isi kunci AI dulu (tab AI → Pengaturan).");
            return;
        }
        var text = await _activeTab.Browser.GetMainFrame()
            .EvaluateScriptAsync("document.body.innerText.slice(0,12000)");
        var page = text.Result?.ToString() ?? "";
        if (page.Length == 0) return;
        using var client = new AiClient(_aiSettings);
        var result = await client.ChatAsync(new List<AiMessage>
        {
            new() { Role = "user", Content =
                "Ringkas halaman ini dalam bahasa yang sama, poin-poin singkat:\n\n" + page },
        });
        MessageBox.Show(this, result.Text, I18n.Tr("Ringkasan halaman"));
    }

    // --- Sembunyikan IP (proxy + DoH, bukan Private Relay) ---
    private void ToggleHideIp()
    {
        var s = MjrSettings.Load();
        s.HideIpEnabled = !s.HideIpEnabled;
        if (s.HideIpEnabled && s.DohProvider == "off")
            s.DohProvider = "cloudflare";
        s.Save();
        StatusText.Text = I18n.Tr(s.HideIpEnabled
            ? "Sembunyikan IP aktif (proxy terkonfigurasi + DoH; bukan Private Relay, IP terlihat penyedia proxy; berlaku sesudah restart)"
            : "Sembunyikan IP mati (berlaku sesudah restart)");
    }

    internal MenuItem BuildSafariMenu()
    {
        var menu = new MenuItem { Header = I18n.Tr("Fitur Safari") };
        menu.Items.Add(MenuEntry(I18n.Tr("Pasang sebagai Web App"), InstallWebApp));
        menu.Items.Add(MenuEntry(I18n.Tr("Web Apps terpasang…"), ShowWebApps));
        menu.Items.Add(MenuEntry(I18n.Tr("Sembunyikan elemen…"), StartHidePicker));
        menu.Items.Add(MenuEntry(I18n.Tr("Reset elemen tersembunyi situs ini"), ResetHideRules));
        menu.Items.Add(BuildProfileMenu());
        menu.Items.Add(MenuEntry(I18n.Tr("Handoff dari perangkat lain…"), ShowHandoff));
        menu.Items.Add(MenuEntry(I18n.Tr("Ringkas halaman (AI)"), SummarizePage));
        menu.Items.Add(MenuEntry(I18n.Tr("Mode Fokus (Esc keluar)"), ToggleFocusMode));
        menu.Items.Add(MenuEntry(I18n.Tr("Sembunyikan IP (proxy + DoH)"), ToggleHideIp));
        return menu;
    }
}
