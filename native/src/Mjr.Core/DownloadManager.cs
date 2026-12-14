using System.Text.Json;
using System.Text.Json.Serialization;

namespace Mjr.Core;

public enum DownloadStatus { Queued, Downloading, Paused, Completed, Failed }

/// <summary>Satu pekerjaan unduhan (port Dart DownloadJob). JSON-nya kompatibel dengan antrean Flutter.</summary>
public sealed class DownloadJob
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Title { get; set; } = "file";
    public string Url { get; set; } = "";
    public string Ext { get; set; } = "";
    public long Size { get; set; }
    public string PlatformLabel { get; set; } = "";
    public string Quality { get; set; } = "";
    public bool IsMegaEncrypted { get; set; }
    public string? MegaNodeId { get; set; }

    /// <summary>Kunci MEGA (32 byte) sebagai base64 — tersimpan lokal di file antrean, sama seperti Flutter.</summary>
    public string? MegaKeyB64 { get; set; }
    public string? FilePath { get; set; }
    public long Received { get; set; }
    public DownloadStatus Status { get; set; } = DownloadStatus.Queued;
    public string? Error { get; set; }

    /// <summary>Waktu job dibuat (untuk sortir Terbaru/Terlama, paritas v1.1.20).</summary>
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    /// <summary>Kategori dari nama/extensi file (v0.6.0, port iOS).</summary>
    public DownloadCategory Category =>
        DownloadCategoryHelper.Classify(string.IsNullOrEmpty(Ext) ? Title : "file." + Ext);

    /// <summary>Checksum yang diharapkan (diisi user, mis. dari Tempel Link); kosong = tidak diverifikasi.</summary>
    public string? ExpectedChecksum { get; set; }
    /// <summary>Algoritma checksum: MD5 / SHA1 / SHA256 (default SHA256).</summary>
    public string ChecksumAlgorithm { get; set; } = "SHA256";

    /// <summary>Id grup merge video+audio (v0.6.0): dua job satu grup digabung jadi satu MP4 saat keduanya selesai.</summary>
    public string? MergeGroupId { get; set; }
    /// <summary>Peran dalam merge: "video" atau "audio".</summary>
    public string? MergeRole { get; set; }

    /// <summary>Kecepatan sesaat (byte/detik), dihitung dari jendela 500 ms.</summary>
    public long SpeedBps { get; set; }

    /// <summary>Referrer per-job dari ekstensi browser (bagian 3a, aditif; null = perilaku lama).</summary>
    public string? Referrer { get; set; }
    /// <summary>User-Agent per-job dari ekstensi browser (bagian 3a, aditif; null = default engine).</summary>
    public string? UserAgent { get; set; }
    /// <summary>
    /// Konteks request transient per-job (cookie/header/post body dari ekstensi).
    /// JsonIgnore: tidak pernah tersimpan ke file antrean — cookie/post body
    /// tidak bertahan di disk, dan job yang dipulihkan setelah restart jalan
    /// tanpa konteks (perilaku lama). Dibersihkan saat job selesai.
    /// </summary>
    [JsonIgnore]
    public ExtensionRequestContext? RequestContext { get; set; }

    public double Progress => Size > 0 ? Math.Clamp((double)Received / Size, 0, 1) : 0;
}

/// <summary>
/// Antrean unduhan (port Dart DownloadManager):
/// maks 3 unduhan jalan bareng, sisanya antre. Jeda/lanjut memakai
/// Range-append ke file parsial (MEGA selalu mulai ulang dari 0 karena
/// cipher-nya bergantung pada offset byte; dekripsi AES-128-CTR-nya ada
/// di MegaCrypto/MegaClient, slice 3 Platform). Antrean yang belum selesai tersimpan di file
/// JSON lokal dan dipulihkan saat app dibuka lagi (status jalan → jeda).
/// UI-agnostik: beri tahu perubahan lewat event JobsChanged; UI yang
/// mengatur Dispatcher/Invoke-nya sendiri (WPF: Dispatcher, GTK: Application.Invoke).
/// </summary>
public sealed class DownloadManager
{
    private readonly DownloadEngine _engine = new();
    private readonly Dictionary<string, CancellationTokenSource> _tokens = new();
    private readonly HashSet<string> _pausing = new();
    private readonly HashSet<string> _cancelling = new();
    private readonly object _lock = new();
    private DateTime _lastNotify = DateTime.MinValue;

