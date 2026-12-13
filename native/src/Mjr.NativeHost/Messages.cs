using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace Mjr.NativeHost;

/// <summary>Opsi JSON bersama host: nama field camelCase seperti yang
/// dikirim ekstensi upstream; pembacaan tidak peka huruf besar/kecil
/// dan mengabaikan field yang tidak dikenal (ekstensi versi baru boleh
/// mengirim field tambahan tanpa mematahkan host lama).</summary>
public static class HostJson
{
    public static readonly JsonSerializerOptions ReadOptions = new()
    {
        PropertyNameCaseInsensitive = true,
    };

    public static readonly JsonSerializerOptions WriteOptions = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public static HostMessage? ParseMessage(byte[] json)
    {
        try
        {
            return JsonSerializer.Deserialize<HostMessage>(json, ReadOptions);
        }
        catch
        {
            return null;
        }
    }

    public static byte[] ToJsonBytes(Reply reply) =>
        JsonSerializer.SerializeToUtf8Bytes(reply, WriteOptions);
}

/// <summary>
/// Satu pesan dari ekstensi. Meniru struct Message upstream
/// (crates/nmhost/src/main.rs, serde rename_all camelCase, default
/// untuk semua field) dengan penyesuaian seminimal mungkin: semua
/// field upstream dipertahankan namanya supaya ekstensi yang di-port
/// dari upstream dapat berbicara tanpa perubahan skema; tidak ada
/// field MJR baru di pesan ini. Field kompleks yang belum dipakai
/// host (cookieJar, googleAccount) tetap di-parse agar tidak hilang
/// dari validasi, tetapi TIDAK pernah ditulis ke file job/log
/// (lihat JobQueue: cookie tidak disimpan di disk).
/// </summary>
public sealed class HostMessage
{
    [JsonPropertyName("rules")] public bool Rules { get; set; }
    [JsonPropertyName("hello")] public bool Hello { get; set; }
    [JsonPropertyName("v")] public string? V { get; set; }
    [JsonPropertyName("url")] public string Url { get; set; } = string.Empty;
    [JsonPropertyName("referrer")] public string? Referrer { get; set; }
    [JsonPropertyName("pageUrl")] public string? PageUrl { get; set; }
    [JsonPropertyName("cookies")] public string? Cookies { get; set; }
    [JsonPropertyName("cookieJar")] public List<JsonNode>? CookieJar { get; set; }
    [JsonPropertyName("googleAccount")] public GoogleAccountIn? GoogleAccount { get; set; }
    [JsonPropertyName("userAgent")] public string? UserAgent { get; set; }
    [JsonPropertyName("brands")] public List<string> Brands { get; set; } = new();
    [JsonPropertyName("filename")] public string? Filename { get; set; }
    [JsonPropertyName("nameGuessed")] public bool NameGuessed { get; set; }
    [JsonPropertyName("finalUrl")] public string? FinalUrl { get; set; }
    [JsonPropertyName("size")] public long? Size { get; set; }
    [JsonPropertyName("mime")] public string? Mime { get; set; }
    [JsonPropertyName("post")] public string? Post { get; set; }
    [JsonPropertyName("postType")] public string? PostType { get; set; }
    [JsonPropertyName("private")] public bool Private { get; set; }
    [JsonPropertyName("proxy")] public string? Proxy { get; set; }
    [JsonPropertyName("proxyPac")] public string? ProxyPac { get; set; }
    [JsonPropertyName("proxyLogin")] public bool ProxyLogin { get; set; }
    [JsonPropertyName("explicit")] public bool Explicit { get; set; }
    [JsonPropertyName("panel")] public bool Panel { get; set; }
    [JsonPropertyName("video")] public bool Video { get; set; }
    [JsonPropertyName("src")] public string? Src { get; set; }
    [JsonPropertyName("title")] public string? Title { get; set; }
    [JsonPropertyName("direct")] public bool Direct { get; set; }
    [JsonPropertyName("part")] public int? Part { get; set; }
    [JsonPropertyName("showDownload")] public string? ShowDownload { get; set; }
    [JsonPropertyName("showSite")] public string? ShowSite { get; set; }
    [JsonPropertyName("hideSite")] public string? HideSite { get; set; }
    [JsonPropertyName("openOptions")] public bool OpenOptions { get; set; }
    [JsonPropertyName("page")] public string? Page { get; set; }
    [JsonPropertyName("links")] public List<string> Links { get; set; } = new();
    [JsonPropertyName("linksPart")] public LinksPart? LinksPart { get; set; }
    [JsonPropertyName("pageImages")] public List<string> PageImages { get; set; } = new();
    [JsonPropertyName("excludeSite")] public string? ExcludeSite { get; set; }
    [JsonPropertyName("includeSite")] public string? IncludeSite { get; set; }
    [JsonPropertyName("open")] public bool Open { get; set; }
    [JsonPropertyName("declined")] public Notice? Declined { get; set; }
    [JsonPropertyName("videoLookup")] public LookupAsk? VideoLookup { get; set; }
    [JsonPropertyName("videoPoll")] public PollAsk? VideoPoll { get; set; }
    [JsonPropertyName("videoPick")] public PickAsk? VideoPick { get; set; }
    [JsonPropertyName("fetchedWith")] public FetchedWith FetchedWith { get; set; } = new();
    [JsonPropertyName("subs")] public List<SubIn> Subs { get; set; } = new();
    [JsonPropertyName("recent")] public RecentAsk? Recent { get; set; }
    [JsonPropertyName("downloadAct")] public RecentAct? DownloadAct { get; set; }
}

