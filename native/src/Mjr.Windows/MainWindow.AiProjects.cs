using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using Mjr.Core;

namespace Mjr.Windows;

/// <summary>
/// AI Projects + Buat gambar (port AIChatProject/ProjectLibraryView/
/// ImageGenerationView iOS). Partial terpisah supaya MainWindow.xaml.cs
/// hanya disentuh di titik integrasi kecil (lihat INTEGRASI.md):
/// InitAi memanggil InitAiProjects, RefreshAiSessionBox dan
/// AiSessionBox_SelectionChanged diarahkan ke versi terfilter di sini,
/// sesi baru masuk proyek yang sedang difilter.
///
/// Filter proyek: "" = Semua sesi, "\0" = Tanpa proyek, selain itu id
/// proyek. Daftar sesi di AiSessionBox selalu hasil filter ini —
/// indeks ComboBox TIDAK lagi sama dengan indeks _aiSessions.
/// </summary>
public partial class MainWindow
{
    private const string AiFilterAll = "";
    private const string AiFilterNone = "\0";

    private AiProjectStore _aiProjectStore = new();
    private string _aiProjectFilter = AiFilterAll;
    private bool _aiProjectUiGuard;

    /// <summary>Panggil dari InitAi sesudah _aiSessions dimuat.</summary>
    private void InitAiProjects()
    {
        _aiProjectStore = AiProjectStore.Load();
        _aiProjectStore.Prune(_aiSessions.Select(s => s.Id));
        RefreshAiProjectBox();
    }

    /// <summary>Sesi yang tampil menurut filter proyek aktif (urutan _aiSessions dipertahankan).</summary>
    private List<AiSession> FilteredAiSessions() => _aiProjectFilter switch
    {
        AiFilterAll => _aiSessions.ToList(),
        AiFilterNone => _aiSessions
            .Where(s => _aiProjectStore.ProjectIdFor(s.Id) == null).ToList(),
        var id => _aiSessions
            .Where(s => _aiProjectStore.ProjectIdFor(s.Id) == id).ToList(),
    };

    /// <summary>Pengganti badan RefreshAiSessionBox lama (sadar filter).</summary>
    private void RefreshAiSessionBoxFiltered()
    {
        var filtered = FilteredAiSessions();
        _aiProjectUiGuard = true;
        try
        {
            AiSessionBox.ItemsSource = null;
            AiSessionBox.ItemsSource = filtered.Select(s => s.Title).ToList();
            AiSessionBox.SelectedIndex = _aiCurrent == null
                ? -1
                : filtered.IndexOf(_aiCurrent);
        }
        finally { _aiProjectUiGuard = false; }
    }

    /// <summary>Pengganti badan AiSessionBox_SelectionChanged lama (indeks = daftar terfilter).</summary>
    private void AiSessionBox_SelectionChangedFiltered()
    {
        if (_aiProjectUiGuard) return;
        var filtered = FilteredAiSessions();
        if (AiSessionBox.SelectedIndex < 0 || AiSessionBox.SelectedIndex >= filtered.Count) return;
        _aiCurrent = filtered[AiSessionBox.SelectedIndex];
        RenderAiMessages();
    }

    /// <summary>
    /// Sesi baru mengikuti filter: dibuat di proyek yang sedang
    /// difilter (filter Semua/Tanpa proyek = tanpa proyek).
    /// Panggil sesudah NewAiSession(add: true).
    /// </summary>
    private void AssignNewAiSessionToFilter(AiSession session)
    {
        if (_aiProjectFilter != AiFilterAll && _aiProjectFilter != AiFilterNone)
            _aiProjectStore.SetSessionProject(session.Id, _aiProjectFilter);
    }