    public int MaxConcurrent { get; set; } = 5;

    /// <summary>Batas kecepatan global semua job (0 = tanpa batas).</summary>
    public SpeedLimiter Limiter { get; } = new();

    /// <summary>Opsi unduhan lanjutan (diisi UI dari settings).</summary>
    public DownloadOptions Options { get; set; } = new();

    /// <summary>Byte per segmen job berjalan: (jobId, indeks, byte).</summary>
    public event Action<string, int, long>? SegmentBytes;

    private string? _segmentJobId;

    public DownloadManager()
    {
        _engine.Limiter = Limiter;
        _engine.SegmentBytes += (index, bytes) =>
        {
            if (_segmentJobId != null) SegmentBytes?.Invoke(_segmentJobId, index, bytes);
        };
    }

    /// <summary>Terapkan opsi dari settings ke manager+engine.</summary>
    public void ApplyOptions(DownloadOptions options)
    {
        Options = options;
        MaxConcurrent = options.EffectiveMaxConcurrent();
        Limiter.LimitKbps = options.SpeedLimitKbps;
        if (options.FastMode) Connections = 60;
    }
    public int Connections
    {
        get => _engine.Connections;
        set => _engine.Connections = value;
    }

    public List<DownloadJob> Jobs { get; } = new();

    /// <summary>Jendela jadwal unduhan (v0.6.0, port iOS): di luar jendela, Pump tidak memulai job baru.</summary>
    public DownloadScheduler Scheduler { get; set; } = new();

    /// <summary>Path sementara yang masih hidup (dipakai TempCleaner supaya data resume tidak terhapus).</summary>
    public IEnumerable<string?> LiveTempPaths()
    {
        List<DownloadJob> jobs;
        lock (_lock) jobs = Jobs.Where(j => j.Status != DownloadStatus.Completed).ToList();
        foreach (var job in jobs)
        {
            yield return job.FilePath;
            if (job.FilePath != null) yield return job.FilePath + ".enc";
        }
    }

    /// <summary>Naik tiap ada perubahan status/progres (dibatasi 250 ms untuk progres).</summary>
    public event Action? JobsChanged;

    public void Load()
    {
        try
        {
            var file = DownloadPaths.ResolveDataPath("mjr_download_queue.json", "mdm_download_queue.json");
            var migrated = !string.Equals(file, DownloadPaths.QueueFile, StringComparison.Ordinal);
            if (!File.Exists(file)) return;
            var json = File.ReadAllText(file);
            var list = JsonSerializer.Deserialize<List<DownloadJob>>(json) ?? [];
            lock (_lock)
            {
                Jobs.Clear();
                foreach (var job in list)
                {
                    if (job.Status == DownloadStatus.Completed) continue;
                    // Status jalan saat app mati → jeda (pola Dart).
                    if (job.Status == DownloadStatus.Downloading) job.Status = DownloadStatus.Paused;
                    if (job.FilePath != null && job.Received > 0 && !File.Exists(job.FilePath))
                        job.Received = 0;
                    job.SpeedBps = 0;
                    Jobs.Add(job);
                }
            }
            if (migrated)
            {
                // Migrasi sekali jalan dari nama lama (v0.8.0) ke nama baru.
                Save();
                DownloadPaths.DeleteLegacyDataFile("mdm_download_queue.json");
            }
            Notify();
        }
        catch
        {
            // Antrean rusak bukan alasan app crash — mulai dari antrean kosong.
        }
    }