/// <summary>Header yang dikirim browser bersama sebuah stream (meniru FetchedWith upstream).</summary>
public sealed class FetchedWith
{
    [JsonPropertyName("referer")] public string? Referer { get; set; }
    [JsonPropertyName("origin")] public string? Origin { get; set; }

    /// <summary>Referer untuk src yang diambil dari page (meniru FetchedWith::referer).</summary>
    public string? RefererFor(string? src, string page) =>
        src == null ? null : UrlRules.WebHeader(Referer) ?? page;

    /// <summary>Origin yang dikirim browser bersama src, bila ada (meniru FetchedWith::origin).</summary>
    public string? OriginFor(string? src) =>
        src == null ? null : UrlRules.WebHeader(Origin);
}

/// <summary>Subtitle eksternal yang dikirim ekstensi (meniru SubIn upstream).</summary>
public sealed class SubIn
{
    [JsonPropertyName("url")] public string Url { get; set; } = string.Empty;
    [JsonPropertyName("lang")] public string? Lang { get; set; }
    [JsonPropertyName("name")] public string? Name { get; set; }
    [JsonPropertyName("ext")] public string? Ext { get; set; }
    [JsonPropertyName("referer")] public string? Referer { get; set; }
    [JsonPropertyName("origin")] public string? Origin { get; set; }
}

/// <summary>Akun Google yang dipakai tab YouTube (meniru mdm_ipc::GoogleAccount; hanya di-parse, tidak disimpan).</summary>
public sealed class GoogleAccountIn
{
    [JsonPropertyName("authUser")] public int AuthUser { get; set; }
    [JsonPropertyName("pageId")] public string? PageId { get; set; }
}

/// <summary>Bagian dari daftar link yang terlalu panjang untuk satu pesan (meniru mdm_ipc::LinksPart).</summary>
public sealed class LinksPart
{
    [JsonPropertyName("batch")] public int Batch { get; set; }
    [JsonPropertyName("index")] public int Index { get; set; }
    [JsonPropertyName("count")] public int Count { get; set; }

