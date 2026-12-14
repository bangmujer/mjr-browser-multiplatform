namespace Mjr.Core;

/// <summary>
/// Pengaturan unduhan lanjutan (port iOS): auto-resume, start paused,
/// fast mode, maks file bersamaan, batas kecepatan, matikan PC
/// setelah selesai. Nilai disimpan di MjrSettings (usulan field di
/// INTEGRASI.md); kelas ini murni logika + validasi supaya bisa dites.
/// </summary>
public sealed record DownloadOptions
{
    /// <summary>Lanjutkan antrean otomatis saat app dibuka.</summary>
    public bool AutoResumeOnLaunch { get; init; }
    /// <summary>Job baru masuk keadaan jeda, tidak langsung jalan.</summary>
    public bool StartPaused { get; init; }
    /// <summary>Fast mode: koneksi dinaikkan ke 60 + maks file 5.</summary>
    public bool FastMode { get; init; }
    /// <summary>Maks file jalan bareng (iOS 5; lama 3).</summary>
    public int MaxConcurrentFiles { get; init; } = 5;
    /// <summary>Batas kecepatan global KB/s; 0 = tanpa batas.</summary>
    public long SpeedLimitKbps { get; init; }
    /// <summary>Matikan PC setelah semua unduhan selesai.</summary>
    public bool ShutdownAfterComplete { get; init; }

    public DownloadOptions Normalized() => this with
    {
        MaxConcurrentFiles = Math.Clamp(MaxConcurrentFiles, 1, 10),
        SpeedLimitKbps = Math.Max(0, SpeedLimitKbps),
    };

    /// <summary>Koneksi efektif: fast mode memaksa 60.</summary>
    public int EffectiveConnections(int configured) =>
        FastMode ? 60 : Math.Clamp(configured, 1, 60);

    /// <summary>Maks file efektif: fast mode minimal 5.</summary>
    public int EffectiveMaxConcurrent() =>
        FastMode
            ? Math.Max(5, Normalized().MaxConcurrentFiles)
            : Normalized().MaxConcurrentFiles;
}

/// <summary>
/// Perencana matikan-PC-setelah-selesai. Murni keputusan: shutdown
/// hanya bila opsi nyala, tidak ada job Queued/Downloading/Paused,
/// dan minimal satu job Completed sejak opsi diaktifkan (supaya
/// menyalakan opsi saat antrean kosong tidak langsung mematikan PC).
/// Eksekusi + dialog hitung mundur/batal ada di UI (INTEGRASI.md).
/// </summary>
public sealed class ShutdownAfterPlanner
{
    private int _completedAtArm = -1;

    public bool Armed => _completedAtArm >= 0;

    /// <summary>Aktifkan pengawasan; catat jumlah Completed sekarang.</summary>
    public void Arm(IEnumerable<DownloadStatus> statuses) =>
        _completedAtArm = statuses.Count(s => s == DownloadStatus.Completed);

    public void Disarm() => _completedAtArm = -1;

    /// <summary>True bila saatnya mulai hitung mundur shutdown.</summary>
    public bool ShouldShutdown(bool optionEnabled, IReadOnlyList<DownloadStatus> statuses)
    {
        if (!optionEnabled || !Armed) return false;
        if (statuses.Any(s => s is DownloadStatus.Queued
            or DownloadStatus.Downloading or DownloadStatus.Paused))
            return false;
        var completed = statuses.Count(s => s == DownloadStatus.Completed);
        return completed > _completedAtArm;
    }
}
