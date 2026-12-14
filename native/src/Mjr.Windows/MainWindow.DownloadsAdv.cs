using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Mjr.Core;

namespace Mjr.Windows;

/// <summary>
/// Unduhan lanjutan v0.8.9 (Agent G): opsi dari settings, segment
/// bar detail, retry dari awal, gabung audio dari detail, aksi
/// massal multi-select, matikan PC setelah selesai.
/// </summary>
public partial class MainWindow
{
    private readonly Dictionary<string, SegmentProgressModel> _segmentModels = new();
    private readonly ShutdownAfterPlanner _shutdownPlanner = new();
    private bool _shutdownCounting;

    private static DownloadOptions OptionsFromSettings(MjrSettings s) => new()
    {
        AutoResumeOnLaunch = s.DownloadAutoResume,
        StartPaused = s.DownloadStartPaused,
        FastMode = s.DownloadFastMode,
        MaxConcurrentFiles = s.DownloadMaxConcurrent,
        SpeedLimitKbps = s.DownloadSpeedLimitKbps,
        ShutdownAfterComplete = s.DownloadShutdownAfter,
    };

    /// <summary>Dipanggil sekali sesudah _downloads.Load().</summary>
    private void InitDownloadOptions(MjrSettings s)
    {
        _downloads.ApplyOptions(OptionsFromSettings(s));
        if (s.DownloadShutdownAfter)
            _shutdownPlanner.Arm(_downloads.Jobs.Select(j => j.Status));
        _downloads.SegmentBytes += (jobId, index, bytes) =>
        {
            lock (_segmentModels)
            {
                if (!_segmentModels.TryGetValue(jobId, out var model))
                {
                    var job = _downloads.Jobs.FirstOrDefault(j => j.Id == jobId);
                    if (job == null || job.Size <= 0) return;
                    model = SegmentProgressModel.Build(
                        job.Size, Math.Max(0, job.Received - bytes),
                        _downloads.Connections);
                    _segmentModels[jobId] = model;
                }
                model.AddBytes(index, bytes);
            }
        };
        if (s.DownloadAutoResume) _downloads.StartAll();
    }

    /// <summary>Segment bar untuk panel detail job berjalan.</summary>
    private UIElement? BuildSegmentBar(DownloadJob job)
    {
        if (job.Status != DownloadStatus.Downloading || job.Size <= 0)
            return null;
        SegmentProgressModel model;
        lock (_segmentModels)
        {
            if (!_segmentModels.TryGetValue(job.Id, out model!))
            {
                model = SegmentProgressModel.Build(
                    job.Size, job.Received, _downloads.Connections);
                _segmentModels[job.Id] = model;
            }
        }
        var stack = new StackPanel { Margin = new Thickness(0, 4, 0, 0) };
        stack.Children.Add(new TextBlock
        {
            Text = $"Segmen: {model.Segments.Count} koneksi",
            Foreground = System.Windows.Media.Brushes.Gray,
        });
        stack.Children.Add(new SegmentBarControl
        {
            Model = model,
            Height = 14,
            Margin = new Thickness(0, 2, 0, 0),
        });
        return stack;
    }

    private void RetryFromScratch(DownloadJob job)
    {
        foreach (var file in DownloadBatchOps.RetryFromScratchFiles(job))
        {
            try { if (File.Exists(file)) File.Delete(file); } catch { }
        }
        lock (_segmentModels) _segmentModels.Remove(job.Id);
        job.Received = 0;
        job.Error = null;
        job.Status = DownloadStatus.Paused;
        _downloads.Resume(job);
        StatusText.Text = "Mengunduh ulang dari awal: " + job.Title;
    }

    /// <summary>Gabung audio: pilih pasangan dari job Completed lain.</summary>
    private void MergeAudioFromDetail(DownloadJob job)
    {
        var partners = _downloads.Jobs
            .Where(j => DownloadBatchOps.MergePairFromDetail(job, j, File.Exists) != null)
            .ToList();
        if (partners.Count == 0)
        {
            StatusText.Text = "Tidak ada pasangan audio/video selesai untuk digabung.";
            return;
        }
        var dialog = new Window
        {
            Title = "Gabung audio",
            Width = 460,
            Height = 360,
            Owner = this,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
        };
        var list = new ListBox
        {
            ItemsSource = partners.Select(p => p.Title).ToList(),
            Margin = new Thickness(12),
        };
        var mergeBtn = new Button
        {
            Content = "Gabung",
            Margin = new Thickness(12, 0, 12, 12),
            Padding = new Thickness(16, 4, 16, 4),
            HorizontalAlignment = HorizontalAlignment.Right,
        };
        mergeBtn.Click += async (_, _) =>
        {
            if (list.SelectedIndex < 0) return;
            var pair = DownloadBatchOps.MergePairFromDetail(
                job, partners[list.SelectedIndex], File.Exists);
            if (pair == null) return;
            dialog.Close();
            var output = DownloadPaths.UniqueTargetPath(
                DownloadPaths.SanitizeName(pair.Value.Video.Title) + ".mp4");
            var (ok, error) = await MediaMerger.MergeAsync(
                pair.Value.Video.FilePath!, pair.Value.Audio.FilePath!, output);
            if (ok)
            {
                HistoryStore.Add(new HistoryItem(
                    pair.Value.Video.Title, pair.Value.Video.Url, output,
                    new FileInfo(output).Length, DateTime.Now,
                    pair.Value.Video.PlatformLabel));
                StatusText.Text = "Digabung: " + output;
                RefreshHistory();
            }
            else
            {
                StatusText.Text = "Gabung gagal: " + error;
            }
        };
        var root = new DockPanel();
        DockPanel.SetDock(mergeBtn, Dock.Bottom);
        root.Children.Add(mergeBtn);
        root.Children.Add(list);
        dialog.Content = root;
        dialog.ShowDialog();
    }

