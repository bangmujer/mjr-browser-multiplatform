using System.Text.Json;

namespace Mjr.NativeHost;

/// <summary>
/// Pembaca daftar unduhan terbaru dari store MJR yang sudah ada
/// (antrean + riwayat JSON), untuk menjawab pesan `recent` popup
/// toolbar tanpa membangunkan/menjalankan app.
///
/// Format yang dibaca (defensif, semua field opsional):
/// - Antrean: mjr_download_queue.json (nama lama mdm_download_queue.json),
///   array objek DownloadJob (Id/Title/Url/Ext/Size/Status/FilePath/
///   Received/CreatedAt/PlatformLabel/Error; Status dapat berupa nama
///   enum "Queued/Downloading/Paused/Completed/Failed" atau angka).
/// - Riwayat: finallink_history.json, array HistoryItem
///   (Title/Url/Path/Size/Date/Platform).
///
/// Bila tidak ada file yang dapat dibaca, jawabannya adalah daftar
/// kosong dengan appState "off" (jujur: tidak ada app yang berjalan
/// yang menjawab) — ekstensi lalu memakai fallback-nya sendiri,
/// bukan error keras. Ikon: host tidak menyediakan ikon tipe file
/// (dictionary kosong); `share`: false (host tidak membuka share
/// sheet). Kecepatan total: 0 (tidak ada app berjalan yang mengukur).
/// </summary>
public static class RecentStore
{
    /// <summary>Batas atas item yang dikembalikan (meniru RECENT_MAX upstream yang tidak sempat dibaca; 50 adalah batas defensif MJR).</summary>
    public const int MaxItems = 50;

    /// <summary>Bangun jawaban recent dari file store di folder kandidat (kanonis dulu).</summary>
    public static RecentAnswer LoadRecent(RecentAsk? ask)
    {
        var downloads = new List<RecentDownload>();
        try
        {
            downloads.AddRange(LoadQueue());
            downloads.AddRange(LoadHistory());
        }
        catch
        {
            downloads = new List<RecentDownload>();
        }

        return BuildAnswer(downloads, ask);
    }

    /// <summary>Bangun jawaban recent dari daftar yang sudah dimuat (untuk pengujian).</summary>
    public static RecentAnswer BuildAnswer(IReadOnlyList<RecentDownload> all, RecentAsk? ask)
    {
        var filter = ask?.Filter?.Trim().ToLowerInvariant() ?? string.Empty;
        var words = (ask?.Search ?? string.Empty)
            .ToLowerInvariant()
            .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
            .ToList();
        var limit = ask?.Limit is { } wanted ? Math.Clamp(wanted, 1, MaxItems) : 20;

        var runningTotal = all.Count(d =>
            string.Equals(d.Status, "Downloading", StringComparison.Ordinal));

        var matching = all
            .Where(d => words.All(word =>
                d.File.ToLowerInvariant().Contains(word, StringComparison.Ordinal)
                || d.Url.ToLowerInvariant().Contains(word, StringComparison.Ordinal)))
            .ToList();

        var counts = new RecentCounts { All = matching.Count };
        foreach (var download in matching)
        {
            switch (download.Status)
            {
                case "Downloading":
                    counts.Running++;
                    break;
                case "Complete":
                    counts.Done++;
                    break;
                case "Error":
                    counts.Failed++;
                    break;
            }
        }

        var filtered = matching.Where(d => filter switch
        {
            "running" => string.Equals(d.Status, "Downloading", StringComparison.Ordinal),
            "done" => string.Equals(d.Status, "Complete", StringComparison.Ordinal),
            "failed" => string.Equals(d.Status, "Error", StringComparison.Ordinal),
            _ => true,
        });

        // Terbaru dulu: Added (ISO) menurun; yang tanpa tanggal memakai
        // urutan file apa adanya (stabil, tidak ditebak).
        var ordered = filtered
            .Select((download, index) => (download, index))
            .OrderByDescending(pair => pair.download.Added, StringComparer.Ordinal)
            .ThenBy(pair => pair.index)
            .Select(pair => pair.download)
            .Take(limit)
            .ToList();

        return new RecentAnswer
        {
            Downloads = ordered,
            Counts = counts,
            Running = runningTotal,
            Speed = 0,
            Icons = new Dictionary<string, string>(),
            Share = false,
        };
    }

