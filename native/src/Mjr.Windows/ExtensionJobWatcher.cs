using System.IO;
using System.Text.Json;
using Mjr.Core;

namespace Mjr.Windows;

/// <summary>
/// Penonton folder antrean job ekstensi (bagian 3b, file BARU, aditif):
/// FileSystemWatcher pada folder antrean
/// (%LocalAppData%\MJR Browser\extension-jobs\, lihat
/// <see cref="ExtensionJobPaths"/>) + drain saat startup untuk file job
/// yang tertunda. Tiap file *.json diparse lalu diteruskan ke
/// <see cref="ExtensionIntake"/>; job yang gagal diparse/divalidasi
/// DIPINDAH ke subfolder <c>failed</c>; job yang berhasil
/// DIPINDAH ke subfolder <c>done</c> (file job tetap bisa diaudit).
/// PENGECUALIAN (keputusan user 2026-12-13): file job yang membawa
/// cookie TIDAK dipindah — ia DIHAPUS sesudah diproses (berhasil
/// maupun ditolak) supaya cookie login tidak tinggal di disk.
/// Kegagalan watcher tidak pernah menggagalkan startup: MainWindow
/// membungkus Start() dengan try/catch, dan semua handler menelan
/// exception.
/// Log hanya berisi nama file + hasil (MjrDebug, aktif bila MJR_DEBUG=1);
/// URL dicatat tanpa query, cookie/header/post body TIDAK PERNAH dicatat.
/// </summary>
public sealed class ExtensionJobWatcher : IDisposable
{
    private readonly DownloadManager _downloads;
    private readonly Action<string>? _onStatus;
    private readonly HashSet<string> _inProgress = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _lock = new();
    private FileSystemWatcher? _watcher;
    private bool _stopped;

    public ExtensionJobWatcher(DownloadManager downloads, Action<string>? onStatus = null)
    {
        _downloads = downloads;
        _onStatus = onStatus;
    }

    /// <summary>Folder antrean yang dipantau (dari Mjr.Core, sama dengan yang ditulis host).</summary>
    public static string QueueFolder => ExtensionJobPaths.QueueFolder;

    /// <summary>Mulai watcher + drain file tertunda (drain di latar belakang agar startup tidak tertahan).</summary>
    public void Start()
    {
        try
        {
            if (!ExtensionJobPaths.EnsureFolders()) return;
            var folder = ExtensionJobPaths.QueueFolder;
            _watcher = new FileSystemWatcher(folder, "*.json")
            {
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.CreationTime,
                IncludeSubdirectories = false,
                EnableRaisingEvents = false,
            };
            _watcher.Created += (_, e) => QueueFile(e.FullPath);
            _watcher.Changed += (_, e) => QueueFile(e.FullPath);
            _watcher.EnableRaisingEvents = true;
            _ = Task.Run(DrainPending);
        }
        catch (Exception ex)
        {
            // Watcher gagal start — app tetap jalan; host masih bisa menulis
            // file job yang akan di-drain di startup berikutnya.
            MjrDebug.Log("ExtensionJobWatcher: gagal start (" + ex.Message + ")");
        }
    }

