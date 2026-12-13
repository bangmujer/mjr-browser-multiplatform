using System.Text;
using Mjr.NativeHost;

namespace Mjr.NativeHost.Tests;

/// <summary>
/// Harness uji murni tanpa framework/jaringan untuk Mjr.NativeHost.
/// Dijalankan sebagai console app: mencetak PASS/FAIL per pemeriksaan
/// dan mengembalikan 1 bila ada yang gagal. Semua pengujian memakai
/// folder temp sendiri dan tidak menyentuh folder data sungguhan
/// (kecuali uji RecentStore yang memakai override MJR_HOST_DATA_DIR
/// dan mengembalikannya sesudah selesai).
/// </summary>
public static class Program
{
    private static int _passed;
    private static int _failed;

    public static int Main()
    {
        FramingTests();
        MessageParsingTests();
        CaptureTests();
        SeenTests();
        JobTests();
        RecentTests();
        DispatcherTests();

        Console.WriteLine($"Mjr.NativeHost.Tests: {_passed} passed, {_failed} failed.");
        return _failed == 0 ? 0 : 1;
    }

    private static void Expect(bool condition, string name)
    {
        if (condition)
        {
            _passed++;
            Console.WriteLine("PASS " + name);
        }
        else
        {
            _failed++;
            Console.WriteLine("FAIL " + name);
        }
    }

    private static void ExpectEqual<T>(T expected, T actual, string name) =>
        Expect(EqualityComparer<T>.Default.Equals(expected, actual),
            $"{name} (expected: {expected}, actual: {actual})");