    /// <summary>
    /// Validitas defensif MJR (bentuk persis LinksPart::valid upstream
    /// TIDAK sempat dibaca langsung — lihat README/utang): bagian
    /// yang tidak masuk akal ditolak supaya daftar tidak setengah
    /// dirakit oleh app.
    /// </summary>
    public bool IsValid() => Count > 0 && Index >= 0 && Index < Count && Batch >= 0;
}

/// <summary>Pemberitahuan unduhan yang diserahkan ke browser (meniru Notice upstream).</summary>
public sealed class Notice
{
    [JsonPropertyName("why")] public string Why { get; set; } = string.Empty;
    [JsonPropertyName("site")] public string Site { get; set; } = string.Empty;
    [JsonPropertyName("name")] public string Name { get; set; } = string.Empty;
}

/// <summary>Permintaan quality menu: cari kualitas video ini (meniru LookupAsk upstream).</summary>
public sealed class LookupAsk
{
    [JsonPropertyName("page")] public string Page { get; set; } = string.Empty;
    [JsonPropertyName("src")] public string? Src { get; set; }
    [JsonPropertyName("title")] public string? Title { get; set; }
    [JsonPropertyName("referrer")] public string? Referrer { get; set; }
    [JsonPropertyName("storeId")] public string? StoreId { get; set; }
    [JsonPropertyName("silent")] public bool Silent { get; set; }
}

/// <summary>Permintaan quality menu: bagaimana pencarian token ini berjalan (meniru PollAsk upstream).</summary>
public sealed class PollAsk
{
    [JsonPropertyName("token")] public string Token { get; set; } = string.Empty;
}

/// <summary>Permintaan quality menu: unduh pilihan ini (meniru PickAsk upstream).</summary>
public sealed class PickAsk
{
    [JsonPropertyName("token")] public string Token { get; set; } = string.Empty;
    [JsonPropertyName("choice")] public int Choice { get; set; }
    [JsonPropertyName("storeId")] public string? StoreId { get; set; }
    [JsonPropertyName("subLang")] public string? SubLang { get; set; }
    [JsonPropertyName("subAuto")] public bool? SubAuto { get; set; }
}

/// <summary>
/// Permintaan daftar unduhan popup toolbar (meniru mdm_ipc::RecentAsk).
/// Bentuk persis field upstream (filter/search/limit/have/px, dari
/// dokumentasi main.rs) dipertahankan; `have` diterima sebagai daftar
/// node JSON apa pun supaya id angka maupun string tidak mematahkan
/// parse pesan.
/// </summary>
public sealed class RecentAsk
{
    [JsonPropertyName("filter")] public string? Filter { get; set; }
    [JsonPropertyName("search")] public string? Search { get; set; }
    [JsonPropertyName("limit")] public int? Limit { get; set; }
    [JsonPropertyName("have")] public List<JsonNode> Have { get; set; } = new();
    [JsonPropertyName("px")] public int? Px { get; set; }
}

/// <summary>Aksi popup terhadap satu unduhan (meniru mdm_ipc::RecentAct). Id diterima sebagai node JSON (angka/string).</summary>
public sealed class RecentAct
{
    [JsonPropertyName("act")] public string Act { get; set; } = string.Empty;
    [JsonPropertyName("id")] public JsonNode? Id { get; set; }

    public string IdText => Id?.ToJsonString() ?? string.Empty;
}