    /// <summary>Job terpilih di daftar (multi-select Extended).</summary>
    private List<DownloadJob> SelectedJobs()
    {
        var ids = DownloadsListView.SelectedItems
            .OfType<ListViewItem>()
            .Select(i => i.Tag as string)
            .Where(id => id != null)
            .ToHashSet();
        return _downloads.Jobs.Where(j => ids.Contains(j.Id)).ToList();
    }

    private void BatchDownload(BatchDownloadAction action)
    {
        var targets = DownloadBatchOps.Applicable(action, SelectedJobs());
        foreach (var job in targets)
        {
            switch (action)
            {
                case BatchDownloadAction.Pause: _downloads.Pause(job); break;
                case BatchDownloadAction.Resume: _downloads.Resume(job); break;
                case BatchDownloadAction.Cancel: _downloads.Cancel(job); break;
                case BatchDownloadAction.RetryFromScratch:
                    RetryFromScratch(job); break;
            }
        }
        StatusText.Text = targets.Count == 0
            ? "Tidak ada job terpilih yang cocok untuk aksi itu."
            : $"{targets.Count} job diproses.";
    }

    private void BatchPause_Click(object sender, RoutedEventArgs e) =>
        BatchDownload(BatchDownloadAction.Pause);

    private void BatchResume_Click(object sender, RoutedEventArgs e) =>
        BatchDownload(BatchDownloadAction.Resume);

    private void BatchCancel_Click(object sender, RoutedEventArgs e) =>
        BatchDownload(BatchDownloadAction.Cancel);

    /// <summary>Simpan + terapkan opsi unduhan dari Tools.</summary>
    private void ToolsDownloadOptions_Changed(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded) return;
        var s = MjrSettings.Load();
        s.DownloadAutoResume = ToolsDlAutoResume.IsChecked == true;
        s.DownloadStartPaused = ToolsDlStartPaused.IsChecked == true;
        s.DownloadFastMode = ToolsDlFastMode.IsChecked == true;
        s.DownloadShutdownAfter = ToolsDlShutdown.IsChecked == true;
        if (int.TryParse(ToolsDlMaxBox.Text, out var max))
            s.DownloadMaxConcurrent = Math.Clamp(max, 1, 10);
        if (long.TryParse(ToolsDlSpeedBox.Text, out var speed))
            s.DownloadSpeedLimitKbps = Math.Max(0, speed);
        s.Save();
        _downloads.ApplyOptions(OptionsFromSettings(s));
        if (s.DownloadShutdownAfter)
            _shutdownPlanner.Arm(_downloads.Jobs.Select(j => j.Status));
        else
            _shutdownPlanner.Disarm();
    }

    /// <summary>Cek planner shutdown tiap JobsChanged.</summary>
    private void CheckShutdownAfter()
    {
        var s = MjrSettings.Load();
        if (!_shutdownPlanner.ShouldShutdown(
                s.DownloadShutdownAfter,
                _downloads.Jobs.Select(j => j.Status).ToList()))
            return;
        if (_shutdownCounting) return;
        _shutdownCounting = true;
        _shutdownPlanner.Disarm();
        var seconds = 60;
        var dialog = new Window
        {
            Title = "Matikan PC",
            Width = 380,
            Height = 180,
            Owner = this,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
        };
        var label = new TextBlock
        {
            Margin = new Thickness(16),
            TextWrapping = TextWrapping.Wrap,
        };
        var cancelBtn = new Button
        {
            Content = "Batal",
            Margin = new Thickness(16, 0, 16, 16),
            Padding = new Thickness(16, 4, 16, 4),
            HorizontalAlignment = HorizontalAlignment.Right,
        };
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        void Update() => label.Text =
            $"Semua unduhan selesai. PC dimatikan dalam {seconds} detik.";
        Update();
        timer.Tick += (_, _) =>
        {
            seconds--;
            if (seconds <= 0)
            {
                timer.Stop();
                dialog.Close();
                Process.Start("shutdown", "/s /t 0");
                return;
            }
            Update();
        };
        cancelBtn.Click += (_, _) =>
        {
            timer.Stop();
            _shutdownCounting = false;
            dialog.Close();
            StatusText.Text = "Matikan PC dibatalkan.";
        };
        var root = new DockPanel();
        DockPanel.SetDock(cancelBtn, Dock.Bottom);
        root.Children.Add(cancelBtn);
        root.Children.Add(label);
        dialog.Content = root;
        timer.Start();
        dialog.Show();
    }
}
