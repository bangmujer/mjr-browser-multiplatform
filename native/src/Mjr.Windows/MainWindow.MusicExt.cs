using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Mjr.Core;

namespace Mjr.Windows;

/// <summary>
/// Ekstensi pemutar Musik &amp; Video: antrean putar, shuffle,
/// repeat off/all/one, artwork tertanam (ID3 APIC/FLAC/MP4 covr),
/// mini player bar lintas halaman, sleep timer.
/// Putar latar: MediaElement tetap di visual tree saat MusicPage
/// Collapsed (NavList_SelectionChanged hanya Visibility), jadi
/// audio memang lanjut saat pindah halaman — mini bar memberi
/// kontrolnya. Video tidak dirender saat halaman tersembunyi.
/// Titik tempel di file bersama: lihat INTEGRASI.md.
/// </summary>
public partial class MainWindow
{
    private readonly MusicQueue _musicQueue = new();
    private readonly SleepTimerPlan _sleepTimer = new();
    private DispatcherTimer? _sleepTick;
    private Border? _miniBar;
    private Image? _miniArtwork;
    private TextBlock? _miniTitle;
    private Button? _miniPlayBtn;
    private Image? _musicArtworkImage;
    private string _currentPageTag = "Browser";
    private double _volumeBeforeFade = 0.8;

    /// <summary>Panggil sekali dari konstruktor sesudah InitializeComponent.</summary>
    private void InitMusicExt()
    {
        BuildMiniPlayerBar();
        BuildArtworkOverlay();
    }

    // --- hook dari pemutar lama -----------------------------------

    /// <summary>Di akhir PlayMusicFile: sinkron antrean + artwork + mini bar.</summary>
    private void OnMusicStarted(string path)
    {
        if (!_musicQueue.Items.Contains(path))
            _musicQueue.SetQueue(_musicFiles, path);
        else if (_musicQueue.Current != path)
            _musicQueue.JumpTo(_musicQueue.Items.IndexOf(path));
        _ = LoadArtworkAsync(path);
        UpdateMiniPlayer();
    }

    /// <summary>Pengganti badan MusicPlayer_Ended.</summary>
    private void MusicEndedExt()
    {
        var next = _musicQueue.OnEnded();
        if (next == null)
        {
            _musicPlaying = false;
            MusicPlayBtn.Content = "\uE768";
            MusicNowPlaying.Text = "Antrean selesai.";
            UpdateMiniPlayer();
            return;
        }
        PlayMusicFile(next);
    }

    /// <summary>Pengganti badan MusicNext_Click.</summary>
    private void MusicNextExt()
    {
        if (_musicQueue.Items.Count == 0 && _musicFiles.Count > 0)
            _musicQueue.SetQueue(_musicFiles,
                _musicIndex >= 0 ? _musicFiles[_musicIndex] : null);
        var next = _musicQueue.Next();
        if (next != null) PlayMusicFile(next);
    }

    /// <summary>Pengganti badan MusicPrev_Click.</summary>
    private void MusicPrevExt()
    {
        if (_musicQueue.Items.Count == 0 && _musicFiles.Count > 0)
            _musicQueue.SetQueue(_musicFiles,
                _musicIndex >= 0 ? _musicFiles[_musicIndex] : null);
        var prev = _musicQueue.Previous();
        if (prev != null) PlayMusicFile(prev);
    }

    /// <summary>Di akhir NavList_SelectionChanged: catat halaman + mini bar.</summary>
    private void OnPageChangedMusic(string tag)
    {
        _currentPageTag = tag;
        UpdateMiniPlayer();
    }

    // --- shuffle / repeat / sleep ---------------------------------

    private void MusicShuffle_Click(object sender, RoutedEventArgs e)
    {
        _musicQueue.Shuffle = !_musicQueue.Shuffle;
        if (sender is Button b)
            b.Foreground = _musicQueue.Shuffle
                ? (Brush)FindResource("MjrAccent")
                : (Brush)FindResource("MjrForeground");
        StatusText.Text = _musicQueue.Shuffle
            ? "Shuffle nyala." : "Shuffle mati.";
    }