/// <summary>Jawaban host ke ekstensi. Meniru struct Reply upstream
/// (serde rename_all camelCase, field opsional di-skip bila null).
/// Filosofi fallback: field `why` hanya berisi nilai yang dikenal
/// ekstensi upstream (not-running, too-large, refused, options);
/// jawaban tak dikenal/gagal harus membuat ekstensi kembali ke
/// perilaku browser, bukan error keras — dispatcher tidak pernah
/// melempar ke serve loop.</summary>
public sealed class Reply
{
    [JsonPropertyName("ok")] public bool Ok { get; set; }
    [JsonPropertyName("error")] public string? Error { get; set; }
    [JsonPropertyName("why")] public string? Why { get; set; }
    [JsonPropertyName("version")] public string? Version { get; set; }
    [JsonPropertyName("types")] public string? Types { get; set; }
    [JsonPropertyName("capture")] public bool? Capture { get; set; }
    [JsonPropertyName("excludedSites")] public string? ExcludedSites { get; set; }
    [JsonPropertyName("excludedAddresses")] public List<string>? ExcludedAddresses { get; set; }
    [JsonPropertyName("opened")] public bool? Opened { get; set; }
    [JsonPropertyName("minKb")] public ulong? MinKb { get; set; }
    [JsonPropertyName("captureOff")] public string? CaptureOff { get; set; }
    [JsonPropertyName("torrents")] public bool? Torrents { get; set; }
    [JsonPropertyName("magnets")] public bool? Magnets { get; set; }
    [JsonPropertyName("declined")] public string? Declined { get; set; }
    [JsonPropertyName("videoLookup")] public bool? VideoLookup { get; set; }
    [JsonPropertyName("lookup")] public VideoLookupAnswer? Lookup { get; set; }
    [JsonPropertyName("compact")] public bool? Compact { get; set; }
    [JsonPropertyName("full")] public bool? Full { get; set; }
    [JsonPropertyName("scale")] public int? Scale { get; set; }
    [JsonPropertyName("recent")] public RecentAnswer? Recent { get; set; }
    [JsonPropertyName("act")] public RecentActAnswer? Act { get; set; }
    [JsonPropertyName("appState")] public string? AppState { get; set; }

    public static Reply Done() => new() { Ok = true };

    public static Reply LookupReply(VideoLookupAnswer answer) => new() { Ok = true, Lookup = answer };

    public static Reply Failed(string why, string error) => new() { Why = why, Error = error };
}

/// <summary>Status jawaban quality menu (meniru modul lookup upstream di crates/ipc/src/api.rs).</summary>
public static class LookupStates
{
    public const string Pending = "pending";
    public const string Ready = "ready";
    public const string Failed = "failed";
    public const string List = "list";
    public const string Busy = "busy";
    public const string Off = "off";
    public const string Gone = "gone";
    public const string UseWindow = "use-window";
    public const string Started = "started";
    public const string Queued = "queued";
    public const string Sent = "sent";

    /// <summary>Alasan failed.</summary>
    public const string NoYtdlp = "no-ytdlp";
    public const string NoChoices = "no-choices";
    public const string Error = "error";
}

/// <summary>Jawaban quality menu (meniru VideoLookupAnswer upstream, api.rs).</summary>
public sealed class VideoLookupAnswer
{
    [JsonPropertyName("state")] public string State { get; set; } = string.Empty;
    [JsonPropertyName("token")] public string? Token { get; set; }
    [JsonPropertyName("title")] public string? Title { get; set; }
    [JsonPropertyName("choices")] public List<VideoChoice> Choices { get; set; } = new();
    [JsonPropertyName("reason")] public string? Reason { get; set; }
    [JsonPropertyName("message")] public string? Message { get; set; }
    [JsonPropertyName("notice")] public VideoNotice? Notice { get; set; }
    [JsonPropertyName("subtitles")] public List<VideoSubtitle> Subtitles { get; set; } = new();
    [JsonPropertyName("defaultSub")] public string? DefaultSub { get; set; }

    public static VideoLookupAnswer Of(string state) => new() { State = state };

    public static VideoLookupAnswer Failed(string reason, string? message) => new()
    {
        State = LookupStates.Failed,
        Reason = reason,
        Message = message,
    };
}

