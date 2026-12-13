using System.Text.Json;

namespace Mjr.Core;

/// <summary>
/// Forensik dalam (ronde 2, item F6d) — cerminan C# dari
/// ForensicTimeline.kt / ResourceTimingEntry. Logika murni: parse
/// snapshot Resource Timing + ringkasan timeline dari event `net`
/// yang sudah terekam. UI desktop untuk menampilkannya (tombol
/// snapshot di ForensicsWindow/ForensicsDialog) masih berutang —
/// parser + ringkasan ini tidak diklaim sebagai UI.
/// </summary>
public sealed record ResourceTimingEntry(
    string Name, string InitiatorType, double DurationMs, long TransferSize, double StartTimeMs)
{
    public const string SnapshotScript =
        "JSON.stringify(performance.getEntriesByType('resource').slice(-50).map(function(e){return {name:e.name,initiatorType:e.initiatorType,duration:e.duration,transferSize:e.transferSize||0,startTime:e.startTime};}))";

    public static List<ResourceTimingEntry> ParseResourceTimings(string? json)
    {
        var out_ = new List<ResourceTimingEntry>();
        if (string.IsNullOrWhiteSpace(json)) return out_;
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Array) return out_;
            foreach (var el in doc.RootElement.EnumerateArray())
            {
                if (el.ValueKind != JsonValueKind.Object) continue;
                out_.Add(new ResourceTimingEntry(
                    el.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "",
                    el.TryGetProperty("initiatorType", out var it) ? it.GetString() ?? "" : "",
                    el.TryGetProperty("duration", out var d) && d.TryGetDouble(out var dv) ? dv : 0,
                    el.TryGetProperty("transferSize", out var t) && t.TryGetInt64(out var tv) ? tv : 0,
                    el.TryGetProperty("startTime", out var s) && s.TryGetDouble(out var sv) ? sv : 0));
            }
        }
        catch { return new List<ResourceTimingEntry>(); }
        return out_;
    }
}

public sealed record ForensicTimelineSummary(
    int TotalNetEvents,
    Dictionary<string, int> ByStatusClass,
    List<(string Host, int Count)> ByHost,
    List<(string Url, long Ms)> Slowest,
    long TotalMs);

public static class ForensicTimeline
{
    public static ForensicTimelineSummary Summarize(IReadOnlyList<ForensicEvent> events)
    {
        var net = events.Where(e => e.Kind == "net").ToList();
        var byStatus = new Dictionary<string, int>();
        var hosts = new Dictionary<string, int>();
        long totalMs = 0;
        foreach (var e in net)
        {
            var status = e.Status < 0 ? 0 : e.Status;
            var cls = status switch
            {
                0 => "0",
                >= 200 and <= 299 => "2xx",
                >= 300 and <= 399 => "3xx",
                >= 400 and <= 499 => "4xx",
                >= 500 and <= 599 => "5xx",
                _ => "lain",
            };
            byStatus[cls] = byStatus.TryGetValue(cls, out var c) ? c + 1 : 1;
            var host = Uri.TryCreate(e.Url, UriKind.Absolute, out var uri) && !string.IsNullOrEmpty(uri.Host)
                ? uri.Host : "(relatif)";
            hosts[host] = hosts.TryGetValue(host, out var hc) ? hc + 1 : 1;
            totalMs += e.Ms < 0 ? 0 : e.Ms;
        }
        var slowest = net
            .OrderByDescending(e => e.Ms)
            .Take(5)
            .Select(e => (e.Url, (long)(e.Ms < 0 ? 0 : e.Ms)))
            .ToList();
        return new ForensicTimelineSummary(
            net.Count, byStatus,
            hosts.OrderByDescending(kv => kv.Value).Select(kv => (kv.Key, kv.Value)).ToList(),
            slowest, totalMs);
    }
}