    private void RefreshAiProjectBox()
    {
        _aiProjectUiGuard = true;
        try
        {
            AiProjectBox.Items.Clear();
            AiProjectBox.Items.Add(new ComboBoxItem
            {
                Content = $"Semua sesi ({_aiSessions.Count})",
                Tag = AiFilterAll,
            });
            AiProjectBox.Items.Add(new ComboBoxItem
            {
                Content = $"Tanpa proyek ({_aiProjectStore.SessionCount(null, _aiSessions)})",
                Tag = AiFilterNone,
            });
            foreach (var p in _aiProjectStore.Projects)
            {
                AiProjectBox.Items.Add(new ComboBoxItem
                {
                    Content = $"{p.Name} ({_aiProjectStore.SessionCount(p.Id, _aiSessions)})",
                    Tag = p.Id,
                });
            }
            AiProjectBox.SelectedIndex = 0;
            for (var i = 0; i < AiProjectBox.Items.Count; i++)
            {
                if (AiProjectBox.Items[i] is ComboBoxItem item
                    && (string)item.Tag == _aiProjectFilter)
                {
                    AiProjectBox.SelectedIndex = i;
                    break;
                }
            }
        }
        finally { _aiProjectUiGuard = false; }
    }

    private void AiProjectBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_aiProjectUiGuard) return;
        if (AiProjectBox.SelectedItem is not ComboBoxItem item) return;
        _aiProjectFilter = (string)item.Tag;
        var filtered = FilteredAiSessions();
        if (_aiCurrent == null || !filtered.Contains(_aiCurrent))
        {
            _aiCurrent = filtered.Count > 0 ? filtered[0] : null;
            RenderAiMessages();
        }
        RefreshAiSessionBoxFiltered();
    }

    private void AiProjects_Click(object sender, RoutedEventArgs e) => ShowAiProjectsManager();

    private void AiMoveSession_Click(object sender, RoutedEventArgs e) => ShowMoveAiSessionDialog();

    private void AiImage_Click(object sender, RoutedEventArgs e) => ShowAiImageDialog();

    // --- Dialog kelola proyek (CRUD) ---

    private void ShowAiProjectsManager()
    {
        var win = new Window
        {
            Title = "Proyek AI",
            Width = 460,
            Height = 420,
            Owner = this,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = AiBrush("MjrBackground"),
        };
        var root = new DockPanel { Margin = new Thickness(16) };
        var header = new TextBlock
        {
            Text = "Kelompokkan sesi chat per proyek. Menghapus proyek "
                + "tidak menghapus sesinya — sesi jadi tanpa proyek.",
            TextWrapping = TextWrapping.Wrap,
            Foreground = AiBrush("MjrMuted"),
            Margin = new Thickness(0, 0, 0, 10),
        };
        DockPanel.SetDock(header, Dock.Top);
        root.Children.Add(header);
        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Margin = new Thickness(0, 10, 0, 0),
        };
        DockPanel.SetDock(buttons, Dock.Bottom);
        var list = new ListBox();
        root.Children.Add(buttons);
        root.Children.Add(list);

        void Refresh()
        {
            list.Items.Clear();
            foreach (var p in _aiProjectStore.Projects)
            {
                list.Items.Add(new ListBoxItem
                {
                    Content = $"{p.Name} — {_aiProjectStore.SessionCount(p.Id, _aiSessions)} sesi",
                    Tag = p,
                });
            }
            if (list.Items.Count == 0)
            {
                list.Items.Add(new ListBoxItem
                {
                    Content = "Belum ada proyek.",
                    IsEnabled = false,
                });
            }
        }

        AiProject? Selected() =>
            list.SelectedItem is ListBoxItem { Tag: AiProject p } ? p : null;

        var newBtn = new Button { Content = "Proyek baru", Padding = new Thickness(14, 4, 14, 4) };
        newBtn.Click += (_, _) =>
        {
            var name = ShowAiTextPrompt("Proyek baru", "Nama proyek:", "");
            if (name == null) return;
            _aiProjectStore.CreateProject(name);
            Refresh();
            RefreshAiProjectBox();
        };
        var renameBtn = new Button
        {
            Content = "Ubah nama",
            Padding = new Thickness(14, 4, 14, 4),
            Margin = new Thickness(8, 0, 0, 0),
        };
        renameBtn.Click += (_, _) =>
        {
            var p = Selected();
            if (p == null) return;
            var name = ShowAiTextPrompt("Ubah nama proyek", "Nama proyek:", p.Name);
            if (name == null) return;
            _aiProjectStore.RenameProject(p.Id, name);
            Refresh();
            RefreshAiProjectBox();
        };
        var deleteBtn = new Button
        {
            Content = "Hapus",
            Padding = new Thickness(14, 4, 14, 4),
            Margin = new Thickness(8, 0, 0, 0),
        };
        deleteBtn.Click += (_, _) =>
        {
            var p = Selected();
            if (p == null) return;
            var count = _aiProjectStore.SessionCount(p.Id, _aiSessions);
            var answer = MessageBox.Show(
                $"Hapus proyek \"{p.Name}\"? {count} sesi di dalamnya jadi tanpa proyek (tidak ikut terhapus).",
                "Hapus proyek", MessageBoxButton.YesNo, MessageBoxImage.Warning);
            if (answer != MessageBoxResult.Yes) return;
            _aiProjectStore.DeleteProject(p.Id);
            if (_aiProjectFilter == p.Id) _aiProjectFilter = AiFilterAll;
            Refresh();
            RefreshAiProjectBox();
            RefreshAiSessionBoxFiltered();
        };
        buttons.Children.Add(newBtn);
        buttons.Children.Add(renameBtn);
        buttons.Children.Add(deleteBtn);
        Refresh();
        win.Content = root;
        win.ShowDialog();
    }

    // --- Dialog pindah sesi ke proyek ---

    private void ShowMoveAiSessionDialog()
    {
        if (_aiCurrent == null)
        {
            StatusText.Text = "Belum ada sesi aktif untuk dipindah.";
            return;
        }
        var session = _aiCurrent;
        var win = new Window
        {
            Title = "Pindah sesi ke proyek",
            Width = 420,
            Height = 380,
            Owner = this,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = AiBrush("MjrBackground"),
        };
        var root = new DockPanel { Margin = new Thickness(16) };
        var header = new TextBlock
        {
            Text = $"Sesi \"{session.Title}\" masuk proyek:",
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 10),
        };
        DockPanel.SetDock(header, Dock.Top);
        root.Children.Add(header);
        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Margin = new Thickness(0, 10, 0, 0),
        };
        DockPanel.SetDock(buttons, Dock.Bottom);
        var list = new ListBox();
        var currentId = _aiProjectStore.ProjectIdFor(session.Id);
        list.Items.Add(new ListBoxItem
        {
            Content = "Tanpa proyek" + (currentId == null ? "  ✓" : ""),
            Tag = AiFilterNone,
        });
        foreach (var p in _aiProjectStore.Projects)
        {
            list.Items.Add(new ListBoxItem
            {
                Content = p.Name + (currentId == p.Id ? "  ✓" : ""),
                Tag = p.Id,
            });
        }
        root.Children.Add(buttons);
        root.Children.Add(list);

        void Move()
        {
            if (list.SelectedItem is not ListBoxItem item) return;
            var target = (string)item.Tag;
            _aiProjectStore.SetSessionProject(
                session.Id, target == AiFilterNone ? null : target);
            RefreshAiProjectBox();
            RefreshAiSessionBoxFiltered();
            StatusText.Text = target == AiFilterNone
                ? "Sesi dipindah ke Tanpa proyek."
                : "Sesi dipindah ke proyek "
                    + (_aiProjectStore.Projects.FirstOrDefault(p => p.Id == target)?.Name ?? "")
                    + ".";
            win.Close();
        }

        list.MouseDoubleClick += (_, _) => Move();
        var moveBtn = new Button { Content = "Pindah", Padding = new Thickness(16, 4, 16, 4) };
        moveBtn.Click += (_, _) => Move();
        buttons.Children.Add(moveBtn);
        win.Content = root;
        win.ShowDialog();
    }

    // --- Dialog buat gambar ---

    private void ShowAiImageDialog()
    {
        _aiSettings = AiSettings.Load();
        var provider = _aiSettings.Provider;
        var win = new Window
        {
            Title = "Buat gambar",
            Width = 560,
            Height = 640,
            Owner = this,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = AiBrush("MjrBackground"),
        };
        var panel = new StackPanel { Margin = new Thickness(16) };

        panel.Children.Add(new TextBlock { Text = "Prompt:" });
        var promptBox = new TextBox
        {
            Margin = new Thickness(0, 4, 0, 10),
            MinHeight = 64,
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        };
        panel.Children.Add(promptBox);

        panel.Children.Add(new TextBlock { Text = "Model:" });
        var modelBox = new ComboBox
        {
            Margin = new Thickness(0, 4, 0, 10),
            IsEditable = true,
        };
        foreach (var m in AiImageClient.ImageModels)
            modelBox.Items.Add(new ComboBoxItem { Content = m.Name, Tag = m.Id });
        modelBox.SelectedIndex = 0;
        panel.Children.Add(modelBox);

        panel.Children.Add(new TextBlock { Text = "Ukuran:" });
        var sizeBox = new ComboBox { Margin = new Thickness(0, 4, 0, 10) };
        foreach (var s in AiImageClient.Sizes)
            sizeBox.Items.Add(s.Replace("x", " × "));
        sizeBox.SelectedIndex = 0;
        panel.Children.Add(sizeBox);

        var status = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            Foreground = AiBrush("MjrMuted"),
            Margin = new Thickness(0, 0, 0, 10),
        };
        if (!AiImageClient.IsSupported(_aiSettings))
        {
            status.Text = $"Provider {provider.DisplayName} tidak punya endpoint "
                + "/images/generations. Buat gambar hanya untuk provider bentuk "
                + "OpenAI (ChatGPT/Custom/Balitech/Meta API) — ganti di Pengaturan AI.";
        }
        else if (string.IsNullOrEmpty(_aiSettings.ApiKey))
        {
            status.Text = $"Kunci API {provider.DisplayName} belum diisi. "
                + "Isi dulu di tab AI → Pengaturan.";
        }
        else
        {
            status.Text = $"Memakai kunci + endpoint {provider.DisplayName} "
                + "yang sudah dikonfigurasi. Biaya mengikuti akun provider Anda.";
        }
        panel.Children.Add(status);

        var preview = new System.Windows.Controls.Image
        {
            MaxHeight = 300,
            Stretch = System.Windows.Media.Stretch.Uniform,
            Margin = new Thickness(0, 0, 0, 10),
        };
        panel.Children.Add(preview);

        var row = new StackPanel { Orientation = Orientation.Horizontal };
        var generateBtn = new Button
        {
            Content = "Buat gambar",
            Padding = new Thickness(16, 4, 16, 4),
            IsEnabled = AiImageClient.IsSupported(_aiSettings)
                && !string.IsNullOrEmpty(_aiSettings.ApiKey),
        };
        var saveBtn = new Button
        {
            Content = "Simpan ke Unduhan",
            Padding = new Thickness(16, 4, 16, 4),
            Margin = new Thickness(8, 0, 0, 0),
            IsEnabled = false,
        };
        row.Children.Add(generateBtn);
        row.Children.Add(saveBtn);
        panel.Children.Add(row);

        byte[]? imageBytes = null;
        var usedPrompt = "";

        generateBtn.Click += async (_, _) =>
        {
            var prompt = promptBox.Text.Trim();
            if (prompt.Length == 0)
            {
                status.Text = "Prompt gambar masih kosong.";
                return;
            }
            var model = modelBox.SelectedItem is ComboBoxItem { Tag: string id }
                && modelBox.Text == (string)((ComboBoxItem)modelBox.SelectedItem).Content
                    ? id
                    : modelBox.Text.Trim();
            var size = AiImageClient.Sizes[Math.Max(0, sizeBox.SelectedIndex)];
            generateBtn.IsEnabled = false;
            saveBtn.IsEnabled = false;
            status.Text = "Membuat gambar… (bisa sampai beberapa menit)";
            try
            {
                imageBytes = await AiImageClient.GenerateAsync(
                    _aiSettings, prompt, model, size);
                usedPrompt = prompt;
                preview.Source = LoadBitmap(imageBytes);
                saveBtn.IsEnabled = true;
                status.Text = "Gambar jadi. Simpan ke folder unduhan bila mau disimpan.";
            }
            catch (Exception ex)
            {
                imageBytes = null;
                preview.Source = null;
                status.Text = ex.Message;
            }
            finally
            {
                generateBtn.IsEnabled = true;
            }
        };

        saveBtn.Click += async (_, _) =>
        {
            if (imageBytes == null) return;
            try
            {
                var ext = DetectImageExtension(imageBytes);
                var name = "ai-gambar-"
                    + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ext;
                var path = Path.Combine(DownloadPaths.DownloadFolder, name);
                var n = 1;
                while (File.Exists(path))
                {
                    path = Path.Combine(DownloadPaths.DownloadFolder,
                        Path.GetFileNameWithoutExtension(name)
                        + " (" + (++n) + ")" + ext);
                }
                await File.WriteAllBytesAsync(path, imageBytes);
                status.Text = "Tersimpan: " + path;
                ShowToast("Gambar AI tersimpan", Path.GetFileName(path));
                // Jejak di sesi aktif seperti iOS (onImage): prompt +
                // nama berkas; byte gambar tidak ikut disimpan di sesi.
                if (_aiCurrent != null)
                {
                    _aiCurrent.Messages.Add(new AiMessage
                    {
                        Role = "assistant",
                        Content = "Gambar dibuat AI: " + usedPrompt,
                        AttachmentName = Path.GetFileName(path),
                    });
                    _aiCurrent.UpdatedAt = DateTime.Now;
                    RenderAiMessages();
                    await PersistAiAsync();
                }
            }
            catch (Exception ex)
            {
                status.Text = "Gagal menyimpan gambar: " + ex.Message;
            }
        };

        win.Content = new ScrollViewer { Content = panel };
        win.ShowDialog();
    }

    // --- Pembantu kecil ---

    private System.Windows.Media.Brush AiBrush(string key) =>
        TryFindResource(key) as System.Windows.Media.Brush
        ?? System.Windows.Media.Brushes.Transparent;

    private static BitmapImage LoadBitmap(byte[] bytes)
    {
        var bmp = new BitmapImage();
        using var ms = new MemoryStream(bytes);
        bmp.BeginInit();
        bmp.CacheOption = BitmapCacheOption.OnLoad;
        bmp.StreamSource = ms;
        bmp.EndInit();
        bmp.Freeze();
        return bmp;
    }

    private static string DetectImageExtension(byte[] bytes)
    {
        if (bytes.Length >= 8
            && bytes[0] == 0x89 && bytes[1] == 0x50 && bytes[2] == 0x4E && bytes[3] == 0x47)
            return ".png";
        if (bytes.Length >= 3 && bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF)
            return ".jpg";
        if (bytes.Length >= 12
            && bytes[0] == (byte)'R' && bytes[1] == (byte)'I'
            && bytes[2] == (byte)'F' && bytes[3] == (byte)'F'
            && bytes[8] == (byte)'W' && bytes[9] == (byte)'E')
            return ".webp";
        return ".png";
    }

    /// <summary>Prompt teks satu baris; null = batal/kosong.</summary>
    private string? ShowAiTextPrompt(string title, string label, string initial)
    {
        var win = new Window
        {
            Title = title,
            Width = 400,
            Height = 180,
            Owner = this,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = AiBrush("MjrBackground"),
        };
        var panel = new StackPanel { Margin = new Thickness(16) };
        panel.Children.Add(new TextBlock { Text = label });
        var box = new TextBox { Text = initial, Margin = new Thickness(0, 6, 0, 12) };
        panel.Children.Add(box);
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        var okBtn = new Button
        {
            Content = "Simpan",
            Padding = new Thickness(16, 4, 16, 4),
            IsDefault = true,
        };
        var cancelBtn = new Button
        {
            Content = "Batal",
            Padding = new Thickness(16, 4, 16, 4),
            Margin = new Thickness(8, 0, 0, 0),
            IsCancel = true,
        };
        row.Children.Add(okBtn);
        row.Children.Add(cancelBtn);
        panel.Children.Add(row);
        string? result = null;
        okBtn.Click += (_, _) =>
        {
            var text = box.Text.Trim();
            result = text.Length == 0 ? null : text;
            win.DialogResult = result != null;
            win.Close();
        };
        win.Content = panel;
        box.Focus();
        box.SelectAll();
        win.ShowDialog();
        return result;
    }
}
