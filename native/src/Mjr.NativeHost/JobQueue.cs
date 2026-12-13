using System.Text.Json;
using System.Text.Json.Serialization;

namespace Mjr.NativeHost;

/// <summary>Jenis job ekstensi yang ditulis ke folder antrean.</summary>
public static class JobKinds
{
    public const string Download = "download";
    public const string Links = "links";
    public const string Video = "video";
    public const string Menu = "menu";
}

/// <summary>
/// Satu job untuk MJR Browser, ditulis sebagai satu file JSON di folder
/// antrean. Skema ini BARU untuk MJR (tidak ada padanannya di file
/// antrean MJR hari ini) — app MJR (pekerjaan agent lain) yang
/// membaca folder ini wajib memakai field-field di bawah ini, dan
/// menghapus/memindahkan file job setelah diproses supaya tidak
/// diproses dua kali. Field cookie ADA di sini atas keputusan user
/// (2026-12-13): nilai header Cookie browser ditulis ke file job
/// supaya unduhan yang butuh login jalan, dan watcher app WAJIB
/// menghapus file job bercookie sesudah diproses (tidak dipindah ke
/// done/failed) supaya cookie tidak tinggal di disk. Cookie tidak
/// pernah dicatat ke log. Tidak ada rahasia lain yang ditulis: post
/// body form diteruskan apa adanya karena diperlukan untuk mengulang
/// POST (seperti upstream), dan proxy/PAC diteruskan karena
/// diperlukan app untuk memakai proxy browser.
/// </summary>
public sealed class ExtensionJob
{
    [JsonPropertyName("id")] public string Id { get; set; } = Guid.NewGuid().ToString("N");
    [JsonPropertyName("kind")] public string Kind { get; set; } = string.Empty;
    [JsonPropertyName("createdAtUtc")] public string CreatedAtUtc { get; set; } = DateTimeOffset.UtcNow.ToString("o");
    [JsonPropertyName("browser")] public string Browser { get; set; } = string.Empty;
    [JsonPropertyName("url")] public string? Url { get; set; }
    [JsonPropertyName("finalUrl")] public string? FinalUrl { get; set; }
    [JsonPropertyName("filename")] public string? Filename { get; set; }
    [JsonPropertyName("referrer")] public string? Referrer { get; set; }
    [JsonPropertyName("pageUrl")] public string? PageUrl { get; set; }
    [JsonPropertyName("size")] public long? Size { get; set; }
    [JsonPropertyName("mime")] public string? Mime { get; set; }
    [JsonPropertyName("post")] public string? Post { get; set; }
    [JsonPropertyName("postType")] public string? PostType { get; set; }
    [JsonPropertyName("private")] public bool Private { get; set; }
    [JsonPropertyName("explicit")] public bool Explicit { get; set; }
    [JsonPropertyName("hasCookies")] public bool HasCookies { get; set; }
    [JsonPropertyName("cookies")] public string? Cookies { get; set; }
    [JsonPropertyName("userAgent")] public string? UserAgent { get; set; }
    [JsonPropertyName("proxy")] public string? Proxy { get; set; }
    [JsonPropertyName("proxyPac")] public string? ProxyPac { get; set; }
    [JsonPropertyName("proxyLogin")] public bool ProxyLogin { get; set; }
    [JsonPropertyName("title")] public string? Title { get; set; }
    [JsonPropertyName("src")] public string? Src { get; set; }
    [JsonPropertyName("direct")] public bool Direct { get; set; }
    [JsonPropertyName("part")] public int? Part { get; set; }
    [JsonPropertyName("links")] public List<string>? Links { get; set; }
    [JsonPropertyName("linksPart")] public LinksPart? LinksPart { get; set; }
    [JsonPropertyName("pageImages")] public List<string>? PageImages { get; set; }
    [JsonPropertyName("subs")] public List<SubIn>? Subs { get; set; }
    [JsonPropertyName("fetchedReferer")] public string? FetchedReferer { get; set; }
    [JsonPropertyName("fetchedOrigin")] public string? FetchedOrigin { get; set; }
    [JsonPropertyName("menuAction")] public string? MenuAction { get; set; }
    [JsonPropertyName("menuTarget")] public string? MenuTarget { get; set; }
    [JsonPropertyName("menuPage")] public string? MenuPage { get; set; }
    [JsonPropertyName("browserHandoff")] public bool BrowserHandoff { get; set; }
}

/// <summary>Abstraksi penulisan job, supaya dispatcher dapat diuji tanpa menyentuh disk.</summary>
public interface IJobSink
{
    /// <summary>Tulis job secara atomik; kembalikan path file akhir.</summary>
    string WriteJob(ExtensionJob job);
}

/// <summary>Penulis job ke folder antrean (satu file per job, tulis atomik via file temp + pindah).</summary>
public sealed class FileJobSink : IJobSink
{
    private readonly string _folder;

    public FileJobSink(string folder)
    {
        _folder = folder;
    }

    public string WriteJob(ExtensionJob job)
    {
        ArgumentNullException.ThrowIfNull(job);
        Directory.CreateDirectory(_folder);

        var json = JsonSerializer.Serialize(job, new JsonSerializerOptions
        {
            WriteIndented = true,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        });

        // Nama file hanya dari kind + stempel + GUID: tidak ada bagian
        // yang berasal dari input browser (anti path traversal).
        for (var attempt = 0; attempt < 10; attempt++)
        {
            var fileName = $"{job.Kind}-{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}-{Guid.NewGuid():N}.json";
            var finalPath = Path.Combine(_folder, fileName);
            if (File.Exists(finalPath)) continue;

            var tempPath = finalPath + ".tmp";
            File.WriteAllText(tempPath, json);
            try
            {
                File.Move(tempPath, finalPath);
            }
            finally
            {
                try
                {
                    if (File.Exists(tempPath)) File.Delete(tempPath);
                }
                catch
                {
                    // Best effort.
                }
            }

            return finalPath;
        }

        throw new IOException("Tidak dapat membuat nama file job yang unik di folder antrean.");
    }
}

