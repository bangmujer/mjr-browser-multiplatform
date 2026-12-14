using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Mjr.Core;
using Microsoft.Win32;

namespace Mjr.Windows;

/// <summary>
/// Impor WebExtension dari .zip/.crx/folder (v0.8.9+).
/// Alur: pilih berkas/folder → manifest + izin ditampilkan untuk
/// konfirmasi → pasang ke folder ekstensi aplikasi → daftarkan ke
/// MjrSettings.UnpackedExtensionPaths. Aktif sesudah app dibuka lagi
/// (flag --load-extension; CefSharp 156 tidak punya LoadExtension).
/// Tanda tangan CRX tidak diverifikasi — sama seperti Load Unpacked,
/// user memasang berkas pilihannya sendiri; dinyatakan di dialog.
/// </summary>
public sealed class ExtensionImportWindow : Window
{
    private readonly StackPanel _list;
    private readonly TextBlock _status;
    private static string Root =>
        ExtensionImport.ExtensionsRoot(DownloadPaths.AppDataFolder);

    public ExtensionImportWindow()
    {
        Title = "Impor Ekstensi";
        Width = 580;
        Height = 540;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        SetResourceReference(BackgroundProperty, "MjrBackground");

        var root = new StackPanel { Margin = new Thickness(16) };
        var title = new TextBlock
        {
            Text = "Impor Ekstensi",
            FontSize = 20,
            FontWeight = FontWeights.Bold,
            Margin = new Thickness(0, 0, 0, 4),
        };
        title.SetResourceReference(TextBlock.ForegroundProperty, "MjrForeground");
        root.Children.Add(title);

        var note = new TextBlock
        {
            Text = "Pasang ekstensi Chrome dari berkas .zip, .crx, atau folder. "
                + "Izin yang diminta ekstensi ditampilkan sebelum dipasang. "
                + "Ekstensi baru aktif setelah aplikasi dibuka lagi.",
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 12),
        };
        note.SetResourceReference(TextBlock.ForegroundProperty, "MjrMuted");
        root.Children.Add(note);

