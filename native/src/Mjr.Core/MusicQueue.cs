namespace Mjr.Core;

/// <summary>Mode ulang pemutar musik (port iOS RepeatMode).</summary>
public enum MusicRepeatMode { Off, All, One }

/// <summary>
/// Antrean putar murni (logika saja, tanpa UI): daftar berkas,
/// posisi, shuffle, repeat. UI Windows memanggil Next/Previous/
/// OnEnded dan memutar berkas yang dikembalikan (null = berhenti).
/// Shuffle memilih indeks acak != sekarang (pola iOS), riwayat
/// shuffle diingat supaya Previous kembali ke lagu sebelumnya.
/// </summary>
public sealed class MusicQueue
{
    private readonly Random _random;
    private readonly List<int> _history = new();

    public MusicQueue(Random? random = null) =>
        _random = random ?? new Random();

    public List<string> Items { get; } = new();
    public int Index { get; private set; } = -1;
    public bool Shuffle { get; set; }
    public MusicRepeatMode Repeat { get; set; } = MusicRepeatMode.Off;

    public string? Current =>
        Index >= 0 && Index < Items.Count ? Items[Index] : null;

    /// <summary>Ganti antrean; mulai dari berkas tertentu bila ada.</summary>
    public void SetQueue(IEnumerable<string> items, string? startAt = null)
    {
        Items.Clear();
        Items.AddRange(items);
        _history.Clear();
        Index = startAt == null ? (Items.Count > 0 ? 0 : -1)
            : Items.IndexOf(startAt);
        if (Index < 0 && Items.Count > 0) Index = 0;
    }

    /// <summary>Tambah ke akhir antrean; kembalikan posisi barunya.</summary>
    public int Enqueue(string path)
    {
        Items.Add(path);
        if (Index < 0) Index = 0;
        return Items.Count - 1;
    }

    /// <summary>Sisipkan tepat sesudah lagu sekarang ("Putar berikutnya").</summary>
    public int EnqueueNext(string path)
    {
        var at = Math.Clamp(Index + 1, 0, Items.Count);
        Items.Insert(at, path);
        if (Index < 0) Index = 0;
        return at;
    }

    public bool RemoveAt(int index)
    {
        if (index < 0 || index >= Items.Count) return false;
        Items.RemoveAt(index);
        if (index < Index) Index--;
        if (Index >= Items.Count) Index = Items.Count - 1;
        _history.RemoveAll(h => h >= Items.Count);
        return true;
    }

    public void Clear()
    {
        Items.Clear();
        Index = -1;
        _history.Clear();
    }

    /// <summary>Lompat ke indeks tertentu (klik di tampilan antrean).</summary>
    public string? JumpTo(int index)
    {
        if (index < 0 || index >= Items.Count) return null;
        if (Index >= 0 && Index != index) _history.Add(Index);
        Index = index;
        return Current;
    }

    /// <summary>
    /// Lagu berikutnya manual. Di ujung antrean: repeat All/Off
    /// sama-sama membungkus (tombol Berikutnya selalu jalan, pola
    /// pemutar lama); yang membedakan hanya OnEnded.
    /// </summary>
    public string? Next()
    {
        if (Items.Count == 0) return null;
        if (Index >= 0) _history.Add(Index);
        Index = PickNextIndex(wrap: true);
        return Current;
    }

    public string? Previous()
    {
        if (Items.Count == 0) return null;
        if (_history.Count > 0)
        {
            Index = _history[^1];
            _history.RemoveAt(_history.Count - 1);
            return Current;
        }
        Index = (Index - 1 + Items.Count) % Items.Count;
        return Current;
    }

    /// <summary>
    /// Lagu selesai sendiri: Repeat One = putar ulang lagu ini;
    /// Repeat All = lanjut membungkus; Off = lanjut sampai ujung
    /// lalu berhenti (null). Shuffle selalu lanjut (tidak berhenti
    /// di ujung) kecuali Repeat Off dan semua sudah pernah diputar
    /// dalam riwayat — disederhanakan: shuffle+Off berhenti sesudah
    /// Items.Count lagu beruntun.
    /// </summary>
    public string? OnEnded()
    {
        if (Items.Count == 0 || Index < 0) return null;
        if (Repeat == MusicRepeatMode.One) return Current;
        if (Shuffle)
        {
            if (Repeat == MusicRepeatMode.Off
                && _history.Count >= Items.Count - 1)
                return null;
            return Next();
        }
        if (Index + 1 < Items.Count)
        {
            _history.Add(Index);
            Index++;
            return Current;
        }
        if (Repeat == MusicRepeatMode.All)
        {
            _history.Add(Index);
            Index = 0;
            return Current;
        }
        return null;
    }

    private int PickNextIndex(bool wrap)
    {
        if (Shuffle && Items.Count > 1)
        {
            int next;
            do { next = _random.Next(Items.Count); } while (next == Index);
            return next;
        }
        var candidate = Index + 1;
        if (candidate >= Items.Count) candidate = wrap ? 0 : Items.Count - 1;
        return candidate;
    }
}

/// <summary>
/// Keputusan sleep timer murni: hitung mundur menit, berhenti
/// (jeda) saat habis. UI menjalankan DispatcherTimer 1 detik dan
/// memanggil Tick; sisa &lt;= 10 detik = fase fade volume.
/// </summary>
public sealed class SleepTimerPlan
{
    public int TotalSeconds { get; private set; }
    public int RemainingSeconds { get; private set; }
    public bool Active => RemainingSeconds > 0;
    public bool Fading => Active && RemainingSeconds <= 10;

    public void Start(int minutes)
    {
        TotalSeconds = Math.Max(0, minutes) * 60;
        RemainingSeconds = TotalSeconds;
    }

    public void Cancel() => RemainingSeconds = 0;

    /// <summary>True tepat pada detik habis (UI menjeda pemutar).</summary>
    public bool Tick()
    {
        if (!Active) return false;
        RemainingSeconds--;
        return RemainingSeconds == 0;
    }

    /// <summary>Faktor volume fade 1.0 → 0.0 pada 10 detik terakhir.</summary>
    public double VolumeFactor =>
        !Active ? 1.0
        : RemainingSeconds > 10 ? 1.0
        : RemainingSeconds / 10.0;

    public string Label => !Active ? "Sleep timer: mati"
        : $"Sleep timer: {RemainingSeconds / 60}:{RemainingSeconds % 60:00} lagi";
}
