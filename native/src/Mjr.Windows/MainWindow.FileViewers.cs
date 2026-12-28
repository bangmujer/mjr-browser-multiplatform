using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using Mjr.Core;

namespace Mjr.Windows;

/// <summary>
/// Ekstensi File Saya: penampil plist/hex/SQLite/CSV, favorit,
/// Baru Dihapus, pindah berkas. Dipanggil dari baris File Saya
/// (tombol Lihat/Favorit/Pindah) dan toolbar (Favorit/Baru Dihapus).
/// </summary>
public partial class MainWindow
{
    private Window ViewerWindow(string title, double width = 820, double height = 600) =>
        new()
        {
            Title = title,
            Width = width,
            Height = height,
            Owner = this,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = (System.Windows.Media.Brush)FindResource("MjrBackground"),
        };

    /// <summary>Tombol "Lihat" cerdas per ekstensi; null bila tak dikenal.</summary>
    private Button? MakeViewerButton(string path)
    {
        var ext = Path.GetExtension(path).TrimStart('.').ToLowerInvariant();
        Action? open = ext switch
        {
            "plist" => () => ShowPlistViewer(path),
            "db" or "sqlite" or "sqlite3" => () => ShowSqliteViewer(path),
            "csv" or "tsv" => () => ShowCsvViewer(path),
            _ => null,
        };
        return open == null ? null : MakeJobButton("Lihat", open);
    }

    private void ShowPlistViewer(string path)
    {
        byte[] bytes;
        try { bytes = File.ReadAllBytes(path); }
        catch (Exception ex)
        {
            StatusText.Text = "Tidak bisa membaca berkas: " + ex.Message;
            return;
        }
        var value = PlistFile.Parse(bytes, out var error);
        if (value == null)
        {
            StatusText.Text = "Plist tidak bisa dibaca: " + error;
            return;
        }
        var win = ViewerWindow("Plist — " + Path.GetFileName(path)
            + (PlistFile.IsBinary(bytes) ? " (biner)" : " (XML)"));
        var tree = new TreeView { Margin = new Thickness(12) };
        tree.Items.Add(PlistNode(Path.GetFileName(path), value));
        win.Content = tree;
        win.ShowDialog();
    }

    private static TreeViewItem PlistNode(string key, PlistValue value)
    {
        var node = new TreeViewItem
        {
            Header = key + "  ·  " + value.TypeLabel + "  ·  " + value.Display,
            IsExpanded = true,
        };
        switch (value)
        {
            case PlistValue.Dict dict:
                foreach (var (k, v) in dict.Items)
                    node.Items.Add(PlistNode(k, v));
                break;
            case PlistValue.Array array:
                for (var i = 0; i < array.Items.Count; i++)
                    node.Items.Add(PlistNode("Item " + i, array.Items[i]));
                break;
        }
        return node;
    }