        var btnRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Margin = new Thickness(0, 0, 0, 12),
        };
        var fileBtn = new Button
        {
            Content = "Impor berkas .zip / .crx…",
            Padding = new Thickness(14, 4, 14, 4),
            Margin = new Thickness(0, 0, 8, 0),
        };
        fileBtn.Click += (_, _) => ImportFile();
        var folderBtn = new Button
        {
            Content = "Impor folder…",
            Padding = new Thickness(14, 4, 14, 4),
        };
        folderBtn.Click += (_, _) => ImportFolder();
        btnRow.Children.Add(fileBtn);
        btnRow.Children.Add(folderBtn);
        root.Children.Add(btnRow);

        var listTitle = new TextBlock
        {
            Text = "Ekstensi hasil impor",
            FontWeight = FontWeights.Bold,
            Margin = new Thickness(0, 0, 0, 6),
        };
        listTitle.SetResourceReference(TextBlock.ForegroundProperty, "MjrForeground");
        root.Children.Add(listTitle);

        var scroll = new ScrollViewer
        {
            Height = 280,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        };
        _list = new StackPanel();
        scroll.Content = _list;
        root.Children.Add(scroll);

        _status = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 10, 0, 0),
        };
        _status.SetResourceReference(TextBlock.ForegroundProperty, "MjrForeground");
        root.Children.Add(_status);

        Content = root;
        RefreshList();
    }

    private void ImportFile()
    {
        var dlg = new OpenFileDialog
        {
            Title = "Pilih berkas ekstensi",
            Filter = "Ekstensi Chrome (*.zip;*.crx)|*.zip;*.crx|Semua berkas|*.*",
            CheckFileExists = true,
        };
        if (dlg.ShowDialog() != true || string.IsNullOrEmpty(dlg.FileName)) return;
        Prepare(() => ExtensionImport.InspectFile(dlg.FileName));
    }

    private void ImportFolder()
    {
        // Pola sama seperti Load Unpacked existing: pilih manifest.json.
        var dlg = new OpenFileDialog
        {
            Title = "Pilih manifest.json di folder ekstensi",
            Filter = "manifest.json|manifest.json",
            CheckFileExists = true,
        };
        if (dlg.ShowDialog() != true || string.IsNullOrEmpty(dlg.FileName)) return;
        var dir = Path.GetDirectoryName(dlg.FileName) ?? "";
        Prepare(() => ExtensionImport.InspectFolder(dir));
    }

    private void Prepare(Func<ExtensionImport.PreparedImport> inspect)
    {
        ExtensionImport.PreparedImport prepared;
        try { prepared = inspect(); }
        catch (Exception ex)
        {
            _status.Text = "Tidak bisa dibaca: " + ex.Message;
            return;
        }
        if (!ConfirmInstall(prepared)) return;
        try
        {
            var dest = ExtensionImport.Install(prepared, Root);
            var s = MjrSettings.Load();
            if (!s.UnpackedExtensionPaths.Contains(dest))
            {
                s.UnpackedExtensionPaths.Add(dest);
                s.Save();
            }
            _status.Text = $"“{prepared.Info.Name}” terpasang. "
                + "Buka lagi aplikasi supaya ekstensi aktif.";
        }
        catch (Exception ex)
        {
            _status.Text = "Gagal memasang: " + ex.Message;
        }
        RefreshList();
    }

    /// <summary>Dialog konfirmasi: nama, versi, dan semua izin.</summary>
    private bool ConfirmInstall(ExtensionImport.PreparedImport prepared)
    {
        var info = prepared.Info;
        var dialog = new Window
        {
            Title = "Pasang ekstensi?",
            Width = 480,
            Height = 460,
            Owner = this,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
        };
        dialog.SetResourceReference(BackgroundProperty, "MjrBackground");

        var col = new StackPanel { Margin = new Thickness(16) };
        void Add(string text, bool bold = false, bool muted = false, double top = 0)
        {
            var tb = new TextBlock
            {
                Text = text,
                TextWrapping = TextWrapping.Wrap,
                FontWeight = bold ? FontWeights.Bold : FontWeights.Normal,
                Margin = new Thickness(0, top, 0, 0),
            };
            tb.SetResourceReference(TextBlock.ForegroundProperty,
                muted ? "MjrMuted" : "MjrForeground");
            col.Children.Add(tb);
        }

        Add(info.Name, bold: true);
        Add($"Versi {info.Version} · Manifest V{info.ManifestVersion} · "
            + prepared.Kind switch
            {
                ExtensionImport.SourceKind.Crx => "berkas .crx",
                ExtensionImport.SourceKind.Zip => "berkas .zip",
                _ => "folder",
            }, muted: true, top: 2);
        if (info.Description.Length > 0) Add(info.Description, top: 8);

        Add("Izin yang diminta:", bold: true, top: 14);
        if (info.Permissions.Count == 0 && info.HostPermissions.Count == 0)
            Add("• Tidak ada izin khusus.", top: 4);
        foreach (var p in info.Permissions) Add("• " + p, top: 2);
        foreach (var h in info.HostPermissions) Add("• Akses situs: " + h, top: 2);
        if (info.OptionalPermissions.Count > 0)
        {
            Add("Izin opsional (diminta nanti saat dipakai):", bold: true, top: 10);
            foreach (var p in info.OptionalPermissions) Add("• " + p, top: 2);
        }
        foreach (var w in info.Warnings) Add("⚠ " + w, muted: true, top: 8);
        if (prepared.Kind == ExtensionImport.SourceKind.Crx)
            Add("Tanda tangan CRX tidak diverifikasi — pasang hanya berkas "
                + "dari sumber yang kamu percaya.", muted: true, top: 8);
        Add("Ekstensi aktif setelah aplikasi dibuka lagi.", muted: true, top: 8);

        var scroll = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = col,
        };
        var btnRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(16, 8, 16, 16),
        };
        var cancelBtn = new Button
        {
            Content = "Batal",
            Padding = new Thickness(16, 4, 16, 4),
            Margin = new Thickness(0, 0, 8, 0),
            IsCancel = true,
        };
        var installBtn = new Button
        {
            Content = "Pasang",
            Padding = new Thickness(16, 4, 16, 4),
            IsDefault = true,
        };
        installBtn.Click += (_, _) => dialog.DialogResult = true;
        btnRow.Children.Add(cancelBtn);
        btnRow.Children.Add(installBtn);

        var rootPanel = new DockPanel();
        DockPanel.SetDock(btnRow, Dock.Bottom);
        rootPanel.Children.Add(btnRow);
        rootPanel.Children.Add(scroll);
        dialog.Content = rootPanel;
        return dialog.ShowDialog() == true;
    }

    private void RefreshList()
    {
        _list.Children.Clear();
        var imported = ExtensionImport.ListImported(Root);
        var registered = MjrSettings.Load().UnpackedExtensionPaths
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (imported.Count == 0)
        {
            var empty = new TextBlock { Text = "Belum ada ekstensi hasil impor." };
            empty.SetResourceReference(TextBlock.ForegroundProperty, "MjrMuted");
            _list.Children.Add(empty);
            return;
        }
        foreach (var ext in imported)
        {
            var card = new Border
            {
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(10),
                Margin = new Thickness(0, 0, 0, 6),
            };
            card.SetResourceReference(Border.BackgroundProperty, "MjrCard");
            card.SetResourceReference(Border.BorderBrushProperty, "MjrBorder");
            var col = new StackPanel();
            var name = new TextBlock { Text = ext.Name, FontWeight = FontWeights.Bold };
            name.SetResourceReference(TextBlock.ForegroundProperty, "MjrForeground");
            col.Children.Add(name);
            var meta = new TextBlock
            {
                Text = $"v{ext.Version} · Manifest V{ext.ManifestVersion} · "
                    + (registered.Contains(ext.Path)
                        ? "terdaftar (aktif sesudah restart)"
                        : "tidak terdaftar"),
            };
            meta.SetResourceReference(TextBlock.ForegroundProperty, "MjrMuted");
            col.Children.Add(meta);
            var removeBtn = new Button
            {
                Content = "Hapus",
                Padding = new Thickness(10, 2, 10, 2),
                Margin = new Thickness(0, 6, 0, 0),
                HorizontalAlignment = HorizontalAlignment.Left,
            };
            var captured = ext;
            removeBtn.Click += (_, _) => Remove(captured);
            col.Children.Add(removeBtn);
            card.Child = col;
            _list.Children.Add(card);
        }
    }

    private void Remove(ExtensionImport.ImportedExtension ext)
    {
        var s = MjrSettings.Load();
        s.UnpackedExtensionPaths.RemoveAll(p =>
            string.Equals(p, ext.Path, StringComparison.OrdinalIgnoreCase));
        s.Save();
        var removed = ExtensionImport.RemoveImported(Root, ext.Path);
        _status.Text = removed
            ? $"“{ext.Name}” dihapus — berlaku penuh setelah aplikasi dibuka lagi."
            : "Folder ekstensi tidak ditemukan; pendaftaran tetap dicabut.";
        RefreshList();
    }
}