    private void MusicRepeat_Click(object sender, RoutedEventArgs e)
    {
        _musicQueue.Repeat = _musicQueue.Repeat switch
        {
            MusicRepeatMode.Off => MusicRepeatMode.All,
            MusicRepeatMode.All => MusicRepeatMode.One,
            _ => MusicRepeatMode.Off,
        };
        if (sender is Button b)
        {
            b.Content = _musicQueue.Repeat == MusicRepeatMode.One
                ? "\uE8ED" : "\uE8EE"; // RepeatOne / RepeatAll glyph
            b.Foreground = _musicQueue.Repeat == MusicRepeatMode.Off
                ? (Brush)FindResource("MjrForeground")
                : (Brush)FindResource("MjrAccent");
            b.ToolTip = _musicQueue.Repeat switch
            {
                MusicRepeatMode.All => "Ulang: semua",
                MusicRepeatMode.One => "Ulang: satu lagu",
                _ => "Ulang: mati",
            };
        }
        StatusText.Text = _musicQueue.Repeat switch
        {
            MusicRepeatMode.All => "Ulang semua lagu.",
            MusicRepeatMode.One => "Ulang satu lagu.",
            _ => "Ulang mati.",
        };
    }

    private void MusicSleep_Click(object sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu();
        foreach (var minutes in new[] { 15, 30, 45, 60 })
        {
            var m = minutes;
            var item = new MenuItem { Header = m + " menit" };
            item.Click += (_, _) => StartSleepTimer(m);
            menu.Items.Add(item);
        }
        menu.Items.Add(new Separator());
        var off = new MenuItem { Header = "Matikan sleep timer" };
        off.Click += (_, _) =>
        {
            _sleepTimer.Cancel();
            _sleepTick?.Stop();
            MusicPlayer.Volume = _volumeBeforeFade;
            StatusText.Text = "Sleep timer mati.";
        };
        menu.Items.Add(off);
        if (sender is Button b)
        {
            menu.PlacementTarget = b;
            menu.IsOpen = true;
        }
    }