    private void Save()
    {
        try
        {
            List<DownloadJob> open;
            lock (_lock)
            {
                open = Jobs.Where(j => j.Status != DownloadStatus.Completed).ToList();
            }
            File.WriteAllText(DownloadPaths.QueueFile, JsonSerializer.Serialize(open));
        }
        catch
        {
            // Gagal simpan antrean bukan alasan app crash.
        }
    }

    private void Notify() => JobsChanged?.Invoke();

    private void NotifyThrottled()
    {
        var now = DateTime.UtcNow;
        if ((now - _lastNotify).TotalMilliseconds < 250) return;
        _lastNotify = now;
        Notify();
    }

    public DownloadJob Enqueue(
        string title,
        string url,
        string ext = "",
        long size = 0,
        string platformLabel = "",
        string quality = "",
        bool isMegaEncrypted = false,
        string? megaNodeId = null,
        string? megaKeyB64 = null)
    {
        var job = new DownloadJob
        {
            Id = DateTime.UtcNow.Ticks.ToString(),
            Title = title,
            Url = url,
            Ext = ext,
            Size = size,
            PlatformLabel = platformLabel,
            Quality = quality,
            IsMegaEncrypted = isMegaEncrypted,
            MegaNodeId = megaNodeId,
            MegaKeyB64 = megaKeyB64,
        };
        if (Options.StartPaused) job.Status = DownloadStatus.Paused;
        lock (_lock) Jobs.Insert(0, job);
        Save();
        Notify();
        Pump();
        return job;
    }

    /// <summary>
    /// Enqueue dengan konteks request per-job (bagian 3a, overload BARU —
    /// <see cref="Enqueue"/> yang lama tidak diubah). Dipakai
    /// <see cref="ExtensionIntake"/> untuk job dari ekstensi browser:
    /// referrer/user-agent dicerminkan ke field job, cookie/header/post body
    /// dibawa transient lewat <see cref="DownloadJob.RequestContext"/>.
    /// Konteks dipasang SEBELUM Pump (bukan lewat <see cref="Enqueue"/>,
    /// yang memanggil Pump di dalamnya) supaya job tidak sempat mulai
    /// tanpa konteks. Isi job sama persis dengan <see cref="Enqueue"/>.
    /// </summary>
    public DownloadJob EnqueueWithRequestContext(
        string title,
        string url,
        string ext = "",
        long size = 0,
        string platformLabel = "",
        string quality = "",
        ExtensionRequestContext? context = null)
    {
        var job = new DownloadJob
        {
            Id = DateTime.UtcNow.Ticks.ToString(),
            Title = title,
            Url = url,
            Ext = ext,
            Size = size,
            PlatformLabel = platformLabel,
            Quality = quality,
            Referrer = context?.Referrer,
            UserAgent = context?.UserAgent,
            RequestContext = context,
        };
        if (Options.StartPaused) job.Status = DownloadStatus.Paused;
        lock (_lock) Jobs.Insert(0, job);
        Save();
        Notify();
        Pump();
        return job;
    }

    public void Pause(DownloadJob job)
    {
        if (job.Status != DownloadStatus.Downloading) return;
        _pausing.Add(job.Id);
        if (_tokens.TryGetValue(job.Id, out var cts)) cts.Cancel();
    }

    public void Resume(DownloadJob job)
    {
        if (job.Status != DownloadStatus.Paused && job.Status != DownloadStatus.Failed) return;
        if (job.IsMegaEncrypted)
        {
            // MEGA: cipher bergantung pada offset — mulai ulang dari 0.
            job.Received = 0;
            job.FilePath = null;
        }
        job.Error = null;
        job.Status = DownloadStatus.Queued;
        Save();
        Notify();
        Pump();
    }

    public void Cancel(DownloadJob job)
    {
        if (job.Status == DownloadStatus.Downloading)
        {
            _cancelling.Add(job.Id);
            if (_tokens.TryGetValue(job.Id, out var cts)) cts.Cancel();
            return;
        }
        RemoveJob(job);
    }

