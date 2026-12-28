using Gtk;
using Mjr.Core;
using IOPath = System.IO.Path;

namespace Mjr.Linux;

/// <summary>Local file organizer. Operations are scoped to the download folder; previews never execute files.</summary>
internal sealed class LinuxFileActions(Window owner, string root, System.Action refresh, System.Action<string> open)
{
    private void Error(Exception ex)
    {
        using var d = new MessageDialog(owner, DialogFlags.Modal, MessageType.Error, ButtonsType.Ok, ex.Message);
        d.Run(); d.Destroy();
    }
    private void Try(System.Action action)
    {
        try { action(); refresh(); }
        catch (Exception ex) { Error(ex); }
    }
    private async void TryAsync(System.Action action)
    {
        try
        {
            await Task.Run(action).ConfigureAwait(false);
            Application.Invoke((_, _) => refresh());
        }
        catch (Exception e) { Application.Invoke((_, _) => Error(e)); }
    }
    private static void Add(Box box, string label, System.Action act)
    {
        var b = new Button(label); b.Clicked += (_, _) => act(); box.PackStart(b, false, false, 2);
    }
    private string? Prompt(string title, string value = "")
    {
        using var d = new Dialog(title, owner, DialogFlags.Modal);
        var text = new Entry { Text = value };
        ((Box)d.ContentArea).PackStart(text, false, false, 8);
        d.AddButton("Batal", ResponseType.Cancel); d.AddButton("OK", ResponseType.Accept);
        d.ShowAll(); var result = d.Run() == (int)ResponseType.Accept ? text.Text : null; d.Destroy(); return result;
    }
    private bool Confirm(string text)
    {
        using var d = new MessageDialog(owner, DialogFlags.Modal, MessageType.Question, ButtonsType.YesNo, text);
        var yes = d.Run() == (int)ResponseType.Yes; d.Destroy(); return yes;
    }
    private void ListDialog<T>(string title, IEnumerable<T> list, Func<T,string> label, System.Action<T> action)
    {
        using var d = new Dialog(title, owner, DialogFlags.Modal);
        d.SetDefaultSize(560, 400);
        var scroll = new ScrolledWindow();
        var box = new Box(Orientation.Vertical, 4) { Margin = 10 };
        foreach (var item in list) Add(box, label(item), () => { d.Respond(ResponseType.Close); action(item); });
        if (box.Children.Length == 0) box.PackStart(new Label("Kosong."), false, false, 4);
        scroll.AddWithViewport(box);
        ((Box)d.ContentArea).PackStart(scroll, true, true, 4);
        d.AddButton("Tutup", ResponseType.Close); d.ShowAll(); d.Run(); d.Destroy();
    }

    public void NewFolder(string directory)
    {
        var name = Prompt("Nama folder");
        if (name != null) Try(() => { var path = DownloadFileOps.Child(root, directory, name); if (Directory.Exists(path) || File.Exists(path)) throw new IOException("Nama sudah digunakan."); Directory.CreateDirectory(path); });
    }

    public void Import(string directory)
    {
        using var chooser = new FileChooserDialog("Impor file", owner, FileChooserAction.Open,
            "Batal", ResponseType.Cancel, "Impor", ResponseType.Accept) { SelectMultiple = true };
        if (chooser.Run() == (int)ResponseType.Accept)
        {
            var selected = chooser.Filenames;
            chooser.Destroy();
            Try(() =>
            {
                foreach (var source in selected)
                {
                    var dest = DownloadFileOps.Child(root, directory, IOPath.GetFileName(source));
                    if (File.Exists(dest) || Directory.Exists(dest)) dest = RecentlyDeleted.UniqueSibling(dest);
                    File.Copy(source, dest);
                }
            });
        }
        else chooser.Destroy();
    }

    public void Favorites() => ListDialog("Favorit", FileFavorites.All().Where(p => DownloadFileOps.IsInside(root, p)),
        p => IOPath.GetRelativePath(root, p), open);

    public void TrashList() => ListDialog("Baru Dihapus", RecentlyDeleted.List().Where(i => DownloadFileOps.IsInside(root, i.OriginalPath)),
        i => i.DisplayName + " • " + i.DeletedAt.ToString("dd/MM HH:mm"), item =>
        {
            using var d = new Dialog(item.DisplayName, owner, DialogFlags.Modal);
            d.AddButton("Tutup", ResponseType.Cancel); d.AddButton("Pulihkan", ResponseType.Accept); d.AddButton("Hapus permanen", ResponseType.Reject);
            d.ShowAll(); var response = (ResponseType)d.Run(); d.Destroy();
            if (response == ResponseType.Accept) Try(() =>
            {
                DownloadFileOps.RequireInside(root, item.OriginalPath);
                var error = RecentlyDeleted.Restore(item);
                if (error != null) throw new IOException(error);
            });
            if (response == ResponseType.Reject && Confirm("Hapus permanen " + item.DisplayName + "?"))
                Try(() => { var error = RecentlyDeleted.DeletePermanent(item); if (error != null) throw new IOException(error); });
        });