    private void ShowHexViewer(string path)
    {
        byte[] bytes;
        try { bytes = File.ReadAllBytes(path); }
        catch (Exception ex)
        {
            StatusText.Text = "Tidak bisa membaca berkas: " + ex.Message;
            return;
        }
        const int pageSize = 4096;
        var page = 0;
        var pages = Math.Max(1, (bytes.Length + pageSize - 1) / pageSize);
        var win = ViewerWindow("Hex — " + Path.GetFileName(path));
        var root = new DockPanel { Margin = new Thickness(12) };
        var bar = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Margin = new Thickness(0, 0, 0, 8),
        };
        DockPanel.SetDock(bar, Dock.Top);
        var label = new TextBlock { VerticalAlignment = VerticalAlignment.Center };
        var prev = new Button { Content = "‹", Padding = new Thickness(10, 2, 10, 2) };
        var next = new Button
        {
            Content = "›",
            Padding = new Thickness(10, 2, 10, 2),
            Margin = new Thickness(4, 0, 0, 0),
        };
        var findBox = new TextBox
        {
            Width = 220,
            Margin = new Thickness(16, 0, 0, 0),
            ToolTip = "Cari teks / hex (mis. DEADBEEF)",
        };
        var findBtn = new Button
        {
            Content = "Cari",
            Margin = new Thickness(4, 0, 0, 0),
            Padding = new Thickness(12, 2, 12, 2),
        };
        var view = new TextBox
        {
            IsReadOnly = true,
            FontFamily = new System.Windows.Media.FontFamily("Consolas, Cascadia Mono, monospace"),
            FontSize = 12,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            TextWrapping = TextWrapping.NoWrap,
        };
        void Render()
        {
            var start = page * pageSize;
            var chunk = bytes.AsSpan(start, Math.Min(pageSize, bytes.Length - start)).ToArray();
            view.Text = string.Join("\n", HexDump.Format(chunk, start));
            label.Text = $"Halaman {page + 1}/{pages} • {DownloadEngine.FormatBytes(bytes.Length)}";
            prev.IsEnabled = page > 0;
            next.IsEnabled = page < pages - 1;
        }
        prev.Click += (_, _) => { if (page > 0) { page--; Render(); } };
        next.Click += (_, _) => { if (page < pages - 1) { page++; Render(); } };
        findBtn.Click += (_, _) =>
        {
            var at = HexDump.Find(bytes, findBox.Text, (long)page * pageSize + 1);
            if (at < 0) at = HexDump.Find(bytes, findBox.Text);
            if (at < 0)
            {
                StatusText.Text = "Tidak ditemukan: " + findBox.Text;
                return;
            }
            page = (int)(at / pageSize);
            Render();
            StatusText.Text = "Ditemukan di offset 0x" + at.ToString("X") + ".";
        };
        bar.Children.Add(prev);
        bar.Children.Add(next);
        bar.Children.Add(label);
        label.Margin = new Thickness(12, 0, 0, 0);
        bar.Children.Add(findBox);
        bar.Children.Add(findBtn);
        root.Children.Add(bar);
        root.Children.Add(view);
        win.Content = root;
        Render();
        win.ShowDialog();
    }

    private void ShowSqliteViewer(string path)
    {
        byte[] bytes;
        try { bytes = File.ReadAllBytes(path); }
        catch (Exception ex)
        {
            StatusText.Text = "Tidak bisa membaca berkas: " + ex.Message;
            return;
        }
        var info = SqliteFile.Parse(bytes, out var error);
        if (info == null)
        {
            StatusText.Text = "SQLite tidak bisa dibaca: " + error;
            return;
        }
        var win = ViewerWindow("SQLite — " + Path.GetFileName(path), 900, 620);
        var root = new DockPanel { Margin = new Thickness(12) };
        var tables = info.Schema.Where(s => s.Type == "table").ToList();
        var header = new TextBlock
        {
            Text = $"Halaman {info.PageSize} byte • {info.PageCount} halaman • "
                + $"{tables.Count} tabel. Hanya-baca; berkas -wal yang belum "
                + "checkpoint tidak ikut terbaca.",
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 8),
        };
        DockPanel.SetDock(header, Dock.Top);
        var split = new Grid();
        split.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(240) });
        split.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var list = new ListBox { Margin = new Thickness(0, 0, 8, 0) };
        foreach (var entry in info.Schema)
            list.Items.Add(entry.Type + ": " + entry.Name);
        Grid.SetColumn(list, 0);
        var grid = new DataGrid
        {
            IsReadOnly = true,
            AutoGenerateColumns = false,
            CanUserAddRows = false,
        };
        Grid.SetColumn(grid, 1);
        list.SelectionChanged += (_, _) =>
        {
            if (list.SelectedIndex < 0) return;
            var entry = info.Schema[list.SelectedIndex];
            grid.Columns.Clear();
            grid.ItemsSource = null;
            if (entry.Type != "table")
            {
                StatusText.Text = entry.Sql ?? entry.Name;
                return;
            }
            var columns = SqliteFile.ColumnNames(entry.Sql);
            var rows = SqliteFile.ReadRows(bytes, info.PageSize, entry.RootPage);
            var width = Math.Max(columns.Count,
                rows.Count > 0 ? rows.Max(r => r.Count) : 0);
            for (var i = 0; i < width; i++)
            {
                var index = i;
                grid.Columns.Add(new DataGridTextColumn
                {
                    Header = i < columns.Count ? columns[i] : "kolom " + (i + 1),
                    Binding = new System.Windows.Data.Binding("[" + index + "]"),
                });
            }
            grid.ItemsSource = rows
                .Select(r => r.Select(CellText).ToList())
                .ToList();
            StatusText.Text = entry.Name + ": " + rows.Count + " baris ditampilkan"
                + (rows.Count >= 500 ? " (maks 500)" : "") + ".";
        };
        split.Children.Add(list);
        split.Children.Add(grid);
        root.Children.Add(header);
        root.Children.Add(split);
        win.Content = root;
        if (list.Items.Count > 0) list.SelectedIndex = 0;
        win.ShowDialog();
    }

    private static string CellText(object? value) => value switch
    {
        null => "NULL",
        byte[] blob => "<blob " + blob.Length + " byte>",
        double d => d.ToString("R", System.Globalization.CultureInfo.InvariantCulture),
        _ => value.ToString() ?? "",
    };

    private void ShowCsvViewer(string path)
    {
        string text;
        try { text = File.ReadAllText(path); }
        catch (Exception ex)
        {
            StatusText.Text = "Tidak bisa membaca berkas: " + ex.Message;
            return;
        }
        var table = CsvFile.Parse(text);
        var win = ViewerWindow("CSV — " + Path.GetFileName(path), 900, 600);
        var grid = new DataGrid
        {
            IsReadOnly = true,
            AutoGenerateColumns = false,
            CanUserAddRows = false,
            Margin = new Thickness(12),
        };
        var width = Math.Max(table.Headers.Count,
            table.Rows.Count > 0 ? table.Rows.Max(r => r.Count) : 0);
        for (var i = 0; i < width; i++)
        {
            grid.Columns.Add(new DataGridTextColumn
            {
                Header = i < table.Headers.Count && table.Headers[i].Length > 0
                    ? table.Headers[i] : "kolom " + (i + 1),
                Binding = new System.Windows.Data.Binding("[" + i + "]"),
            });
        }
        grid.ItemsSource = table.Rows;
        win.Content = grid;
        StatusText.Text = table.Rows.Count + " baris, pemisah '"
            + (table.Delimiter == '\t' ? "tab" : table.Delimiter.ToString()) + "'.";
        win.ShowDialog();
    }

    /// <summary>Dialog "Buka sebagai…": plist/hex/SQLite/CSV untuk berkas apa pun.</summary>
    private void ShowOpenAsDialog(string path)
    {
        var win = ViewerWindow("Buka sebagai — " + Path.GetFileName(path), 360, 300);
        var stack = new StackPanel { Margin = new Thickness(16) };
        void Add(string label, Action open)
        {
            var btn = new Button
            {
                Content = label,
                Margin = new Thickness(0, 0, 0, 8),
                Padding = new Thickness(12, 6, 12, 6),
            };
            btn.Click += (_, _) => { win.Close(); open(); };
            stack.Children.Add(btn);
        }
        Add("Plist", () => ShowPlistViewer(path));
        Add("Hex", () => ShowHexViewer(path));
        Add("SQLite", () => ShowSqliteViewer(path));
        Add("CSV", () => ShowCsvViewer(path));
        Add("Editor teks", () => ShowTextEditor(path));
        win.Content = stack;
        win.ShowDialog();
    }

    private void ToggleFavorite(string path)
    {
        var now = FileFavorites.Toggle(path);
        StatusText.Text = now
            ? Path.GetFileName(path) + " ditambah ke Favorit."
            : Path.GetFileName(path) + " dihapus dari Favorit.";
        RefreshMyFiles();
    }

    private void RenameDownloadFile(string path)
    {
        var win = ViewerWindow("Ubah nama", 460, 165);
        var panel = new StackPanel { Margin = new Thickness(14) };
        var field = new TextBox { Text = Path.GetFileName(path) };
        panel.Children.Add(field);
        panel.Children.Add(MakeJobButton("Simpan", () =>
        {
            try { DownloadFileOps.Rename(DownloadPaths.DownloadFolder, path, field.Text); win.Close(); RefreshMyFiles(); }
            catch (Exception ex) { MessageBox.Show(ex.Message, "Ubah nama", MessageBoxButton.OK, MessageBoxImage.Warning); }
        }));
        win.Content = panel;
        win.ShowDialog();
    }

    private void MyFilesFavorites_Click(object sender, RoutedEventArgs e)
    {
        var favorites = FileFavorites.All().Where(p => DownloadFileOps.IsInside(DownloadPaths.DownloadFolder, p)).ToList();
        var win = ViewerWindow("Favorit", 640, 480);
        var list = new StackPanel { Margin = new Thickness(12) };
        if (favorites.Count == 0)
        {
            list.Children.Add(new TextBlock
            {
                Text = "Belum ada favorit. Pakai tombol Favorit di baris berkas.",
                Foreground = System.Windows.Media.Brushes.Gray,
            });
        }
        foreach (var fav in favorites)
        {
            var path = fav;
            var row = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Margin = new Thickness(0, 0, 0, 4),
            };
            row.Children.Add(new TextBlock
            {
                Text = "★ " + Path.GetFileName(path),
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
                MaxWidth = 380,
            });
            if (Directory.Exists(path))
            {
                row.Children.Add(MakeJobButton("Buka", () =>
                {
                    _myFilesDir = path;
                    win.Close();
                    RefreshMyFiles();
                }));
            }
            else
            {
                row.Children.Add(MakeJobButton("Buka", () => OpenPath(path)));
                if (MakeViewerButton(path) is { } viewer)
                    row.Children.Add(viewer);
            }
            row.Children.Add(MakeJobButton("Hapus favorit", () =>
            {
                FileFavorites.Toggle(path);
                win.Close();
                RefreshMyFiles();
            }));
            list.Children.Add(row);
        }
        win.Content = new ScrollViewer { Content = list };
        win.ShowDialog();
    }

    private void MyFilesTrash_Click(object sender, RoutedEventArgs e)
    {
        var win = ViewerWindow("Baru Dihapus", 680, 520);
        var root = new DockPanel { Margin = new Thickness(12) };
        var bar = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Margin = new Thickness(0, 8, 0, 0),
        };
        DockPanel.SetDock(bar, Dock.Bottom);
        var list = new StackPanel();
        void Render()
        {
            list.Children.Clear();
            var items = RecentlyDeleted.List().Where(i => DownloadFileOps.IsInside(DownloadPaths.DownloadFolder, i.OriginalPath)).ToList();
            if (items.Count == 0)
            {
                list.Children.Add(new TextBlock
                {
                    Text = "Tidak ada berkas yang baru dihapus.",
                    Foreground = System.Windows.Media.Brushes.Gray,
                });
                return;
            }
            foreach (var item in items)
            {
                var captured = item;
                var row = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Margin = new Thickness(0, 0, 0, 4),
                };
                row.Children.Add(new TextBlock
                {
                    Text = (item.IsDirectory ? "[Folder] " : "") + item.DisplayName
                        + " • dihapus " + item.DeletedAt.ToString("dd MMM yyyy HH:mm")
                        + " • dari " + item.OriginalPath,
                    VerticalAlignment = VerticalAlignment.Center,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    MaxWidth = 400,
                });
                row.Children.Add(MakeJobButton("Pulihkan", () =>
                {
                    if (!DownloadFileOps.IsInside(DownloadPaths.DownloadFolder, captured.OriginalPath)) { StatusText.Text = "Path asal tidak aman."; return; }
                    var err = RecentlyDeleted.Restore(captured);
                    StatusText.Text = err ?? captured.DisplayName + " dipulihkan.";
                    Render();
                    RefreshMyFiles();
                }));
                row.Children.Add(MakeJobButton("Hapus permanen", () =>
                {
                    var confirm = MessageBox.Show(
                        "Hapus permanen " + captured.DisplayName + "? Tidak bisa dibatalkan.",
                        "Hapus permanen", MessageBoxButton.YesNo, MessageBoxImage.Warning);
                    if (confirm != MessageBoxResult.Yes) return;
                    var err = RecentlyDeleted.DeletePermanent(captured);
                    StatusText.Text = err ?? captured.DisplayName + " dihapus permanen.";
                    Render();
                }));
                list.Children.Add(row);
            }
        }
        var emptyBtn = new Button
        {
            Content = "Kosongkan",
            Padding = new Thickness(12, 4, 12, 4),
        };
        emptyBtn.Click += (_, _) =>
        {
            var confirm = MessageBox.Show(
                "Hapus permanen semua isi Baru Dihapus?",
                "Kosongkan", MessageBoxButton.YesNo, MessageBoxImage.Warning);
            if (confirm != MessageBoxResult.Yes) return;
            RecentlyDeleted.Empty();
            Render();
        };
        bar.Children.Add(emptyBtn);
        root.Children.Add(bar);
        root.Children.Add(new ScrollViewer { Content = list });
        win.Content = root;
        Render();
        win.ShowDialog();
    }

    /// <summary>Pindah berkas/folder: pilih folder tujuan di folder unduhan.</summary>
    private void MoveMyFile(FileSystemInfo item)
    {
        var root = DownloadPaths.DownloadFolder;
        var folders = new List<string> { root };
        try
        {
            var pending = new Stack<string>();
            pending.Push(root);
            while (pending.TryPop(out var parent))
            {
                foreach (var child in Directory.GetDirectories(parent))
                {
                    if (!DownloadFileOps.IsInside(root, child)) continue;
                    folders.Add(child); pending.Push(child);
                }
            }
        }
        catch
        {
        }
        var win = ViewerWindow("Pindah — " + item.Name, 520, 460);
        var dock = new DockPanel { Margin = new Thickness(12) };
        var list = new ListBox();
        foreach (var folder in folders)
        {
            list.Items.Add(folder == root
                ? "Folder unduhan"
                : Path.GetRelativePath(root, folder).Replace(
                    Path.DirectorySeparatorChar, '/'));
        }
        var moveBtn = new Button
        {
            Content = "Pindah ke sini",
            Margin = new Thickness(0, 8, 0, 0),
            Padding = new Thickness(16, 4, 16, 4),
            HorizontalAlignment = HorizontalAlignment.Right,
        };
        DockPanel.SetDock(moveBtn, Dock.Bottom);
        moveBtn.Click += (_, _) =>
        {
            if (list.SelectedIndex < 0) return;
            try { DownloadFileOps.Move(root, item.FullName, folders[list.SelectedIndex]); }
            catch (Exception ex) { StatusText.Text = "Gagal memindah: " + ex.Message; return; }
            StatusText.Text = item.Name + " dipindah.";
            win.Close();
            RefreshMyFiles();
        };
        dock.Children.Add(moveBtn);
        dock.Children.Add(list);
        win.Content = dock;
        win.ShowDialog();
    }
}