    /// <summary>
    /// Hapus dari daftar saja, file tetap ada (port iOS manage_download
    /// "remove": remove tidak menghapus file yang sudah selesai).
    /// </summary>
    public void RemoveFromList(DownloadJob job)
    {
        lock (_lock) Jobs.Remove(job);
        Save();
        Notify();
    }

    private void RemoveJob(DownloadJob job)
    {
        lock (_lock) Jobs.Remove(job);
        if (job.FilePath != null)
        {
            TryDelete(job.FilePath);
            TryDelete(job.FilePath + ".enc");
        }
        Save();
        Notify();
    }

    /// <summary>Jeda semua unduhan yang sedang berjalan (paritas v1.1.20: Jeda Semua).</summary>
    public void PauseAll()
    {
        List<DownloadJob> running;
        lock (_lock) running = Jobs.Where(j => j.Status == DownloadStatus.Downloading).ToList();
        foreach (var job in running) Pause(job);
    }

    /// <summary>Lanjutkan semua yang dijeda + coba lagi semua yang gagal (paritas v1.1.20: Lanjutkan Semua).</summary>
    public void StartAll()
    {
        List<DownloadJob> stalled;
        lock (_lock) stalled = Jobs.Where(j => j.Status == DownloadStatus.Paused || j.Status == DownloadStatus.Failed).ToList();
        foreach (var job in stalled) Resume(job);
    }

    public void ClearCompleted()
    {
        lock (_lock) Jobs.RemoveAll(j => j.Status == DownloadStatus.Completed);
        Save();
        Notify();
    }

    private void Pump()
    {
        if (!Scheduler.IsWithinWindow(DateTime.Now)) return; // v0.6.0: di luar jadwal, antrean menunggu.
        // v0.8.9: isi semua slot (RunAsync menandai Downloading
        // sinkron sebelum await pertama, jadi loop aman).
        while (true)
        {
            DownloadJob? next;
            lock (_lock)
            {
                var running = Jobs.Count(j => j.Status == DownloadStatus.Downloading);
                if (running >= MaxConcurrent) return;
                next = Jobs.FirstOrDefault(j => j.Status == DownloadStatus.Queued);
            }
            if (next == null) return;
            _ = RunAsync(next);
        }
    }

    /// <summary>
    /// Enqueue pasangan video-only + audio-only sebagai satu unduhan gabungan (v0.6.0, port iOS:
    /// trek DASH digabung jadi satu MP4). Kedua job jalan seperti biasa; begitu keduanya selesai,
    /// TryMergePair menggabungkan + menghapus part + mencatat satu riwayat.
    /// </summary>
    public (DownloadJob Video, DownloadJob Audio) EnqueueMergePair(
        string title, string videoUrl, string audioUrl, string platformLabel = "", string quality = "")
    {
        var groupId = Guid.NewGuid().ToString("N");
        var video = new DownloadJob
        {
            Id = DateTime.UtcNow.Ticks.ToString(),
            Title = title, Url = videoUrl, Ext = "mp4",
            PlatformLabel = platformLabel, Quality = quality,
            MergeGroupId = groupId, MergeRole = "video",
        };
        var audio = new DownloadJob
        {
            Id = (DateTime.UtcNow.Ticks + 1).ToString(),
            Title = title + " (audio)", Url = audioUrl, Ext = "m4a",
            PlatformLabel = platformLabel, Quality = quality,
            MergeGroupId = groupId, MergeRole = "audio",
        };
        if (Options.StartPaused)
        {
            video.Status = DownloadStatus.Paused;
            audio.Status = DownloadStatus.Paused;
        }
        lock (_lock) { Jobs.Insert(0, audio); Jobs.Insert(0, video); }
        Save();
        Notify();
        Pump();
        return (video, audio);
    }