    public async void Largest()
    {
        try
        {
            var list = await Task.Run(() => DownloadFileOps.WalkFiles(root).OrderByDescending(f => f.Length).Take(40).ToList()).ConfigureAwait(false);
            Application.Invoke((_, _) => ListDialog("File terbesar", list, f => DownloadEngine.FormatBytes(f.Length) + " • " + IOPath.GetRelativePath(root, f.FullName), f => open(f.FullName)));
        }
        catch (Exception ex) { Application.Invoke((_, _) => Error(ex)); }
    }

    public void Show(string path)
    {
        if (!DownloadFileOps.IsInside(root, path)) return;
        using var d = new Dialog(IOPath.GetFileName(path), owner, DialogFlags.Modal);
        var box = (Box)d.ContentArea;
        void Act(string text, System.Action action) => Add(box, text, () => { d.Respond(ResponseType.Close); action(); });
        Act("Ubah nama", () => { var name = Prompt("Nama baru", IOPath.GetFileName(path)); if (name != null) Try(() => DownloadFileOps.Rename(root, path, name)); });
        Act("Pindah ke folder…", () =>
        {
            using var chooser = new FileChooserDialog("Pilih folder tujuan", owner, FileChooserAction.SelectFolder, "Batal", ResponseType.Cancel, "Pindah", ResponseType.Accept);
            chooser.SetCurrentFolder(root);
            if (chooser.Run() == (int)ResponseType.Accept) { var dest = chooser.Filename; chooser.Destroy(); Try(() => DownloadFileOps.Move(root, path, dest)); }
            else chooser.Destroy();
        });
        Act("Duplikat", () => TryAsync(() => DownloadFileOps.Duplicate(root, path)));
        Act(FileFavorites.Contains(path) ? "Hapus favorit" : "Tambah favorit", () => Try(() => FileFavorites.Toggle(path)));
        if (File.Exists(path))
        {
            Act("Preview / editor", () => Preview(path));
            Act("Hex (64 KiB pertama)", () => Try(() =>
            {
                DownloadFileOps.RequireInside(root, path);
                using var input = File.OpenRead(path);
                var bytes = new byte[(int)Math.Min(input.Length, 65536L)];
                input.ReadExactly(bytes);
                ShowReadOnly("Hex — " + IOPath.GetFileName(path), string.Join("\n", HexDump.Format(bytes)));
            }));
            if (IOPath.GetExtension(path).Equals(".zip", StringComparison.OrdinalIgnoreCase))
                Act("Ekstrak ZIP ke folder baru", () => TryAsync(() => DownloadFileOps.ExtractZip(root, path)));
            if (IOPath.GetExtension(path).Equals(".plist", StringComparison.OrdinalIgnoreCase))
                Act("Plist (hanya baca)", () => ShowPlist(path));
            if (new[] { ".sqlite", ".sqlite3", ".db", ".db3" }.Contains(IOPath.GetExtension(path).ToLowerInvariant()))
                Act("SQLite (hanya baca)", () => ShowSqlite(path));
            Act("Info", () =>
            {
                var info = new FileInfo(path);
                using var details = new MessageDialog(owner, DialogFlags.Modal, MessageType.Info, ButtonsType.Ok, info.Name + "\n" + DownloadEngine.FormatBytes(info.Length) + "\n" + info.FullName);
                details.Run(); details.Destroy();
            });
            Act("Kompres ZIP", () => TryAsync(() =>
            {
                var dest = DownloadFileOps.Child(root, IOPath.GetDirectoryName(path)!, IOPath.GetFileNameWithoutExtension(path) + ".zip");
                if (File.Exists(dest) || Directory.Exists(dest)) dest = RecentlyDeleted.UniqueSibling(dest);
                try
                {
                    using var zip = System.IO.Compression.ZipFile.Open(dest, System.IO.Compression.ZipArchiveMode.Create);
                    System.IO.Compression.ZipFileExtensions.CreateEntryFromFile(zip, DownloadFileOps.RequireInside(root,path), IOPath.GetFileName(path));
                }
                catch { if (File.Exists(dest)) File.Delete(dest); throw; }
            }));
        }
        Act("Pindah ke Baru Dihapus", () => { if (Confirm("Pindah " + IOPath.GetFileName(path) + " ke Baru Dihapus?")) Try(() => DownloadFileOps.Trash(root, path)); });
        d.AddButton("Tutup", ResponseType.Close); d.ShowAll(); d.Run(); d.Destroy();
    }