/// <summary>Pabrik job dari pesan browser (meniru to_command / video_command / links_command upstream, dalam bentuk file).</summary>
public static class JobBuilder
{
    private static string? NonEmpty(string? value) =>
        string.IsNullOrEmpty(value) ? null : value;

    private static string? CleanPageUrl(string? pageUrl) =>
        pageUrl != null
        && (pageUrl.StartsWith("http://", StringComparison.Ordinal)
            || pageUrl.StartsWith("https://", StringComparison.Ordinal))
        && pageUrl.Length <= UrlRules.PageMax
            ? pageUrl
            : null;

    private static void FillCommon(ExtensionJob job, HostMessage message, string browser)
    {
        job.Browser = browser;
        job.Referrer = NonEmpty(message.Referrer);
        job.PageUrl = CleanPageUrl(message.PageUrl);
        job.Size = message.Size is > 0 ? message.Size : null;
        job.Mime = NonEmpty(message.Mime);
        job.Private = message.Private;
        job.Explicit = message.Explicit;
        job.HasCookies = !string.IsNullOrEmpty(message.Cookies)
            || (message.CookieJar is { Count: > 0 });
        // Cookie header diteruskan apa adanya (keputusan user
        // 2026-12-13); watcher app menghapus file job ini sesudah
        // diproses. CookieJar terstruktur tidak diteruskan di v1 —
        // header cookies di atas adalah jalur utamanya.
        job.Cookies = NonEmpty(message.Cookies);
        job.UserAgent = message.UserAgent;
        job.Proxy = UrlRules.BrowserProxy(message.Proxy);
        job.ProxyPac = message.ProxyPac is { Length: > 0 } pac
            && pac.Length <= UrlRules.PacMax
            && pac.Contains("FindProxyForURL", StringComparison.Ordinal)
                ? pac
                : null;
        job.ProxyLogin = message.ProxyLogin;
    }

    /// <summary>Job unduhan tunggal (meniru to_command upstream).</summary>
    public static ExtensionJob DownloadJob(HostMessage message, string browser)
    {
        // Nama browser tanpa folder; nama tebakan alamat (nameGuessed)
        // tidak dipakai sebagai nama file (meniru to_command).
        string? name = null;
        if (!message.NameGuessed && message.Filename != null)
        {
            var last = message.Filename.Split('\\', '/').LastOrDefault();
            if (!string.IsNullOrEmpty(last)) name = last;
        }

        var job = new ExtensionJob
        {
            Kind = JobKinds.Download,
            Url = message.Url,
            FinalUrl = NonEmpty(message.FinalUrl) is { } final && final != message.Url ? final : null,
            Filename = name,
            Post = message.Post,
            PostType = message.Post == null ? null : NonEmpty(message.PostType),
            Title = UrlRules.CleanTitle(message.Title),
            BrowserHandoff = !message.Explicit,
        };
        FillCommon(job, message, browser);
        return job;
    }

    /// <summary>Job daftar link menu klik-kanan (meniru links_command upstream).</summary>
    public static ExtensionJob LinksJob(
        HostMessage message, string browser, List<string> downloadableLinks, List<string> pageImages)
    {
        var job = new ExtensionJob
        {
            Kind = JobKinds.Links,
            Url = NonEmpty(message.Url),
            Links = downloadableLinks,
            LinksPart = message.LinksPart,
            PageImages = pageImages,
            BrowserHandoff = !message.Explicit,
        };
        FillCommon(job, message, browser);
        // Untuk job link, url/referrer/cookies datang dari konteks page;
        // referrer sudah diisi FillCommon dari message.Referrer.
        return job;
    }

    /// <summary>Job video dari tombol unduhan (meniru video_command upstream).</summary>
    public static ExtensionJob VideoJob(HostMessage message, string browser)
    {
        var src = message.Src is { } candidate
            && (candidate.StartsWith("http://", StringComparison.Ordinal)
                || candidate.StartsWith("https://", StringComparison.Ordinal))
                ? candidate
                : null;
        var direct = message.Direct && src != null;

        string? referer = src != null
            ? message.FetchedWith.RefererFor(src, message.Url)
            : NonEmpty(message.Referrer);
        var origin = message.FetchedWith.OriginFor(src);

        var job = new ExtensionJob
        {
            Kind = JobKinds.Video,
            Url = message.Url,
            Src = src,
            Title = UrlRules.CleanTitle(message.Title),
            Direct = direct,
            Mime = direct ? NonEmpty(message.Mime) : null,
            Part = direct ? null : message.Part,
            FetchedReferer = referer,
            FetchedOrigin = origin,
            Subs = UrlRules.CleanSubs(message.Subs, message.Url),
            BrowserHandoff = !message.Explicit,
        };
        FillCommon(job, message, browser);
        job.Referrer = referer;
        if (!direct) job.Mime = null;
        return job;
    }

    /// <summary>Job perintah menu/panel (hideSite/showSite/showDownload/openOptions/open/exclude/include).</summary>
    public static ExtensionJob MenuJob(HostMessage message, string browser, string action, string? target, string? page)
    {
        var job = new ExtensionJob
        {
            Kind = JobKinds.Menu,
            Url = NonEmpty(message.Url),
            MenuAction = action,
            MenuTarget = target,
            MenuPage = page,
        };
        FillCommon(job, message, browser);
        return job;
    }
}