    private async Task TryMergePairAsync(DownloadJob finished)
    {
        if (finished.MergeGroupId == null) return;
        DownloadJob? partner;
        lock (_lock) partner = Jobs.FirstOrDefault(j =>
            j.MergeGroupId == finished.MergeGroupId && j.Id != finished.Id);
        if (partner == null || partner.Status != DownloadStatus.Completed) return;
        if (finished.FilePath == null || partner.FilePath == null) return;
        if (!File.Exists(finished.FilePath) || !File.Exists(partner.FilePath)) return;
        var video = finished.MergeRole == "video" ? finished : partner;
        var audio = finished.MergeRole == "audio" ? finished : partner;
        var output = DownloadPaths.UniqueTargetPath(DownloadPaths.SanitizeName(video.Title) + ".mp4");
        var (ok, error) = await MediaMerger.MergeAsync(video.FilePath!, audio.FilePath!, output);
        if (!ok)
        {
            finished.Error = "Merge gagal: " + error;
            finished.Status = DownloadStatus.Failed;
            partner.Error = finished.Error;
            partner.Status = DownloadStatus.Failed;
            Save();
            Notify();
            return;
        }
        TryDelete(video.FilePath!);
        TryDelete(audio.FilePath!);
        lock (_lock) { Jobs.Remove(video); Jobs.Remove(audio); }
        HistoryStore.Add(new HistoryItem(
            video.Title, video.Url, output, new FileInfo(output).Length, DateTime.Now, video.PlatformLabel));
        Save();
        Notify();
    }

    private async Task RunAsync(DownloadJob job)
    {
        job.Status = DownloadStatus.Downloading;
        _segmentJobId = job.Id;
        job.Error = null;
        var cts = new CancellationTokenSource();
        _tokens[job.Id] = cts;
        Notify();

        var startedAt = DateTime.UtcNow;
        var lastReceived = job.Received;
        var lastAt = startedAt;
        void OnProgress(long received, long total)
        {
            job.Received = received;
            if (total > 0) job.Size = total;
            var now = DateTime.UtcNow;
            var dt = (now - lastAt).TotalMilliseconds;
            if (dt > 500)
            {
                job.SpeedBps = (long)((received - lastReceived) * 1000 / dt);
                lastReceived = received;
                lastAt = now;
            }
            NotifyThrottled();
        }
        var progress = new Progress<(long Downloaded, long Total)>(
            t => OnProgress(t.Downloaded, t.Total));

        try
        {
            if (job.IsMegaEncrypted)
            {
                // MEGA (slice 3): minta link langsung + nama asli dari API,
                // unduh ciphertext, lalu dekripsi AES-128-CTR ke file final.
                await DownloadMegaAsync(job, progress, cts.Token);
                await CompleteAndMaybeMergeAsync(job);
                return;
            }
            job.FilePath ??= TargetPathFor(job);
            if (job.Received > 0 && job.Size > 0 && File.Exists(job.FilePath))
            {
                // Sinkronkan dengan ukuran file di disk (sumber kebenaran
                // setelah app mati mendadak di tengah tulis).
                job.Received = new FileInfo(job.FilePath).Length;
                if (job.Received >= job.Size)
                {
                    await CompleteAndMaybeMergeAsync(job);
                    return;
                }
            }
            // DownloadEngine menangani sendiri server yang berbohong soal Range
            // (probe bilang dukung, segmen dijawab 200): mulai ulang single-connection.
            // Bagian 3a: job dari ekstensi membawa konteks per-job (referrer/
            // cookie/header/post body) → overload baru; tanpa konteks, jalur
            // lama di bawah dipakai apa adanya (perilaku lama dipertahankan).
            if (job.RequestContext != null)
                await _engine.DownloadAsync(job.Url, job.FilePath!, progress, cts.Token, job.RequestContext);
            else
                await _engine.DownloadAsync(job.Url, job.FilePath!, progress, cts.Token);
            await CompleteAndMaybeMergeAsync(job);
        }
        catch (OperationCanceledException)
        {
            if (_cancelling.Remove(job.Id))
            {
                RemoveJob(job);
                Pump();
                return;
            }
            _pausing.Remove(job.Id);
            job.Status = job.Received > 0 ? DownloadStatus.Paused : DownloadStatus.Queued;
            job.SpeedBps = 0;
        }
        catch (Exception ex)
        {
            job.Status = DownloadStatus.Failed;
            job.Error = ex.Message;
            job.SpeedBps = 0;
        }
        finally
        {
            _tokens.Remove(job.Id);
            Save();
            Notify();
            Pump();
        }
    }