    private void ShowPlist(string path)
    {
        Try(() =>
        {
            DownloadFileOps.RequireInside(root, path);
            if (new FileInfo(path).Length > 1024 * 1024) throw new IOException("Plist maksimum 1 MiB.");
            var value = PlistFile.Parse(File.ReadAllBytes(path), out var error) ?? throw new IOException(error ?? "Plist tidak valid.");
            var lines = new List<string>();
            void Render(PlistValue node, string name, int depth)
            {
                if (depth > 32 || lines.Count >= 5000) return;
                lines.Add(new string(' ', depth * 2) + name + ": " + node.TypeLabel + " — " + node.Display);
                if (node is PlistValue.Dict dict)
                    foreach (var (key, child) in dict.Items) Render(child, key, depth + 1);
                if (node is PlistValue.Array arr)
                    for (var i = 0; i < arr.Items.Count; i++) Render(arr.Items[i], "[" + i + "]", depth + 1);
            }
            Render(value, "Root", 0);
            ShowReadOnly("Plist — " + IOPath.GetFileName(path), string.Join("\n", lines));
        });
    }
    private void ShowSqlite(string path)
    {
        Try(() =>
        {
            DownloadFileOps.RequireInside(root, path);
            if (new FileInfo(path).Length > 16 * 1024 * 1024) throw new IOException("SQLite preview maksimum 16 MiB.");
            var data = File.ReadAllBytes(path);
            var info = SqliteFile.Parse(data, out var error) ?? throw new IOException(error ?? "SQLite tidak valid.");
            ListDialog("SQLite — tanpa WAL replay", info.Schema.Where(item => item.Type == "table"), item => item.Name, table =>
            {
                Try(() =>
                {
                    var columns = SqliteFile.ColumnNames(table.Sql);
                    var rows = SqliteFile.ReadRows(data, info.PageSize, table.RootPage, 100);
                    var text = string.Join(" | ", columns) + "\n"
                        + string.Join("\n", rows.Select(row => string.Join(" | ", row.Select(value =>
                            value is byte[] blob ? $"[BLOB {blob.Length} byte]" : (value?.ToString() ?? "NULL")))));
                    ShowReadOnly(table.Name + " — maks. 100 baris", text);
                });
            });
        });
    }

    private void ShowReadOnly(string title, string text)
    {
        using var d = new Dialog(title, owner, DialogFlags.Modal);
        d.SetDefaultSize(740, 530);
        var scroll = new ScrolledWindow();
        var view = new TextView { Editable = false, WrapMode = WrapMode.None };
        view.Buffer.Text = text;
        scroll.Add(view);
        ((Box)d.ContentArea).PackStart(scroll, true, true, 5);
        d.AddButton("Tutup", ResponseType.Close); d.ShowAll(); d.Run(); d.Destroy();
    }

    public async void Search(string directory)
    {
        var query = Prompt("Cari nama di subfolder");
        if (string.IsNullOrWhiteSpace(query)) return;
        try
        {
            var files = await Task.Run(() => DownloadFileOps.WalkFiles(directory)
                .Where(f => f.Name.Contains(query, StringComparison.OrdinalIgnoreCase)).Take(300).ToList()).ConfigureAwait(false);
            Application.Invoke((_, _) => ListDialog("Hasil pencarian", files,
                f => IOPath.GetRelativePath(root, f.FullName), f => open(f.FullName)));
        }
        catch (Exception e) { Application.Invoke((_, _) => Error(e)); }
    }

    private void Preview(string path)
    {
        Try(() =>
        {
            DownloadFileOps.RequireInside(root, path);
            using var d = new Dialog("Preview — " + IOPath.GetFileName(path), owner, DialogFlags.Modal);
            d.SetDefaultSize(740, 530);
            var scroll = new ScrolledWindow();
            var content = (Box)d.ContentArea;
            content.PackStart(scroll, true, true, 5);
            if (new[] { ".png", ".jpg", ".jpeg", ".bmp", ".webp" }.Contains(IOPath.GetExtension(path).ToLowerInvariant()))
            {
                using var image = new Gdk.Pixbuf(path, 1100, 800, true);
                scroll.AddWithViewport(new Gtk.Image(image));
                d.AddButton("Tutup", ResponseType.Close); d.ShowAll(); d.Run();
            }
            else
            {
                var original = DownloadFileOps.ReadText(root, path);
                var edit = new TextView { WrapMode = WrapMode.None };
                edit.Buffer.Text = original;
                scroll.Add(edit);
                d.AddButton("Tutup", ResponseType.Cancel); d.AddButton("Simpan", ResponseType.Accept);
                d.ShowAll();
                if (d.Run() == (int)ResponseType.Accept) DownloadFileOps.SaveText(root, path, original, edit.Buffer.Text);
            }
            d.Destroy();
        });
    }
}