    private void StartSleepTimer(int minutes)
    {
        _volumeBeforeFade = MusicVolume.Value;
        _sleepTimer.Start(minutes);
        _sleepTick ??= new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(1),
        };
        _sleepTick.Tick -= SleepTick;
        _sleepTick.Tick += SleepTick;
        _sleepTick.Start();
        StatusText.Text = $"Sleep timer {minutes} menit — musik dijeda sesudahnya.";
    }

    private void SleepTick(object? sender, EventArgs e)
    {
        if (_sleepTimer.Tick())
        {
            _sleepTick?.Stop();
            if (_musicPlaying)
            {
                MusicPlayer.Pause();
                _musicPlaying = false;
                MusicPlayBtn.Content = "\uE768";
            }
            MusicPlayer.Volume = _volumeBeforeFade;
            StatusText.Text = "Sleep timer habis — musik dijeda.";
            UpdateMiniPlayer();
            return;
        }
        if (_sleepTimer.Fading)
            MusicPlayer.Volume = _volumeBeforeFade * _sleepTimer.VolumeFactor;
    }

    // --- antrean ----------------------------------------------------

    /// <summary>Menu klik-kanan satu baris pustaka (dipasang RefreshMusicLibrary).</summary>
    private ContextMenu BuildMusicItemMenu(string path)
    {
        var menu = new ContextMenu();
        var play = new MenuItem { Header = "Putar" };
        play.Click += (_, _) =>
        {
            _musicQueue.SetQueue(_musicFiles, path);
            PlayMusicFile(path);
        };
        menu.Items.Add(play);
        var next = new MenuItem { Header = "Putar berikutnya" };
        next.Click += (_, _) =>
        {
            if (_musicQueue.Items.Count == 0)
                _musicQueue.SetQueue(_musicFiles,
                    _musicIndex >= 0 ? _musicFiles[_musicIndex] : null);
            _musicQueue.EnqueueNext(path);
            StatusText.Text = "Masuk antrean berikutnya: "
                + Path.GetFileName(path);
        };
        menu.Items.Add(next);
        var add = new MenuItem { Header = "Tambah ke antrean" };
        add.Click += (_, _) =>
        {
            if (_musicQueue.Items.Count == 0)
                _musicQueue.SetQueue(_musicFiles,
                    _musicIndex >= 0 ? _musicFiles[_musicIndex] : null);
            _musicQueue.Enqueue(path);
            StatusText.Text = "Ditambah ke antrean: "
                + Path.GetFileName(path);
        };
        menu.Items.Add(add);
        return menu;
    }

    private void MusicQueue_Click(object sender, RoutedEventArgs e)
    {
        if (_musicQueue.Items.Count == 0 && _musicFiles.Count > 0)
            _musicQueue.SetQueue(_musicFiles,
                _musicIndex >= 0 ? _musicFiles[_musicIndex] : null);
        var dialog = new Window
        {
            Title = "Antrean putar",
            Width = 480,
            Height = 520,
            Owner = this,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
        };
        dialog.SetResourceReference(Window.BackgroundProperty, "MjrBackground");
        var list = new ListBox { Margin = new Thickness(12) };
        void Refresh()
        {
            list.Items.Clear();
            for (var i = 0; i < _musicQueue.Items.Count; i++)
            {
                var label = (i == _musicQueue.Index ? "▶ " : "")
                    + Path.GetFileName(_musicQueue.Items[i]);
                list.Items.Add(new ListBoxItem
                {
                    Content = label,
                    Tag = i,
                    FontWeight = i == _musicQueue.Index
                        ? FontWeights.Bold : FontWeights.Normal,
                });
            }
        }
        Refresh();
        list.MouseDoubleClick += (_, _) =>
        {
            if (list.SelectedItem is ListBoxItem { Tag: int i }
                && _musicQueue.JumpTo(i) is { } path)
            {
                PlayMusicFile(path);
                Refresh();
            }
        };
        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Margin = new Thickness(12, 0, 12, 12),
        };
        var removeBtn = new Button
        {
            Content = "Hapus dari antrean",
            Padding = new Thickness(12, 4, 12, 4),
        };
        removeBtn.Click += (_, _) =>
        {
            if (list.SelectedItem is ListBoxItem { Tag: int i })
            {
                _musicQueue.RemoveAt(i);
                Refresh();
            }
        };
        buttons.Children.Add(removeBtn);
        var clearBtn = new Button
        {
            Content = "Kosongkan",
            Margin = new Thickness(8, 0, 0, 0),
            Padding = new Thickness(12, 4, 12, 4),
        };
        clearBtn.Click += (_, _) =>
        {
            _musicQueue.Clear();
            Refresh();
        };
        buttons.Children.Add(clearBtn);
        var root = new DockPanel();
        DockPanel.SetDock(buttons, Dock.Bottom);
        root.Children.Add(buttons);
        root.Children.Add(list);
        dialog.Content = root;
        dialog.ShowDialog();
    }

    // --- artwork ----------------------------------------------------

    private void BuildArtworkOverlay()
    {
        // Image menimpa MediaElement di Border yang sama; hanya
        // tampil untuk audio ber-artwork. Parent dicari dari
        // MusicPlayer supaya XAML tidak perlu diubah strukturnya.
        if (MusicPlayer.Parent is not Border border) return;
        var grid = new Grid();
        border.Child = null;
        grid.Children.Add(MusicPlayer);
        _musicArtworkImage = new Image
        {
            Stretch = Stretch.Uniform,
            Visibility = Visibility.Collapsed,
        };
        grid.Children.Add(_musicArtworkImage);
        border.Child = grid;
    }

    private async Task LoadArtworkAsync(string path)
    {
        var bytes = await Task.Run(() => EmbeddedArtwork.TryRead(path));
        var image = ToBitmap(bytes);
        if (_musicArtworkImage != null)
        {
            _musicArtworkImage.Source = image;
            _musicArtworkImage.Visibility = image == null
                ? Visibility.Collapsed : Visibility.Visible;
        }
        if (_miniArtwork != null)
            _miniArtwork.Source = image;
    }

    private static BitmapImage? ToBitmap(byte[]? bytes)
    {
        if (bytes == null || bytes.Length == 0) return null;
        try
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
        catch
        {
            return null;
        }
    }

    // --- mini player bar --------------------------------------------

    private void BuildMiniPlayerBar()
    {
        _miniArtwork = new Image
        {
            Width = 36,
            Height = 36,
            Stretch = Stretch.UniformToFill,
            Margin = new Thickness(0, 0, 10, 0),
        };
        _miniTitle = new TextBlock
        {
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
            MaxWidth = 420,
        };
        _miniTitle.SetResourceReference(
            TextBlock.ForegroundProperty, "MjrForeground");
        _miniPlayBtn = MiniButton("\uE768", "Putar atau jeda",
            (_, _) => MusicPlayPause_Click(this, new RoutedEventArgs()));
        var prevBtn = MiniButton("\uE892", "Sebelumnya",
            (_, _) => MusicPrevExt());
        var nextBtn = MiniButton("\uE893", "Berikutnya",
            (_, _) => MusicNextExt());
        var openBtn = MiniButton("\uE8A7", "Buka halaman Musik",
            (_, _) => ShowPage("Music"));
        var panel = new StackPanel { Orientation = Orientation.Horizontal };
        panel.Children.Add(_miniArtwork);
        panel.Children.Add(_miniTitle);
        panel.Children.Add(prevBtn);
        panel.Children.Add(_miniPlayBtn);
        panel.Children.Add(nextBtn);
        panel.Children.Add(openBtn);
        _miniBar = new Border
        {
            Child = panel,
            CornerRadius = new CornerRadius(14),
            Padding = new Thickness(12, 8, 12, 8),
            Margin = new Thickness(0, 0, 16, 16),
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Bottom,
            Visibility = Visibility.Collapsed,
        };
        _miniBar.SetResourceReference(Border.BackgroundProperty, "MjrCard");
        _miniBar.SetResourceReference(Border.BorderBrushProperty, "MjrBorder");
        _miniBar.BorderThickness = new Thickness(1);
        // Overlay di RootGrid (baris/kolom direntang penuh).
        Grid.SetRowSpan(_miniBar, Math.Max(1, RootGrid.RowDefinitions.Count));
        Grid.SetColumnSpan(_miniBar,
            Math.Max(1, RootGrid.ColumnDefinitions.Count));
        RootGrid.Children.Add(_miniBar);
    }

    private Button MiniButton(string glyph, string tooltip,
        RoutedEventHandler onClick)
    {
        var b = new Button
        {
            Content = glyph,
            ToolTip = tooltip,
            Margin = new Thickness(6, 0, 0, 0),
            Padding = new Thickness(8, 4, 8, 4),
            VerticalAlignment = VerticalAlignment.Center,
        };
        b.SetResourceReference(Button.FontFamilyProperty, "MjrIconFont");
        b.Click += onClick;
        return b;
    }

    /// <summary>
    /// Mini bar tampil bila ada lagu dimuat dan halaman aktif bukan
    /// Musik. Dipanggil sesudah play/pause/ganti halaman.
    /// </summary>
    private void UpdateMiniPlayer()
    {
        if (_miniBar == null) return;
        var hasTrack = MusicPlayer.Source != null;
        _miniBar.Visibility = hasTrack && _currentPageTag != "Music"
            ? Visibility.Visible : Visibility.Collapsed;
        if (_miniTitle != null)
            _miniTitle.Text = _musicQueue.Current == null
                ? MusicNowPlaying.Text
                : Path.GetFileName(_musicQueue.Current);
        if (_miniPlayBtn != null)
            _miniPlayBtn.Content = _musicPlaying ? "\uE769" : "\uE768";
    }
}