    private async Task DownloadMegaAsync(
        DownloadJob job, IProgress<(long Downloaded, long Total)> progress, CancellationToken token)
    {
        byte[] key;
        string nodeId;
        if (!string.IsNullOrEmpty(job.MegaKeyB64) && !string.IsNullOrEmpty(job.MegaNodeId))
        {
            key = Convert.FromBase64String(job.MegaKeyB64);
            nodeId = job.MegaNodeId;
        }
        else
        {
            var link = MegaClient.ParseLink(new Uri(job.Url))
                ?? throw new InvalidOperationException("Link MEGA tidak dikenali (id / kunci hilang).");
            key = link.Key;
            nodeId = link.NodeId;
        }
        var info = await MegaClient.FileInfoAsync(new MegaLink(nodeId, key), token);
        job.Title = info.Name;
        job.Size = info.Size;
        job.FilePath ??= TargetPathFor(job);
        var encPath = job.FilePath + ".enc";
        // Ciphertext boleh multi-koneksi — dekripsi jalan terpisah di file lengkap.
        await _engine.DownloadAsync(info.DownloadUrl, encPath, progress, token);
        await MegaClient.DecryptFileAsync(encPath, job.FilePath, key, null, token);
        try { File.Delete(encPath); } catch { }
        job.Received = info.Size > 0 ? info.Size : new FileInfo(job.FilePath).Length;
    }

    private async Task CompleteAndMaybeMergeAsync(DownloadJob job)
    {
        if (job.Status != DownloadStatus.Downloading) return;
        MarkCompleted(job);
        if (job.Status == DownloadStatus.Completed)
            await TryMergePairAsync(job);
    }

    private void MarkCompleted(DownloadJob job)
    {
        job.Status = DownloadStatus.Completed;
        job.SpeedBps = 0;
        // v0.6.0: verifikasi checksum bila user mengisinya — gagal = job Failed, bukan selesai.
        if (!string.IsNullOrWhiteSpace(job.ExpectedChecksum)
            && job.FilePath != null && File.Exists(job.FilePath))
        {
            bool ok;
            try { ok = ChecksumVerifier.Verify(job.FilePath, job.ChecksumAlgorithm, job.ExpectedChecksum); }
            catch (Exception ex)
            {
                job.Status = DownloadStatus.Failed;
                job.Error = "Checksum error: " + ex.Message;
                return;
            }
            if (!ok)
            {
                job.Status = DownloadStatus.Failed;
                job.Error = $"Checksum {job.ChecksumAlgorithm} tidak cocok — file mungkin rusak.";
                return;
            }
        }
        // Bagian merge tidak masuk riwayat sendiri — file gabungannya yang dicatat (TryMergePairAsync).
        // Bagian 3a: konteks per-job (cookie/post body) dibersihkan begitu
        // job benar-benar selesai (checksum lolos) — tidak bertahan di
        // memori melewati unduhan; job yang gagal mempertahankannya untuk retry.
        job.RequestContext = null;
        if (job.MergeGroupId != null) return;
        var size = job.Size > 0 ? job.Size : job.Received;
        HistoryStore.Add(new HistoryItem(
            job.Title, job.Url, job.FilePath ?? "", size, DateTime.Now, job.PlatformLabel));
    }

    private string TargetPathFor(DownloadJob job)
    {
        var name = DownloadPaths.SanitizeName(job.Title);
        if (!name.EndsWith("." + job.Ext, StringComparison.OrdinalIgnoreCase)
            && job.Ext.Length > 0 && job.Ext != "bin")
        {
            name = $"{name}.{job.Ext}";
        }
        return DownloadPaths.UniqueTargetPath(name);
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path)) File.Delete(path);
        }
        catch
        {
            // File terkunci/hilang bukan alasan antrean berhenti.
        }
    }
}
