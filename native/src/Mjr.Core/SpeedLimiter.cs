namespace Mjr.Core;

/// <summary>
/// Pembatas kecepatan global token-bucket (port SpeedLimiter iOS).
/// Satu instance dipakai bersama semua segmen/job: tiap chunk yang
/// dibaca engine memanggil <see cref="WaitAsync"/> sebelum lanjut,
/// jadi batas berlaku untuk total unduhan, bukan per koneksi.
/// LimitKbps 0 (atau negatif) = tanpa batas, WaitAsync langsung lolos.
/// Jam bisa diinjeksi untuk tes deterministik.
/// </summary>
public sealed class SpeedLimiter
{
    private readonly object _lock = new();
    private readonly Func<DateTimeOffset> _clock;
    private double _tokens;          // byte tersedia
    private DateTimeOffset _lastRefill;
    private long _limitBytesPerSecond;

    public SpeedLimiter(long limitKbps = 0, Func<DateTimeOffset>? clock = null)
    {
        _clock = clock ?? (() => DateTimeOffset.UtcNow);
        _lastRefill = _clock();
        SetLimitKbps(limitKbps);
    }

    /// <summary>Batas KB/s (1 KB = 1024 byte). 0 = tanpa batas.</summary>
    public long LimitKbps
    {
        get { lock (_lock) return _limitBytesPerSecond / 1024; }
        set => SetLimitKbps(value);
    }

    public bool IsUnlimited
    {
        get { lock (_lock) return _limitBytesPerSecond <= 0; }
    }

    private void SetLimitKbps(long kbps)
    {
        lock (_lock)
        {
            _limitBytesPerSecond = kbps <= 0 ? 0 : kbps * 1024;
            // Bucket mulai penuh supaya chunk pertama tidak menunggu;
            // kapasitas = 1 detik kuota (burst maksimum 1 detik).
            _tokens = _limitBytesPerSecond;
            _lastRefill = _clock();
        }
    }

    private void RefillLocked(DateTimeOffset now)
    {
        if (_limitBytesPerSecond <= 0) return;
        var elapsed = (now - _lastRefill).TotalSeconds;
        if (elapsed <= 0) return;
        _tokens = Math.Min(_limitBytesPerSecond,
            _tokens + elapsed * _limitBytesPerSecond);
        _lastRefill = now;
    }

    /// <summary>
    /// Hitung (tanpa menunggu) berapa lama <paramref name="bytes"/>
    /// harus menunggu dari keadaan sekarang. 0 = langsung jalan.
    /// Murni untuk tes + dipakai WaitAsync.
    /// </summary>
    public TimeSpan DelayFor(long bytes)
    {
        lock (_lock)
        {
            if (_limitBytesPerSecond <= 0 || bytes <= 0) return TimeSpan.Zero;
            RefillLocked(_clock());
            if (_tokens >= bytes) return TimeSpan.Zero;
            var deficit = bytes - _tokens;
            return TimeSpan.FromSeconds(deficit / _limitBytesPerSecond);
        }
    }

    /// <summary>
    /// Reservasi <paramref name="bytes"/>: token dikurangi sekarang
    /// (boleh negatif = utang), kembalikan lama tunggu sebelum chunk
    /// boleh diproses. Reservasi di muka membuat banyak segmen
    /// paralel antre adil, bukan berebut sesudah bangun.
    /// </summary>
    public TimeSpan Reserve(long bytes)
    {
        lock (_lock)
        {
            if (_limitBytesPerSecond <= 0 || bytes <= 0) return TimeSpan.Zero;
            RefillLocked(_clock());
            _tokens -= bytes;
            if (_tokens >= 0) return TimeSpan.Zero;
            return TimeSpan.FromSeconds(-_tokens / _limitBytesPerSecond);
        }
    }

    /// <summary>Tunggu giliran untuk <paramref name="bytes"/> byte.</summary>
    public async Task WaitAsync(long bytes, CancellationToken ct = default)
    {
        var delay = Reserve(bytes);
        if (delay > TimeSpan.Zero)
            await Task.Delay(delay, ct).ConfigureAwait(false);
    }
}
