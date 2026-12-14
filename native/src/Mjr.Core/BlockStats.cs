using System.Text.Json;

namespace Mjr.Core;

/// <summary>Satu request pelacak yang diblokir tracking protection
/// Ketat (v0.8.8, port BlockStats iOS).</summary>
public sealed record BlockStatEvent(DateTime Date, string TrackerHost, string SiteHost);

/// <summary>
/// Statistik blokir pelacak (port BlockStatsStore iOS): JSON di
/// AppData (mjr-block-stats.json), maks 5000 kejadian terakhir.
/// Hanya terisi saat Perlindungan pelacakan Ketat nyala — mode
/// Standar tidak memblokir, jadi tidak ada yang dihitung (jujur).
/// </summary>
public static class BlockStatsStore
{
    public const int MaxEvents = 5000;
    private static readonly object Lock = new();
    private static readonly JsonSerializerOptions JsonOptions = new();

    private static string StorePath =>
        Path.Combine(DownloadPaths.AppDataFolder, "mjr-block-stats.json");

    public static List<BlockStatEvent> Load()
    {
        try
        {
            if (!File.Exists(StorePath)) return [];
            return JsonSerializer.Deserialize<List<BlockStatEvent>>(
                File.ReadAllText(StorePath), JsonOptions) ?? [];
        }
        catch
        {
            return [];
        }
    }

    public static void Record(string trackerHost, string siteHost)
    {
        if (string.IsNullOrWhiteSpace(trackerHost)) return;
        lock (Lock)
        {
            var events = Load();
            events.Add(new BlockStatEvent(
                DateTime.UtcNow,
                trackerHost.Trim().ToLowerInvariant(),
                (siteHost ?? "").Trim().ToLowerInvariant()));
            if (events.Count > MaxEvents)
                events.RemoveRange(0, events.Count - MaxEvents);
            try
            {
                Directory.CreateDirectory(DownloadPaths.AppDataFolder);
                File.WriteAllText(StorePath,
                    JsonSerializer.Serialize(events, JsonOptions));
            }
            catch { }
        }
    }

    public static int CountSince(int days)
    {
        var cutoff = DateTime.UtcNow.AddDays(-days);
        return Load().Count(e => e.Date >= cutoff);
    }

    public static List<(string Host, int Count)> TopTrackers(int days, int take = 5)
    {
        var cutoff = DateTime.UtcNow.AddDays(-days);
        return Load()
            .Where(e => e.Date >= cutoff)
            .GroupBy(e => e.TrackerHost)
            .Select(g => (g.Key, g.Count()))
            .OrderByDescending(x => x.Item2)
            .Take(take)
            .ToList();
    }

    public static List<(string Host, int Count)> TopSites(int days, int take = 5)
    {
        var cutoff = DateTime.UtcNow.AddDays(-days);
        return Load()
            .Where(e => e.Date >= cutoff && e.SiteHost.Length > 0)
            .GroupBy(e => e.SiteHost)
            .Select(g => (g.Key, g.Count()))
            .OrderByDescending(x => x.Item2)
            .Take(take)
            .ToList();
    }

    public static void Clear()
    {
        lock (Lock)
        {
            try { File.Delete(StorePath); } catch { }
        }
    }
}
