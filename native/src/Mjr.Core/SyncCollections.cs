using System.Text.Json;
using System.Text.Json.Nodes;

namespace Mjr.Core;

/// <summary>
/// Additive first-time sync for data shared by iOS, Android and desktop.
/// Remote wins when an item already exists; deletions are not propagated.
/// Read Swift Codable and legacy desktop formats; write iOS-compatible wire format.
/// </summary>
public static class SyncCollections
{
    public static readonly string[] Names = { "bookmarks", "reading-list", "history" };
    private static readonly DateTime AppleEpoch = new(2001, 1, 1, 0, 0, 0, DateTimeKind.Utc);
    public sealed record Item(string Id, string Title, string Url, DateTime Date, bool Read);
    private static string String(JsonObject o, params string[] keys) =>
        keys.Select(k => o[k]).OfType<JsonValue>().Select(v => v.TryGetValue<string>(out var s) ? s : null)
            .FirstOrDefault(x => x != null) ?? "";
    public static List<Item> Parse(string collection, string json)
    {
        var arr = JsonNode.Parse(json) as JsonArray ?? throw new InvalidDataException("Invalid sync collection: " + collection);
        var list = new List<Item>();
        foreach (var n in arr)
        {
            if (n is not JsonObject o) throw new InvalidDataException("Invalid item in " + collection);
            var url = String(o, "Url", "url", "urlString");
            if (!Uri.TryCreate(url, UriKind.Absolute, out var u) || (u.Scheme != "http" && u.Scheme != "https"))
                continue;
            var id = String(o, "Id", "id");
            if (!Guid.TryParse(id, out var guid)) guid = Guid.NewGuid();
            var date = DateTime.UnixEpoch;
            if (DateTime.TryParse(String(o, "Date", "date"), out var parsed)) date = parsed.ToUniversalTime();
            else if (o["VisitedAtUnixMs"] is JsonValue ms && ms.TryGetValue<long>(out var epoch))
                date = DateTimeOffset.FromUnixTimeMilliseconds(epoch).UtcDateTime;
            else if (o["Date"] is JsonValue upper && upper.TryGetValue<double>(out var unix))
                date = DateTime.UnixEpoch.AddMilliseconds(unix);
            else if (o["date"] is JsonValue lower && lower.TryGetValue<double>(out var apple))
                date = AppleEpoch.AddSeconds(apple);
            var read = (o["Read"] ?? o["read"]) is JsonValue rv && rv.TryGetValue<bool>(out var r) && r;
            list.Add(new Item(guid.ToString(), String(o, "Title", "title"), url, date, read));
        }
        return list;
    }
    public static string Encode(string collection, IEnumerable<Item> items) =>
        collection switch
        {
            "reading-list" => JsonSerializer.Serialize(items.Select(i => new { id = i.Id, title = i.Title, urlString = i.Url, date = (i.Date - AppleEpoch).TotalSeconds, read = i.Read })),
            "history" => JsonSerializer.Serialize(items.Select(i => new { i.Id, i.Title, i.Url, VisitedAtUnixMs = new DateTimeOffset(i.Date.ToUniversalTime()).ToUnixTimeMilliseconds() })),
            _ => JsonSerializer.Serialize(items.Select(i => new { i.Id, i.Title, i.Url })),
        };
    public static List<Item> Merge(string collection, IEnumerable<Item> remote, IEnumerable<Item> local)
    {
        var combined = remote.Concat(local);
        return collection == "history"
            ? combined.DistinctBy(i => i.Id).OrderBy(i => i.Date).TakeLast(BrowserHistoryStore.MaxEntries).ToList()
            : combined.DistinctBy(i => i.Url).ToList();
    }
    public static List<Item> Local(string collection) => collection switch
    {
        "bookmarks" => MjrSettings.Load().Bookmarks.Select(i => new Item(i.Id, i.Title, i.Url, DateTime.UnixEpoch, false)).ToList(),
        "reading-list" => ReadingListStore.Load().Select(i => new Item(i.Id,i.Title,i.Url,i.Date.ToUniversalTime(),i.Read)).ToList(),
        "history" => BrowserHistoryStore.Load().Select(i => new Item(i.Id,i.Title,i.Url,i.Date.ToUniversalTime(),false)).ToList(),
        _ => throw new ArgumentException("Unknown collection"),
    };
    public static void Apply(string collection, List<Item> items)
    {
        switch (collection)
        {
            case "bookmarks":
                var s = MjrSettings.Load(); s.Bookmarks = items.Select(i => new Bookmark(i.Id,i.Title,i.Url)).ToList(); s.Save(); break;
            case "reading-list":
                ReadingListStore.Save(items.Select(i => new ReadingListItem(i.Id,i.Title,i.Url,i.Date,i.Read)).ToList()); break;
            case "history":
                BrowserHistoryStore.Save(items.Select(i => new BrowserHistoryEntry(i.Id,i.Title,i.Url,i.Date)).ToList()); break;
        }
    }

