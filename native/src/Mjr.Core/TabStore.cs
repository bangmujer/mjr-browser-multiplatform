using System.Text.Json;
using System.Text.Json.Nodes;

namespace Mjr.Core;

/// <summary>Rekaman satu tab untuk file persistensi (port Android TabStore.kt Batch C, port iOS SavedBrowserTab).</summary>
public sealed record SavedTabRecord(
    string Id,
    string Title,
    string Url,
    string? GroupId,
    long LastUsedAtUnixMs,
    bool IsIncognito = false,
    bool IsPinned = false);

/// <summary>Sesi tab tersimpan: daftar tab + id tab yang sedang aktif.</summary>
public sealed record SavedTabSession(IReadOnlyList<SavedTabRecord> Tabs, string? ActiveTabId);

/// <summary>
/// Persistensi tab browser desktop (port Android TabStore.kt Batch C,
/// port iOS saveTabs/loadSavedTabs). Format berversi di
/// `mjr-browser-tabs.json` (folder data app, pola yang sama seperti
/// HistoryStore):
/// `{"version":1,"activeTabId":"...","tabs":[{"id","title","url","groupId","lastUsedAt"}]}`
///
/// Yang disimpan HANYA id/judul/URL/grup/waktu — TIDAK PERNAH state
/// WebView/CEF (state runtime, bukan format disk yang aman; memuat
/// ulang URL segar saat restore adalah pendekatan jujur yang sama
/// seperti iOS: tab dipulihkan lalu reload segar, riwayat
/// back/forward tidak dipulihkan). Tab halaman awal (URL kosong) dan
/// tab incognito tidak disimpan — pengaman ganda di
/// <see cref="Serialize"/>: dibuang di sini, apa pun yang dikirim
/// pemanggil. File rusak / versi tak dikenal = default aman (daftar
/// kosong), bukan crash; field yang hilang dibaca toleran sehingga
/// file lama tetap terbaca.
/// </summary>
public static class TabStore
{
    public const int Version = 1;
    public const string FileName = "mjr-browser-tabs.json";
    private const string LegacyFileName = "mdm-browser-tabs.json";

    /// <summary>Batas tab tidak aktif (port iOS/Android: 21 hari tidak dipakai).</summary>
    public static readonly TimeSpan InactiveAfter = TimeSpan.FromDays(21);

    /// <summary>Benar bila tab bukan tab aktif dan sudah lewat batas tidak aktif.</summary>
    public static bool IsInactive(long lastUsedAtUnixMs, bool isActive, DateTimeOffset? now = null)
    {
        if (isActive) return false;
        var at = DateTimeOffset.FromUnixTimeMilliseconds(Math.Max(0, lastUsedAtUnixMs));
        return (now ?? DateTimeOffset.UtcNow) - at > InactiveAfter;
    }

    /// <summary>Hari penuh sejak <paramref name="lastUsedAtUnixMs"/> (untuk label "Terakhir dibuka …").</summary>
    public static long DaysAgo(long lastUsedAtUnixMs, DateTimeOffset? now = null)
    {
        var diff = (now ?? DateTimeOffset.UtcNow) - DateTimeOffset.FromUnixTimeMilliseconds(Math.Max(0, lastUsedAtUnixMs));
        return Math.Max(0, (long)diff.TotalDays);
    }

    /// <summary>Serialisasi sesi. Pengaman ganda: tab incognito dan tab tanpa URL dibuang di sini.</summary>
    public static string Serialize(IReadOnlyList<SavedTabRecord> records, string? activeTabId)
    {
        var arr = new JsonArray();
        foreach (var r in records)
        {
            if (r.IsIncognito) continue;
            if (string.IsNullOrWhiteSpace(r.Url)) continue;
            arr.Add(new JsonObject
            {
                ["id"] = r.Id,
                ["title"] = r.Title,
                ["url"] = r.Url,
                ["groupId"] = r.GroupId == null ? null : JsonValue.Create(r.GroupId),
                ["lastUsedAt"] = r.LastUsedAtUnixMs,
                ["pinned"] = r.IsPinned,
            });
        }
        var obj = new JsonObject
        {
            ["version"] = Version,
            ["activeTabId"] = activeTabId == null ? null : JsonValue.Create(activeTabId),
            ["tabs"] = arr,
        };
        return obj.ToJsonString();
    }

    /// <summary>Parse teks file. Menerima objek berversi maupun array polos (legacy Android).</summary>
    public static SavedTabSession Parse(string text)
    {
        try
        {
            var trimmed = text.Trim();
            if (trimmed.Length == 0) return new SavedTabSession(Array.Empty<SavedTabRecord>(), null);
            var node = JsonNode.Parse(trimmed);
            if (node is JsonArray plain) return new SavedTabSession(ParseArray(plain), null);
            if (node is not JsonObject obj) return new SavedTabSession(Array.Empty<SavedTabRecord>(), null);
            if (obj["tabs"] is not JsonArray arr) return new SavedTabSession(Array.Empty<SavedTabRecord>(), null);
            var active = obj["activeTabId"]?.GetValue<string>();
            if (string.IsNullOrWhiteSpace(active)) active = null;
            return new SavedTabSession(ParseArray(arr), active);
        }
        catch
        {
            return new SavedTabSession(Array.Empty<SavedTabRecord>(), null);
        }
    }

    private static List<SavedTabRecord> ParseArray(JsonArray arr)
    {
        var list = new List<SavedTabRecord>();
        foreach (var n in arr)
        {
            if (n is not JsonObject o) continue;
            var url = o["url"]?.GetValue<string>() ?? "";
            if (string.IsNullOrWhiteSpace(url)) continue;
            var lastUsed = o["lastUsedAt"]?.GetValue<long>() ?? 0;
            if (lastUsed <= 0) lastUsed = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            var groupId = o["groupId"]?.GetValue<string>();
            if (string.IsNullOrWhiteSpace(groupId)) groupId = null;
            var id = o["id"]?.GetValue<string>() ?? "";
            if (string.IsNullOrWhiteSpace(id)) id = Guid.NewGuid().ToString();
            list.Add(new SavedTabRecord(
                id,
                o["title"]?.GetValue<string>() ?? url,
                url,
                groupId,
                lastUsed,
                IsIncognito: false,
                IsPinned: o["pinned"]?.GetValue<bool>() ?? false));
        }
        return list;
    }

    /// <summary>Muat sesi tersimpan (migrasi sekali jalan dari nama file lama v0.8.0).</summary>
    public static SavedTabSession Load()
    {
        try
        {
            var path = DownloadPaths.ResolveDataPath(FileName, LegacyFileName);
            if (!File.Exists(path)) return new SavedTabSession(Array.Empty<SavedTabRecord>(), null);
            return Parse(File.ReadAllText(path));
        }
        catch
        {
            return new SavedTabSession(Array.Empty<SavedTabRecord>(), null);
        }
    }

    /// <summary>Simpan sesi. Gagal tulis = tab tetap di memori; sesi berikutnya mulai segar.</summary>
    public static void Save(IReadOnlyList<SavedTabRecord> records, string? activeTabId)
    {
        try
        {
            Directory.CreateDirectory(DownloadPaths.AppDataFolder);
            var path = Path.Combine(DownloadPaths.AppDataFolder, FileName);
            File.WriteAllText(path, Serialize(records, activeTabId));
            DownloadPaths.DeleteLegacyDataFile(LegacyFileName);
        }
        catch
        {
            // Gagal tulis bukan alasan app crash.
        }
    }
}