    private static string? FirstExisting(params string[] names) =>
        HostConstants.FindFirstExistingFile(names);

    private static List<RecentDownload> LoadQueue()
    {
        var result = new List<RecentDownload>();
        var path = FirstExisting(HostConstants.QueueFileName, "mdm_download_queue.json");
        if (path == null) return result;

        using var document = JsonDocument.Parse(File.ReadAllText(path));
        if (document.RootElement.ValueKind != JsonValueKind.Array) return result;

        foreach (var item in document.RootElement.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object) continue;
            var title = GetString(item, "Title", "title") ?? "file";
            var ext = GetString(item, "Ext", "ext") ?? string.Empty;
            var file = title;
            if (ext.Length != 0 && !file.EndsWith("." + ext, StringComparison.OrdinalIgnoreCase))
            {
                file = file + "." + ext;
            }

            var status = MapQueueStatus(GetStatusText(item));
            result.Add(new RecentDownload
            {
                Id = GetString(item, "Id", "id") ?? Guid.NewGuid().ToString("N"),
                File = file,
                Url = GetString(item, "Url", "url") ?? string.Empty,
                Path = GetString(item, "FilePath", "filePath") ?? string.Empty,
                Status = status,
                Size = GetLong(item, "Size", "size"),
                Downloaded = GetLong(item, "Received", "received") ?? 0,
                Speed = GetLong(item, "SpeedBps", "speedBps") ?? 0,
                Added = GetString(item, "CreatedAt", "createdAt"),
                Category = GetString(item, "PlatformLabel", "platformLabel") ?? string.Empty,
                Error = GetString(item, "Error", "error"),
            });
        }

        return result;
    }

    private static List<RecentDownload> LoadHistory()
    {
        var result = new List<RecentDownload>();
        var path = FirstExisting(HostConstants.HistoryFileName);
        if (path == null) return result;

        using var document = JsonDocument.Parse(File.ReadAllText(path));
        if (document.RootElement.ValueKind != JsonValueKind.Array) return result;

        foreach (var item in document.RootElement.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object) continue;
            var title = GetString(item, "Title", "title") ?? "file";
            result.Add(new RecentDownload
            {
                Id = Guid.NewGuid().ToString("N"),
                File = title,
                Url = GetString(item, "Url", "url") ?? string.Empty,
                Path = GetString(item, "Path", "path") ?? string.Empty,
                Status = "Complete",
                Size = GetLong(item, "Size", "size"),
                Downloaded = GetLong(item, "Size", "size") ?? 0,
                Added = GetString(item, "Date", "date"),
                Category = GetString(item, "Platform", "platform") ?? string.Empty,
            });
        }

        return result;
    }

    private static string MapQueueStatus(string? statusText)
    {
        // DownloadStatus MJR: Queued=0, Downloading=1, Paused=2, Completed=3, Failed=4.
        // Bentuk upstream (RecentAnswer): Queued/Downloading/Stopped/Complete/Error.
        return statusText?.Trim() switch
        {
            "Downloading" or "1" => "Downloading",
            "Paused" or "2" or "Stopped" => "Stopped",
            "Completed" or "3" or "Complete" => "Complete",
            "Failed" or "4" or "Error" => "Error",
            _ => "Queued",
        };
    }

    private static string? GetStatusText(JsonElement item)
    {
        foreach (var name in new[] { "Status", "status" })
        {
            if (!item.TryGetProperty(name, out var value)) continue;
            if (value.ValueKind == JsonValueKind.String) return value.GetString();
            if (value.ValueKind == JsonValueKind.Number) return value.GetRawText();
        }

        return null;
    }

    private static string? GetString(JsonElement item, params string[] names)
    {
        foreach (var name in names)
        {
            if (item.TryGetProperty(name, out var value)
                && value.ValueKind == JsonValueKind.String)
            {
                return value.GetString();
            }
        }

        return null;
    }

    private static long? GetLong(JsonElement item, params string[] names)
    {
        foreach (var name in names)
        {
            if (!item.TryGetProperty(name, out var value)) continue;
            if (value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var number))
            {
                return number;
            }
        }

        return null;
    }
}