/// <summary>Satu kualitas di quality menu (meniru VideoChoice upstream, api.rs).</summary>
public sealed class VideoChoice
{
    [JsonPropertyName("label")] public string Label { get; set; } = string.Empty;
    [JsonPropertyName("ext")] public string Ext { get; set; } = string.Empty;
    [JsonPropertyName("size")] public ulong? Size { get; set; }
    [JsonPropertyName("audio")] public bool Audio { get; set; }
    [JsonPropertyName("height")] public int? Height { get; set; }
    [JsonPropertyName("fps")] public int? Fps { get; set; }
    [JsonPropertyName("kbps")] public int? Kbps { get; set; }
    [JsonPropertyName("original")] public bool Original { get; set; }
    [JsonPropertyName("codec")] public string? Codec { get; set; }
    [JsonPropertyName("range")] public string? Range { get; set; }
    [JsonPropertyName("approx")] public bool Approx { get; set; }
    [JsonPropertyName("compatible")] public bool Compatible { get; set; }
    [JsonPropertyName("language")] public string? Language { get; set; }
    [JsonPropertyName("silent")] public bool Silent { get; set; }
}

/// <summary>Subtitle yang ditawarkan quality menu (meniru VideoSubtitle upstream).</summary>
public sealed class VideoSubtitle
{
    [JsonPropertyName("code")] public string Code { get; set; } = string.Empty;
    [JsonPropertyName("label")] public string Label { get; set; } = string.Empty;
    [JsonPropertyName("automatic")] public bool Automatic { get; set; }
}

/// <summary>Catatan quality menu (meniru VideoNotice upstream).</summary>
public sealed class VideoNotice
{
    [JsonPropertyName("text")] public string Text { get; set; } = string.Empty;
    [JsonPropertyName("link")] public string Link { get; set; } = string.Empty;
    [JsonPropertyName("url")] public string Url { get; set; } = string.Empty;
}

/// <summary>Jawaban daftar unduhan popup (meniru RecentAnswer upstream, api.rs; bentuk MJR, lihat RecentStore).</summary>
public sealed class RecentAnswer
{
    [JsonPropertyName("downloads")] public List<RecentDownload> Downloads { get; set; } = new();
    [JsonPropertyName("counts")] public RecentCounts Counts { get; set; } = new();
    [JsonPropertyName("running")] public int Running { get; set; }
    [JsonPropertyName("speed")] public long Speed { get; set; }
    [JsonPropertyName("icons")] public Dictionary<string, string> Icons { get; set; } = new();
    [JsonPropertyName("share")] public bool Share { get; set; }
}

/// <summary>Hitungan per filter popup (meniru RecentCounts upstream).</summary>
public sealed class RecentCounts
{
    [JsonPropertyName("all")] public int All { get; set; }
    [JsonPropertyName("running")] public int Running { get; set; }
    [JsonPropertyName("done")] public int Done { get; set; }
    [JsonPropertyName("failed")] public int Failed { get; set; }
}

/// <summary>Satu unduhan di daftar popup (meniru DownloadInfo upstream, subset yang bisa dibaca MJR dari file).</summary>
public sealed class RecentDownload
{
    [JsonPropertyName("id")] public string Id { get; set; } = string.Empty;
    [JsonPropertyName("file")] public string File { get; set; } = string.Empty;
    [JsonPropertyName("url")] public string Url { get; set; } = string.Empty;
    [JsonPropertyName("path")] public string Path { get; set; } = string.Empty;
    [JsonPropertyName("status")] public string Status { get; set; } = string.Empty;
    [JsonPropertyName("size")] public long? Size { get; set; }
    [JsonPropertyName("downloaded")] public long Downloaded { get; set; }
    [JsonPropertyName("speed")] public long Speed { get; set; }
    [JsonPropertyName("added")] public string? Added { get; set; }
    [JsonPropertyName("category")] public string Category { get; set; } = string.Empty;
    [JsonPropertyName("error")] public string? Error { get; set; }
    [JsonPropertyName("icon")] public string? Icon { get; set; }
}

/// <summary>Jawaban aksi popup (meniru RecentActAnswer upstream: done + why).</summary>
public sealed class RecentActAnswer
{
    [JsonPropertyName("done")] public bool Done { get; set; }
    [JsonPropertyName("why")] public string? Why { get; set; }
}