    private static readonly SemaphoreSlim SyncLock = new(1, 1);
    public static string ToLocalTheme(string? value) => value switch
    {
        "premiumDark" or "premium-dark" => "premium-dark",
        "premiumLight" or "premium-light" => "premium-light",
        _ => "system",
    };
    private static string WireTheme(string value) => ToLocalTheme(value) switch
    {
        "premium-dark" => "premiumDark",
        "premium-light" => "premiumLight",
        _ => "system",
    };

    public static async Task RunAsync(MjrSync.Client client, CancellationToken ct = default)
    {
        await SyncLock.WaitAsync(ct);
        try
        {
            // Account-scoped known versions; never reuse the versions of a different endpoint/token.
            var fingerprint = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
                System.Text.Encoding.UTF8.GetBytes(client.Endpoint + "\n" + client.Token)));
            var key = "mjr_sync_versions_" + fingerprint;
            var known = JsonSerializer.Deserialize<Dictionary<string, long>>(SecretStore.Get(key) ?? "{}") ?? new();
            var remote = new Dictionary<string, (List<Item> Items, long Version)>();
            foreach (var name in Names)
            {
                var old = await client.PullAsync(name, ct);
                remote[name] = old is { } value ? (Parse(name, value.Plaintext), value.Version) : (new List<Item>(), 0L);
            }
            // Authenticate settings too before sending any changes.
            var settings = await client.PullAsync("settings", ct);
            var remoteSettings = settings is { } setting
                ? JsonNode.Parse(setting.Plaintext) as JsonObject ?? throw new InvalidDataException("Settings sync rusak.")
                : new JsonObject();
            void Remember(string name, long version)
            {
                if (version > 0) { known[name] = version; SecretStore.Set(key, JsonSerializer.Serialize(known)); }
            }
            foreach (var name in Names)
            {
                var old = remote[name];
                var local = Local(name);
                var previous = known.GetValueOrDefault(name);
                if (previous > 0 && old.Version > previous)
                {
                    // Same conflict rule as iOS: newer remote version takes precedence.
                    Apply(name, old.Items); Remember(name, old.Version); continue;
                }
                var merged = previous > 0 && old.Version == previous ? local : Merge(name, old.Items, local);
                if (!await client.PushAsync(name, Encode(name, merged), old.Version, ct))
                    throw new InvalidOperationException("Konflik sync " + name + " — ulangi sync.");
                if (Local(name).SequenceEqual(local)) Apply(name, merged);
                Remember(name, client.LastPushedVersion);
            }
            var settingsVersion = settings?.Version ?? 0;
            var knownSettings = known.GetValueOrDefault("settings");
            if (settingsVersion > knownSettings && remoteSettings["ThemeVariant"] is JsonValue remoteTheme &&
                remoteTheme.TryGetValue<string>(out var theme))
            {
                var local = MjrSettings.Load();
                local.ThemeVariant = ToLocalTheme(theme);
                local.Save();
                Remember("settings", settingsVersion);
            }
            else
            {
                remoteSettings["ThemeVariant"] = WireTheme(MjrSettings.Load().ThemeVariant);
                if (!await client.PushAsync("settings", remoteSettings.ToJsonString(), settingsVersion, ct))
                    throw new InvalidOperationException("Konflik sync settings — ulangi sync.");
                Remember("settings", client.LastPushedVersion);
            }
        }
        finally { SyncLock.Release(); }
    }
}
