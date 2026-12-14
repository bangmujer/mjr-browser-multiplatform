namespace Mjr.Core;

/// <summary>Aksi massal multi-select halaman Unduhan (port iOS).</summary>
public enum BatchDownloadAction
{
    Pause, Resume, Cancel, RemoveFromList, RetryFromScratch,
}

/// <summary>
/// Logika murni aksi unduhan lanjutan: multi-select, retry from
/// scratch, gabung audio dari detail. UI tinggal menjalankan
/// rencana ini ke DownloadManager yang sudah ada — tidak ada
/// perilaku baru yang disembunyikan di sini.
/// </summary>
public static class DownloadBatchOps
{
    /// <summary>
    /// Saring job terpilih yang sah untuk satu aksi (mis. Pause hanya
    /// untuk yang sedang Downloading/Queued; Resume hanya
    /// Paused/Failed). Urutan dipertahankan.
    /// </summary>
    public static List<DownloadJob> Applicable(
        BatchDownloadAction action, IEnumerable<DownloadJob> selected) =>
        selected.Where(job => action switch
        {
            BatchDownloadAction.Pause =>
                job.Status is DownloadStatus.Downloading or DownloadStatus.Queued,
            BatchDownloadAction.Resume =>
                job.Status is DownloadStatus.Paused or DownloadStatus.Failed,
            BatchDownloadAction.RetryFromScratch =>
                job.Status is DownloadStatus.Paused or DownloadStatus.Failed
                    or DownloadStatus.Completed,
            BatchDownloadAction.Cancel =>
                job.Status != DownloadStatus.Completed,
            BatchDownloadAction.RemoveFromList => true,
            _ => false,
        }).ToList();

    /// <summary>
    /// Rencana retry from scratch: file parsial + .part segmen +
    /// .enc MEGA yang harus dihapus sebelum Resume, supaya engine
    /// benar-benar mulai dari 0 (bukan resume prefix lama).
    /// </summary>
    public static List<string> RetryFromScratchFiles(DownloadJob job)
    {
        var files = new List<string>();
        if (string.IsNullOrEmpty(job.FilePath)) return files;
        files.Add(job.FilePath);
        files.Add(job.FilePath + ".enc");
        // .part0..part59 (maks 60 koneksi) — hapus yang ada saja di UI.
        for (var i = 0; i < 60; i++)
            files.Add(job.FilePath + $".part{i}");
        return files;
    }

    /// <summary>
    /// Pasangan gabung audio dari detail: job video Completed +
    /// job audio Completed lain. Mengembalikan null bila tidak sah
    /// (belum selesai, file hilang, atau keduanya audio/video sama).
    /// </summary>
    public static (DownloadJob Video, DownloadJob Audio)? MergePairFromDetail(
        DownloadJob first, DownloadJob second, Func<string, bool> fileExists)
    {
        if (first.Id == second.Id) return null;
        if (first.Status != DownloadStatus.Completed
            || second.Status != DownloadStatus.Completed)
            return null;
        if (string.IsNullOrEmpty(first.FilePath)
            || string.IsNullOrEmpty(second.FilePath)
            || !fileExists(first.FilePath)
            || !fileExists(second.FilePath))
            return null;
        var firstIsAudio = IsAudio(first);
        var secondIsAudio = IsAudio(second);
        if (firstIsAudio == secondIsAudio) return null;
        return firstIsAudio ? (second, first) : (first, second);
    }

    private static bool IsAudio(DownloadJob job)
    {
        var ext = (job.Ext ?? "").Trim().TrimStart('.').ToLowerInvariant();
        if (ext.Length == 0 && !string.IsNullOrEmpty(job.FilePath))
            ext = Path.GetExtension(job.FilePath).TrimStart('.').ToLowerInvariant();
        return ext is "m4a" or "mp3" or "aac" or "opus" or "ogg"
            or "wav" or "flac" or "weba";
    }
}