    private static string TempDir(string name)
    {
        var dir = Path.Combine(Path.GetTempPath(), "mjr-host-tests-" + name + "-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return dir;
    }

    private static HostMessage Parse(string json)
    {
        var message = HostJson.ParseMessage(Encoding.UTF8.GetBytes(json));
        Expect(message != null, "parse: " + json[..Math.Min(json.Length, 60)]);
        return message!;
    }

    // ---- Framing -----------------------------------------------------

    private static void FramingTests()
    {
        var payload = Encoding.UTF8.GetBytes("{\"ok\":true}");
        var framed = NativeFraming.Encode(payload);
        using (var stream = new MemoryStream(framed))
        {
            var read = NativeFraming.ReadMessage(stream);
            Expect(read.Kind == NativeReadKind.Message, "framing: round-trip kind");
            Expect(read.Bytes.SequenceEqual(payload), "framing: round-trip bytes");
            var eof = NativeFraming.ReadMessage(stream);
            Expect(eof.Kind == NativeReadKind.EndOfInput, "framing: EOF after message");
        }

        Expect(framed[0] == 11 && framed[1] == 0 && framed[2] == 0 && framed[3] == 0,
            "framing: header is u32 little-endian");

        using (var empty = new MemoryStream(Array.Empty<byte>()))
        {
            Expect(NativeFraming.ReadMessage(empty).Kind == NativeReadKind.EndOfInput,
                "framing: empty stream is end of input");
        }

        using (var partialHeader = new MemoryStream(new byte[] { 0x05, 0x00 }))
        {
            Expect(NativeFraming.ReadMessage(partialHeader).Kind == NativeReadKind.EndOfInput,
                "framing: partial header is end of input");
        }

        var tooLarge = new byte[HostConstants.MaxMessage + 1];
        Array.Fill(tooLarge, (byte)'x');
        var framedLarge = NativeFraming.Encode(tooLarge);
        using (var stream = new MemoryStream(framedLarge))
        {
            var read = NativeFraming.ReadMessage(stream);
            Expect(read.Kind == NativeReadKind.TooLarge, "framing: oversize reported as too-large");
            ExpectEqual(HostConstants.MaxMessage + 1, read.DeclaredLength, "framing: oversize declared length");
            Expect(stream.Position == stream.Length, "framing: oversize payload drained");
        }

        var partialBody = NativeFraming.Encode(Encoding.UTF8.GetBytes("hello"));
        using (var stream = new MemoryStream(partialBody.Take(partialBody.Length - 2).ToArray()))
        {
            var threw = false;
            try { NativeFraming.ReadMessage(stream); }
            catch (IOException) { threw = true; }
            Expect(threw, "framing: partial body throws");
        }
    }

    // ---- Parsing pesan ----------------------------------------------

    private static void MessageParsingTests()
    {
        var message = Parse(
            "{\"rules\":true,\"url\":\"https://x.test/a.zip\",\"userAgent\":\"UA\",\"brands\":[\"Brave\"]," +
            "\"v\":\"1.2.3\",\"size\":123,\"private\":true,\"unknownFutureField\":{\"x\":1}," +
            "\"videoLookup\":{\"page\":\"https://x.test/v\",\"src\":\"https://x.test/v.mp4\"}}");
        Expect(message.Rules, "parse: rules flag");
        ExpectEqual("https://x.test/a.zip", message.Url, "parse: url");
        ExpectEqual("Brave", message.Brands[0], "parse: brands");
        ExpectEqual("1.2.3", message.V, "parse: version");
        ExpectEqual(123L, message.Size, "parse: size");
        Expect(message.Private, "parse: private flag");
        Expect(message.VideoLookup != null && message.VideoLookup.Page == "https://x.test/v",
            "parse: nested videoLookup");

        var notice = Parse(
            "{\"declined\":{\"why\":\"site-access\",\"site\":\"y.test\",\"name\":\"b.zip\"},\"userAgent\":\"UA\"}");
        Expect(notice.Declined != null && notice.Declined.Why == "site-access",
            "parse: declined notice");

        Expect(HostJson.ParseMessage(Encoding.UTF8.GetBytes("{not json")) == null,
            "parse: invalid JSON returns null");
        Expect(HostJson.ParseMessage(Encoding.UTF8.GetBytes("[]")) == null,
            "parse: JSON array returns null");
    }

    // ---- Aturan capture ----------------------------------------------

    private static void CaptureTests()
    {
        var rules = new CaptureRules();
        Expect(rules.AutoType("model.Q4_K_M.gguf"), "capture: default takes gguf model");
        Expect(!rules.AutoType("photo.jpg"), "capture: default leaves jpg to browser");
        Expect(rules.Captures("Google Chrome"), "capture: default captures all browsers");
        Expect(rules.TakesTorrents(), "capture: undecided torrent handler takes torrents");
        Expect(rules.TakesMagnets(), "capture: undecided torrent handler takes magnets");

        var excluded = new CaptureRules { ExcludedSites = "example.com *.wide.test" };
        ExpectEqual(Declined.Site, excluded.Accepts("https://www.example.com/a.zip", "a.zip", "Google Chrome", null),
            "capture: listed site takes subdomains");
        ExpectEqual(Declined.Site, excluded.Accepts("https://dl.files.example.com:8443/a.zip", "a.zip", "Google Chrome", null),
            "capture: listed site with port");
        Expect(excluded.Accepts("https://badexample.com/a.zip", "a.zip", "Google Chrome", null) == null,
            "capture: badexample is not the listed site");
        ExpectEqual(Declined.Site, excluded.Accepts("https://cdn.files.test/a.zip", "a.zip", "Google Chrome", "https://www.example.com/downloads"),
            "capture: excluded page decides for CDN file");
        Expect(excluded.Accepts("https://cdn.files.test/a.zip", "a.zip", "Google Chrome", "https://other.test/page") == null,
            "capture: unlisted page allows CDN file");

        var small = new CaptureRules { CaptureMinKb = 50 };
        Expect(small.TooSmall(2048), "capture: too small under minimum");
        Expect(!small.TooSmall(0), "capture: unknown/zero size is not too small");
        Expect(!small.TooSmall(null), "capture: missing size is not too small");
        Expect(!small.TooSmall(50 * 1024), "capture: exactly minimum is not too small");

        var panel = new CaptureRules { VideoPanelSites = "*.example.com tube.test" };
        Expect(!panel.PanelOn("https://www.example.com/v", null, "Google Chrome"),
            "capture: panel hidden on listed site");
        Expect(panel.PanelOn("https://videos.site/watch?v=1", null, "Google Chrome"),
            "capture: panel shown elsewhere");
        panel.Browsers = new List<(string, bool)> { ("Mozilla Firefox", false) };
        Expect(!panel.PanelOn("https://videos.site/", null, "Mozilla Firefox"),
            "capture: panel off for unticked browser");
        Expect(panel.PanelOn("https://videos.site/", null, "Google Chrome"),
            "capture: panel on for other browser");

        ExpectEqual("Brave Browser", CaptureRules.BrowserNamed("UA", new[] { "Brave" }), "capture: browser_named Brave brand");
        ExpectEqual("Microsoft Edge", CaptureRules.BrowserNamed("Mozilla/5.0 Edg/141.0", Array.Empty<string>()), "capture: browser_of Edge UA");
        ExpectEqual("Mozilla Firefox", CaptureRules.BrowserNamed("Mozilla/5.0 Firefox/145.0", Array.Empty<string>()), "capture: browser_of Firefox UA");
        ExpectEqual(string.Empty, CaptureRules.BrowserNamed("SomeBot/1.0", Array.Empty<string>()), "capture: unknown UA gives empty browser");

        var torrentOff = new CaptureRules { TorrentHandler = false };
        Expect(!torrentOff.TakesTorrents(), "capture: torrent handler off does not take torrents");
        Expect(!torrentOff.TakesMagnets(), "capture: torrent handler off does not take magnets");
        var torrentSave = new CaptureRules { TorrentHandler = false, TorrentSaveFile = true };
        Expect(torrentSave.TakesTorrents(), "capture: save-file on takes torrents");
        Expect(!torrentSave.TakesMagnets(), "capture: save-file does not take magnets");
        Expect(CaptureRules.IsTorrent("https://x.test/file.torrent", "file.torrent", null),
            "capture: is_torrent by name");
        Expect(CaptureRules.IsTorrent("https://x.test/get", "file.bin", "application/x-bittorrent"),
            "capture: is_torrent by mime");

        Expect(CaptureRules.TypeListed("ZIP R0*", "a.r01"), "capture: type_listed wildcard R0*");
        Expect(!CaptureRules.TypeListed("ZIP R0*", "a.jpg"), "capture: type_listed rejects jpg");
        Expect(!CaptureRules.TypeListed("ZIP", "noextension"), "capture: type_listed needs an extension");

        ExpectEqual("example.com", CaptureRules.HostOf("https://user@WWW.Example.com.:8443/a.zip"), "capture: host_of");
        Expect(CaptureRules.PanelSiteMatches("m.youtube.co.uk", "*.youtube.*"), "capture: panel wildcard *.youtube.*");
        Expect(CaptureRules.AddressMatches("example.com/private/*", "https://example.com/private/file.zip"),
            "capture: address_matches wildcard");

        var parsed = CaptureRules.ParseSettingsJson(
            "{\"settings\":{\"auto_types\":\"ZIP PDF\",\"capture_min_kb\":50}}");
        ExpectEqual("ZIP PDF", parsed.AutoTypes, "capture: parse nested settings auto_types");
        ExpectEqual(50UL, parsed.CaptureMinKb, "capture: parse nested settings min_kb");

        var camel = CaptureRules.ParseSettingsJson(
            "{\"autoTypes\":\"ZIP\",\"captureMinKb\":7,\"advancedIntegration\":false}");
        ExpectEqual("ZIP", camel.AutoTypes, "capture: parse camelCase aliases");
        Expect(!camel.AdvancedIntegration, "capture: parse camelCase advancedIntegration");

        var broken = CaptureRules.ParseSettingsJson("{broken");
        ExpectEqual(CaptureRules.DefaultAutoTypes, broken.AutoTypes, "capture: broken JSON gives defaults");

        var empty = CaptureRules.ParseSettingsJson("{}");
        ExpectEqual(CaptureRules.DefaultAutoTypes, empty.AutoTypes, "capture: empty settings give default types");

        var upgraded = CaptureRules.ParseSettingsJson(
            "{\"auto_types\":\"3GP 7Z AAC ACE AIF APK ARJ ASF AVI BIN BZ2 EXE GZ GZIP IMG ISO LZH M4A M4V MKV MOV MP3 MP4 MPA MPE MPEG MPG MSI MSU OGG OGV PDF PLJ PPS PPT QT R0* R1* RA RAR RM RMVB SEA SIT SITX TAR TIF TIFF WAV WMA WMV Z ZIP\"}");
        ExpectEqual(CaptureRules.DefaultAutoTypes, upgraded.AutoTypes, "capture: earlier default list upgrades");
    }

    // ---- extension-seen ----------------------------------------------

    private static void SeenTests()
    {
        var parsed = ExtensionSeen.ParseSeen("Google Chrome\nMozilla Firefox\t0.2.5\n\n");
        Expect(parsed.Count == 2, "seen: parse old and new lines");
        Expect(parsed[0] == ("Google Chrome", string.Empty), "seen: old line has empty version");
        Expect(parsed[1] == ("Mozilla Firefox", "0.2.5"), "seen: new line keeps version");

        var dir = TempDir("seen");
        ExtensionSeen.MarkSeen("Brave Browser", "0.2.5", dir);
        var first = File.ReadAllText(Path.Combine(dir, "extension-seen"));
        Expect(first.Contains("Brave Browser\t0.2.5"), "seen: mark writes line");
        ExtensionSeen.MarkSeen("Brave Browser", "0.2.5", dir);
        ExpectEqual(first, File.ReadAllText(Path.Combine(dir, "extension-seen")),
            "seen: duplicate mark does not rewrite");
        ExtensionSeen.MarkSeen("Google Chrome", "0.2.5", dir);
        ExtensionSeen.MarkSeen("Brave Browser", "0.2.6", dir);
        var browsers = ExtensionSeen.SeenBrowsers(dir);
        Expect(browsers.Count == 2, "seen: two browsers recorded");
        Expect(browsers.Any(b => b.Browser == "Brave Browser" && b.Version == "0.2.6"),
            "seen: version update replaces same browser");
        Expect(ExtensionSeen.Seen(dir), "seen: seen is true after mark");
        Expect(!ExtensionSeen.Seen(TempDir("seen-empty")), "seen: seen is false without file");
        Expect(!ExtensionSeen.ValidId("STORE_ID_PENDING"), "seen: placeholder id is not valid");
        Expect(ExtensionSeen.ValidId("oogbclbbninliongijffeeggalppliok"), "seen: 32 a-p id is valid");
    }

    // ---- Job ----------------------------------------------------------

    private sealed class MemoryJobSink : IJobSink
    {
        public List<ExtensionJob> Jobs { get; } = new();

        public string WriteJob(ExtensionJob job)
        {
            Jobs.Add(job);
            return "memory://" + job.Id;
        }
    }

    private static void JobTests()
    {
        var dir = TempDir("jobs");
        var folder = Path.Combine(dir, "extension-jobs");
        var sink = new FileJobSink(folder);

        var message = Parse(
            "{\"url\":\"https://x.test/a.zip\",\"filename\":\"C:\\\\dl\\\\a.zip\"," +
            "\"cookies\":\"sid=secret-123\",\"userAgent\":\"UA\"}");
        var job = JobBuilder.DownloadJob(message, "Google Chrome");
        Expect(job.HasCookies, "job: hasCookies flag set without storing cookies");
        var path = sink.WriteJob(job);
        Expect(File.Exists(path), "job: atomic write creates file");
        var text = File.ReadAllText(path);
        Expect(!text.Contains("secret-123"), "job: cookie value never written to disk");
        Expect(!text.Contains("cookieJar"), "job: cookieJar never written to disk");
        Expect(text.Contains("\"kind\": \"download\"") || text.Contains("\"kind\":\"download\""),
            "job: file contains kind");
        Expect(Directory.GetFiles(folder, "*.tmp").Length == 0, "job: no temp file left behind");

        var secondPath = sink.WriteJob(JobBuilder.DownloadJob(message, "Google Chrome"));
        Expect(!string.Equals(path, secondPath, StringComparison.Ordinal),
            "job: unique file per job");

        var guessed = Parse(
            "{\"url\":\"https://x.test/f.zip\",\"filename\":\"f.zip\",\"nameGuessed\":true}");
        var guessedJob = JobBuilder.DownloadJob(guessed, "Google Chrome");
        Expect(guessedJob.Filename == null, "job: guessed name is not used as filename");

        var named = Parse(
            "{\"url\":\"https://x.test/get\",\"filename\":\"C:/dl/real name.zip\"}");
        var namedJob = JobBuilder.DownloadJob(named, "Google Chrome");
        ExpectEqual("real name.zip", namedJob.Filename, "job: filename basename kept");
    }

    // ---- Recent -------------------------------------------------------

    private static void RecentTests()
    {
        var downloads = new List<RecentDownload>
        {
            new() { Id = "1", File = "alpha.zip", Url = "https://x.test/alpha.zip", Status = "Downloading", Added = "2026-12-13T10:00:00Z" },
            new() { Id = "2", File = "beta.pdf", Url = "https://x.test/beta.pdf", Status = "Complete", Added = "2026-12-13T09:00:00Z" },
            new() { Id = "3", File = "gamma.zip", Url = "https://x.test/gamma.zip", Status = "Error", Added = "2026-12-13T11:00:00Z" },
        };
        var answer = RecentStore.BuildAnswer(downloads, new RecentAsk { Limit = 10 });
        ExpectEqual(3, answer.Counts.All, "recent: counts all");
        ExpectEqual(1, answer.Counts.Running, "recent: counts running");
        ExpectEqual(1, answer.Counts.Done, "recent: counts done");
        ExpectEqual(1, answer.Counts.Failed, "recent: counts failed");
        ExpectEqual(1, answer.Running, "recent: running total");
        ExpectEqual("3", answer.Downloads[0].Id, "recent: newest first");

        var searched = RecentStore.BuildAnswer(downloads, new RecentAsk { Search = "alpha" });
        ExpectEqual(1, searched.Downloads.Count, "recent: search filters");
        var filtered = RecentStore.BuildAnswer(downloads, new RecentAsk { Filter = "done" });
        ExpectEqual(1, filtered.Downloads.Count, "recent: filter done");
        ExpectEqual("2", filtered.Downloads[0].Id, "recent: filter done picks complete");
        var limited = RecentStore.BuildAnswer(downloads, new RecentAsk { Limit = 1 });
        ExpectEqual(1, limited.Downloads.Count, "recent: limit applies");

        // Baca dari file store MJR lewat override folder data.
        var dir = TempDir("recent");
        var queueJson =
            "[{\"Id\":\"q1\",\"Title\":\"queuefile\",\"Url\":\"https://x.test/q.zip\",\"Ext\":\"zip\"," +
            "\"Size\":100,\"Status\":\"Downloading\",\"FilePath\":\"\",\"Received\":10," +
            "\"CreatedAt\":\"2026-12-13T12:00:00Z\",\"PlatformLabel\":\"\",\"Error\":null}]";
        File.WriteAllText(Path.Combine(dir, "mjr_download_queue.json"), queueJson);
        var historyJson =
            "[{\"Title\":\"histfile\",\"Url\":\"https://x.test/h.pdf\",\"Path\":\"/tmp/h.pdf\"," +
            "\"Size\":50,\"Date\":\"2026-12-12T12:00:00Z\",\"Platform\":\"web\"}]";
        File.WriteAllText(Path.Combine(dir, "finallink_history.json"), historyJson);

        var previous = Environment.GetEnvironmentVariable(HostConstants.DataDirEnvVar);
        try
        {
            Environment.SetEnvironmentVariable(HostConstants.DataDirEnvVar, dir);
            var loaded = RecentStore.LoadRecent(new RecentAsk { Limit = 10 });
            ExpectEqual(2, loaded.Downloads.Count, "recent: loads queue plus history from files");
            Expect(loaded.Downloads.Any(d => d.File == "queuefile.zip" && d.Status == "Downloading"),
                "recent: queue item mapped");
            Expect(loaded.Downloads.Any(d => d.File == "histfile" && d.Status == "Complete"),
                "recent: history item mapped as complete");
        }
        finally
        {
            Environment.SetEnvironmentVariable(HostConstants.DataDirEnvVar, previous);
        }
    }

    // ---- Dispatcher ---------------------------------------------------

    private static HostDispatcher MakeDispatcher(
        string dataFolder, MemoryJobSink sink, IBrowserWake wake,
        Func<CaptureRules>? rulesLoader = null, List<string>? logCalls = null)
    {
        return new HostDispatcher(
            rulesLoader ?? (() => new CaptureRules()),
            _ => new RecentAnswer(),
            sink,
            wake,
            dataFolder,
            (browser, site, name, reason, isPrivate) =>
                logCalls?.Add(browser + "|" + site + "|" + name + "|" + reason + "|" + isPrivate));
    }

    private static void DispatcherTests()
    {
        var dir = TempDir("dispatch");
        var sink = new MemoryJobSink();
        var dispatcher = MakeDispatcher(dir, sink, new FakeBrowserWake(true));

        var rulesReply = dispatcher.Answer(Parse(
            "{\"rules\":true,\"userAgent\":\"Mozilla/5.0 Chrome/141.0 Safari/537.36\",\"v\":\"9.9\"}"));
        Expect(rulesReply.Ok, "dispatch: rules reply ok");
        Expect(rulesReply.Types != null && rulesReply.Types.Contains("GGUF"), "dispatch: rules reply types");
        Expect(rulesReply.Capture == true, "dispatch: rules reply capture");
        Expect(rulesReply.VideoLookup == true, "dispatch: rules reply videoLookup");
        ExpectEqual(0, sink.Jobs.Count, "dispatch: rules writes no job");
        Expect(File.Exists(Path.Combine(dir, "extension-seen")), "dispatch: any message marks seen");
        Expect(File.ReadAllText(Path.Combine(dir, "extension-seen")).Contains("Google Chrome\t9.9"),
            "dispatch: seen records browser and version");

        var unknown = dispatcher.Answer(Parse("{}"));
        Expect(!unknown.Ok && unknown.Why == "refused", "dispatch: unknown message gets safe refused reply");
        ExpectEqual(0, sink.Jobs.Count, "dispatch: unknown message writes no job");

        var logCalls = new List<string>();
        var zipOnly = MakeDispatcher(dir, sink, new FakeBrowserWake(true),
            () => new CaptureRules { AutoTypes = "ZIP" }, logCalls);
        var declined = zipOnly.Answer(Parse(
            "{\"url\":\"https://x.test/p.png\",\"filename\":\"p.png\",\"userAgent\":\"UA\"}"));
        Expect(!declined.Ok && declined.Why == "options", "dispatch: declined download why options");
        ExpectEqual("file-type", declined.Declined, "dispatch: declined download code");
        ExpectEqual(0, sink.Jobs.Count, "dispatch: declined download writes no job");
        ExpectEqual(1, logCalls.Count, "dispatch: declined download is logged once");

        var ok = dispatcher.Answer(Parse(
            "{\"url\":\"https://x.test/a.zip\",\"filename\":\"a.zip\",\"userAgent\":\"UA\"}"));
        Expect(ok.Ok, "dispatch: allowed download ok");
        ExpectEqual(1, sink.Jobs.Count, "dispatch: allowed download writes one job");
        ExpectEqual(JobKinds.Download, sink.Jobs[0].Kind, "dispatch: download job kind");
        ExpectEqual("https://x.test/a.zip", sink.Jobs[0].Url, "dispatch: download job url");

        var failing = MakeDispatcher(dir, sink, new FakeBrowserWake(false));
        var notRunning = failing.Answer(Parse(
            "{\"url\":\"https://x.test/b.zip\",\"filename\":\"b.zip\",\"userAgent\":\"UA\"}"));
        Expect(!notRunning.Ok && notRunning.Why == "not-running",
            "dispatch: wake failure answers not-running");
        ExpectEqual(1, sink.Jobs.Count, "dispatch: wake failure writes no job");

        var panelOk = dispatcher.Answer(Parse(
            "{\"panel\":true,\"url\":\"https://videos.site/watch\",\"userAgent\":\"UA\"}"));
        Expect(panelOk.Ok, "dispatch: panel allowed");
        var panelOff = dispatcher.Answer(Parse(
            "{\"panel\":true,\"url\":\"https://x.test/v\",\"referrer\":\"https://x.test/\",\"userAgent\":\"UA\"}"));
        Expect(panelOff.Ok, "dispatch: panel default on for unlisted page");

        var lookup = dispatcher.Answer(Parse(
            "{\"videoLookup\":{\"page\":\"https://videos.site/watch\",\"src\":\"https://videos.site/v.mp4\"},\"userAgent\":\"UA\"}"));
        Expect(lookup.Ok && lookup.Lookup?.State == LookupStates.UseWindow,
            "dispatch: video lookup falls back to use-window");
        ExpectEqual(1, sink.Jobs.Count, "dispatch: lookup writes no job and starts nothing");

        var poll = dispatcher.Answer(Parse("{\"videoPoll\":{\"token\":\"abc\"}}"));
        Expect(poll.Lookup?.State == LookupStates.Gone, "dispatch: poll for unknown token is gone");

        var menu = dispatcher.Answer(Parse("{\"hideSite\":\"example.com\",\"userAgent\":\"UA\"}"));
        Expect(menu.Ok, "dispatch: hideSite menu ok");
        ExpectEqual(2, sink.Jobs.Count, "dispatch: menu writes a job");
        ExpectEqual(JobKinds.Menu, sink.Jobs[1].Kind, "dispatch: menu job kind");

        var links = dispatcher.Answer(Parse(
            "{\"links\":[\"https://x.test/a.zip\",\"not-a-url\"],\"userAgent\":\"UA\"}"));
        Expect(links.Ok, "dispatch: links ok");
        ExpectEqual(1, sink.Jobs[2].Links?.Count, "dispatch: links keep only downloadable urls");

        var badPart = dispatcher.Answer(Parse(
            "{\"links\":[],\"linksPart\":{\"batch\":0,\"index\":5,\"count\":2},\"userAgent\":\"UA\"}"));
        Expect(!badPart.Ok && badPart.Why == "refused", "dispatch: invalid links part refused");

        var video = dispatcher.Answer(Parse(
            "{\"video\":true,\"url\":\"https://videos.site/watch\",\"src\":\"https://videos.site/v.mp4\",\"userAgent\":\"UA\"}"));
        Expect(video.Ok, "dispatch: video ok");
        ExpectEqual(JobKinds.Video, sink.Jobs[3].Kind, "dispatch: video job kind");

        var magnet = dispatcher.Answer(Parse(
            "{\"url\":\"magnet:?xt=urn:btih:abc\",\"explicit\":true,\"userAgent\":\"UA\"}"));
        Expect(magnet.Ok, "dispatch: explicit magnet is allowed");
        var magnetImplicit = dispatcher.Answer(Parse("{\"url\":\"magnet:?xt=urn:btih:abc\",\"userAgent\":\"UA\"}"));
        Expect(!magnetImplicit.Ok, "dispatch: non-explicit magnet refused");

        var recent = dispatcher.Answer(Parse("{\"recent\":{\"limit\":5}}"));
        Expect(recent.Ok && recent.AppState == "off", "dispatch: empty recent answers appState off");

        var act = dispatcher.Answer(Parse("{\"downloadAct\":{\"act\":\"open\",\"id\":\"1\"}}"));
        Expect(!act.Ok && act.Act?.Done == false, "dispatch: downloadAct safely unsupported");

        var notice = dispatcher.Answer(Parse(
            "{\"declined\":{\"why\":\"site\",\"site\":\"y.test\",\"name\":\"b.zip\"},\"userAgent\":\"UA\"}"));
        Expect(notice.Ok, "dispatch: declined notice is only noted");
    }
}
