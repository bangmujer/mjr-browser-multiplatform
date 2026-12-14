namespace Mjr.Core;

/// <summary>Keadaan satu segmen unduhan untuk SegmentBar (port iOS).</summary>
public enum SegmentState { Pending, Downloading, Done, Failed }

/// <summary>Satu segmen: rentang byte + byte yang sudah mendarat.</summary>
public sealed class SegmentProgress
{
    public SegmentProgress(int index, long start, long endInclusive)
    {
        Index = index;
        Start = start;
        EndInclusive = endInclusive;
    }

    public int Index { get; }
    public long Start { get; }
    public long EndInclusive { get; }
    public long Size => EndInclusive - Start + 1;
    public long Received { get; private set; }
    public SegmentState State { get; private set; } = SegmentState.Pending;

    public double Fraction => Size <= 0 ? 1 : Math.Clamp((double)Received / Size, 0, 1);

    public void AddBytes(long bytes)
    {
        if (bytes <= 0) return;
        Received = Math.Min(Size, Received + bytes);
        State = Received >= Size ? SegmentState.Done : SegmentState.Downloading;
    }

    public void MarkFailed() => State = SegmentState.Failed;

    public void Reset()
    {
        Received = 0;
        State = SegmentState.Pending;
    }
}

/// <summary>
/// Model progres per segmen satu job. Dibangun dengan rumus yang
/// SAMA seperti DownloadEngine (segmen 1 MB, maks Connections,
/// segmen terakhir mengambil sisa) supaya bar cocok dengan .part
/// yang benar-benar ditulis engine.
/// </summary>
public sealed class SegmentProgressModel
{
    public const long SegmentSize = 1024 * 1024;

    private SegmentProgressModel(List<SegmentProgress> segments, long existing, long total)
    {
        Segments = segments;
        Existing = existing;
        Total = total;
    }

    public IReadOnlyList<SegmentProgress> Segments { get; }
    /// <summary>Byte prefix resume yang sudah ada sebelum segmen mulai.</summary>
    public long Existing { get; }
    public long Total { get; }

    public long Received => Existing + Segments.Sum(s => s.Received);
    public double Fraction => Total <= 0 ? 0 : Math.Clamp((double)Received / Total, 0, 1);
    public bool AllDone => Segments.All(s => s.State == SegmentState.Done);

    /// <summary>
    /// Bangun model untuk unduhan multi-koneksi. Mengembalikan model
    /// satu segmen bila total tidak diketahui / single-connection.
    /// </summary>
    public static SegmentProgressModel Build(long total, long existing, int connections)
    {
        if (total <= 0)
            return new SegmentProgressModel(
                [new SegmentProgress(0, 0, -1)], 0, total);
        existing = Math.Clamp(existing, 0, total);
        var remaining = total - existing;
        if (remaining <= 0)
            return new SegmentProgressModel([], existing, total);
        var count = (int)Math.Min(Math.Max(1, connections),
            (remaining + SegmentSize - 1) / SegmentSize);
        var segments = new List<SegmentProgress>(count);
        for (var i = 0; i < count; i++)
        {
            var start = existing + i * SegmentSize;
            var end = Math.Min(total - 1, start + SegmentSize - 1);
            if (i == count - 1) end = total - 1;
            segments.Add(new SegmentProgress(i, start, end));
        }
        return new SegmentProgressModel(segments, existing, total);
    }

    /// <summary>Catat byte masuk segmen ke-<paramref name="index"/>.</summary>
    public void AddBytes(int index, long bytes)
    {
        if (index < 0 || index >= Segments.Count) return;
        Segments[index].AddBytes(bytes);
    }
}