    /// <summary>Drain saat startup: proses semua *.json yang sudah ada di folder antrean (bukan subfolder).</summary>
    public void DrainPending()
    {
        try
        {
            if (!Directory.Exists(ExtensionJobPaths.QueueFolder)) return;
            foreach (var file in Directory.GetFiles(ExtensionJobPaths.QueueFolder, "*.json", SearchOption.TopDirectoryOnly).OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
                ProcessFile(file);
        }
        catch (Exception ex)
        {
            MjrDebug.Log("ExtensionJobWatcher: drain gagal (" + ex.Message + ")");
        }
    }

    private void QueueFile(string path)
    {
        if (_stopped) return;
        if (!path.EndsWith(".json", StringComparison.OrdinalIgnoreCase)) return;
        _ = Task.Run(() => ProcessFile(path));
    }

    /// <summary>Proses satu file job: baca (retry bila host masih menulis) → intake → pindah ke done/failed, atau hapus bila job membawa cookie (keputusan user 2026-12-13).</summary>
    public void ProcessFile(string path)
    {
        var hasCookies = false;
        try
        {
            lock (_lock)
            {
                if (!_inProgress.Add(path)) return; // event ganda untuk file yang sama
            }
            try
            {
                if (!File.Exists(path)) return;
                var fileName = Path.GetFileName(path);
                if (fileName.StartsWith('.') || fileName.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase)) return;

                string? json = null;
                for (var attempt = 0; attempt < 5 && json == null; attempt++)
                {
                    try { json = File.ReadAllText(path); }
                    catch (IOException) { Thread.Sleep(100); }
                    catch (UnauthorizedAccessException) { Thread.Sleep(100); }
                }
                if (json == null)
                {
                    MjrDebug.Log("ExtensionJobWatcher: tidak bisa membaca " + fileName + " (terkunci) — dibiarkan untuk drain berikutnya.");
                    return;
                }

                hasCookies = HasCookies(json);
                var result = ExtensionIntake.EnqueueJson(_downloads, json);
                if (result.Accepted)
                {
                    Finish(path, hasCookies, ExtensionJobPaths.DoneFolder);
                    Report("Unduhan dari ekstensi browser masuk antrean.");
                    MjrDebug.Log("ExtensionJobWatcher: " + fileName + " diterima (job " + result.JobId + ")" + (hasCookies ? " → dihapus (bercookie)." : " → done."));
                }
                else
                {
                    Finish(path, hasCookies, ExtensionJobPaths.FailedFolder);
                    Report("Job ekstensi browser ditolak: " + result.Reason);
                    MjrDebug.Log("ExtensionJobWatcher: " + fileName + " ditolak (" + result.Reason + ")" + (hasCookies ? " → dihapus (bercookie)." : " → failed."));
                }
            }
            finally
            {
                lock (_lock) _inProgress.Remove(path);
            }
        }
        catch (Exception ex)
        {
            // Proses satu file gagal total — jangan jatuhkan watcher/startup.
            MjrDebug.Log("ExtensionJobWatcher: proses " + Path.GetFileName(path) + " gagal (" + ex.Message + ")");
            try { Finish(path, hasCookies, ExtensionJobPaths.FailedFolder); } catch { }
        }
    }

    /// <summary>Apakah JSON job membawa cookie (field <c>cookies</c> non-kosong). Parse gagal = false; tidak pernah melempar, tidak pernah mencatat nilainya.</summary>
    private static bool HasCookies(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            return doc.RootElement.ValueKind == JsonValueKind.Object
                && doc.RootElement.TryGetProperty("cookies", out var value)
                && value.ValueKind == JsonValueKind.String
                && !string.IsNullOrWhiteSpace(value.GetString());
        }
        catch
        {
            return false;
        }
    }

    /// <summary>Selesaikan file job sesudah diproses: job bercookie DIHAPUS (keputusan user 2026-12-13), job lain dipindah ke folder tujuan.</summary>
    private static void Finish(string path, bool hasCookies, string destFolder)
    {
        if (hasCookies)
        {
            try { File.Delete(path); } catch { }
            return;
        }
        MoveTo(path, destFolder);
    }

    /// <summary>Pindah file ke folder tujuan; tabrakan nama diselesaikan dengan akhiran unik (tidak menimpa, tidak menghapus).</summary>
    private static void MoveTo(string path, string destFolder)
    {
        Directory.CreateDirectory(destFolder);
        var name = Path.GetFileName(path);
        var dest = Path.Combine(destFolder, name);
        if (File.Exists(dest))
        {
            var stem = Path.GetFileNameWithoutExtension(name);
            var ext = Path.GetExtension(name);
            dest = Path.Combine(destFolder, stem + "_" + Guid.NewGuid().ToString("N")[..8] + ext);
        }
        File.Move(path, dest);
    }

    private void Report(string message)
    {
        try { _onStatus?.Invoke(message); } catch { }
    }

    public void Stop()
    {
        _stopped = true;
        try
        {
            if (_watcher != null)
            {
                _watcher.EnableRaisingEvents = false;
                _watcher.Dispose();
                _watcher = null;
            }
        }
        catch { }
    }

    public void Dispose() => Stop();
}
