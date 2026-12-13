namespace Mjr.NativeHost;

/// <summary>
/// Dispatcher pesan host: satu pesan -> satu jawaban aman. Meniru
/// fungsi answer() upstream (crates/nmhost/src/main.rs) dalam bentuk
/// antrean file MJR, bukan kanal IPC ke app yang berjalan:
///
/// 1. rules/hello -> jawaban aturan (tanpa membangunkan app).
/// 2. declined (notice) -> dicatat, jawaban ok.
/// 3. recent -> dibaca dari store file (tanpa membangunkan app).
/// 4. downloadAct -> jawaban aman "tidak didukung" (tidak ada kanal
///    ke app berjalan; appState "off").
/// 5. videoLookup/videoPoll/videoPick -> status aman "use-window" /
///    "off" / "gone" (tidak ada registry lookup di host; jendela
///    Download video MJR yang mengerjakannya — fallback upstream).
/// 6. panel -> jawaban panel_on dari aturan.
/// 7. Perintah menu/panel, links, video, unduhan -> verdict aturan,
///    lalu bangunkan MJR (START_WAIT) dan tulis job atomik. Bila
///    MJR tidak terkonfirmasi jalan, job TIDAK ditulis dan jawabannya
///    "not-running" supaya ekstensi menyerahkan ke browser (meniru
///    delivered/deliver upstream) dan tidak ada job hantu yang kelak
///    diunduh ganda.
///
/// Setiap pesan yang tidak didukung atau gagal diproses dijawab
/// dengan jawaban aman default (ok:false, why yang dikenal), BUKAN
/// crash dan BUKAN hang. Dispatcher tidak pernah melempar.
/// </summary>
public sealed class HostDispatcher
{
    private readonly Func<CaptureRules> _rulesLoader;
    private readonly Func<RecentAsk?, RecentAnswer> _recentLoader;
    private readonly IJobSink _jobSink;
    private readonly IBrowserWake _browserWake;
    private readonly string _dataFolder;
    private readonly Action<string, string, string, string, bool> _logLeft;

    public HostDispatcher(
        Func<CaptureRules> rulesLoader,
        Func<RecentAsk?, RecentAnswer> recentLoader,
        IJobSink jobSink,
        IBrowserWake browserWake,
        string? dataFolder = null,
        Action<string, string, string, string, bool>? logLeft = null)
    {
        _rulesLoader = rulesLoader;
        _recentLoader = recentLoader;
        _jobSink = jobSink;
        _browserWake = browserWake;
        _dataFolder = dataFolder ?? HostConstants.DataFolder;
        _logLeft = logLeft ?? ((browser, site, name, reason, isPrivate) =>
            HostLogger.LogLeft(browser, site, name, reason, isPrivate, _dataFolder));
    }

    /// <summary>Dispatcher produksi: aturan dari file pengaturan MJR, recent dari store file, job ke folder antrean.</summary>
    public static HostDispatcher CreateProduction(string hostDirectory, string? dataFolder = null)
    {
        var folder = dataFolder ?? HostConstants.DataFolder;
        return new HostDispatcher(
            MjrSettingsReader.LoadCaptureRules,
            ask => RecentStore.LoadRecent(ask),
            new FileJobSink(Path.Combine(folder, HostConstants.JobFolderName)),
            new ProcessBrowserWake(hostDirectory, folder),
            folder);
    }

    /// <summary>Jawab satu pesan yang sudah ter-parse. Tidak pernah melempar.</summary>
    public Reply Answer(HostMessage message)
    {
        try
        {
            return AnswerCore(message);
        }
        catch
        {
            // Fallback terakhir: pesan gagal diproses -> browser yang
            // mengurusnya. Pesan error generik (tanpa detail internal).
            return Reply.Failed("refused", "the host could not handle this message");
        }
    }

    private Reply AnswerCore(HostMessage message)
    {
        var browser = CaptureRules.BrowserNamed(message.UserAgent ?? string.Empty, message.Brands);

        // Meniru serve() upstream: setiap pesan yang ter-parse menandai
        // browser ini sudah menjangkau host.
        ExtensionSeen.MarkSeen(browser, message.V ?? string.Empty, _dataFolder);

        var rules = LoadRules();

        // 1. rules / hello.
        if (message.Rules || message.Hello)
        {
            return new Reply
            {
                Ok = true,
                Version = HostVersionText(),
                Types = rules.AutoTypes,
                Capture = rules.Captures(browser),
                ExcludedSites = rules.ExcludedSites,
                ExcludedAddresses = rules.ExcludedAddresses,
                Opened = rules.CaptureOpened,
                MinKb = rules.CaptureMinKb,
                CaptureOff = rules.CaptureOff(browser) is { } off
                    ? DeclinedInfo.Code(off)
                    : null,
                Torrents = rules.TakesTorrents(),
                Magnets = rules.TakesMagnets(),
                VideoLookup = true,
            };
        }

        // 2. Notice: unduhan yang diserahkan ekstensi ke browser.
        if (message.Declined != null)
        {
            var notice = message.Declined;
            _logLeft(browser, notice.Site, notice.Name, NoticeReason(notice.Why), message.Private);
            return Reply.Done();
        }

        // 3. Daftar unduhan popup: hanya dari file, tanpa membangunkan app.
        if (message.Recent != null)
        {
            var recent = _recentLoader(message.Recent);
            var reply = new Reply { Ok = true, Recent = recent };
            if (recent.Downloads.Count == 0)
            {
                // Jujur seperti upstream (appState off/old/busy): tidak
                // ada app yang menjawab; daftar berasal dari file yang
                // mungkin kosong/tidak ada.
                reply.AppState = "off";
            }

            return reply;
        }

        // 4. Aksi popup: tidak ada kanal ke app berjalan di slice ini.
        if (message.DownloadAct != null)
        {
            return new Reply
            {
                Ok = false,
                Act = new RecentActAnswer { Done = false, Why = "not-supported" },
                AppState = "off",
            };
        }

        // 5. Quality menu: tidak ada registry lookup di host.
        if (MenuAsk(message) is { } menuAsk)
        {
            return new Reply { Ok = true, Lookup = LookupAnswer(menuAsk, message, rules, browser) };
        }

        // 6. Panel video.
        if (message.Panel)
        {
            var ok = rules.PanelOn(message.Url, message.Referrer, browser);
            var scale = CaptureRules.CleanVideoPanelScale(rules.VideoPanelScale);
            return new Reply
            {
                Ok = ok,
                Compact = ok ? rules.VideoPanelCompact : null,
                Full = ok ? rules.VideoPanelFull : null,
                Scale = ok && scale != 100 ? scale : null,
            };
        }

        // 7. Perintah menu/panel (sebelum verdict unduhan, seperti upstream).
        // v1: host belum menerapkan mutasi aturan (hideSite/dll.) dan
        // intake tidak bisa melayani job menu — menolak di sini supaya
        // perintah tidak ditulis jadi file job lalu disalahartikan
        // sebagai unduhan URL halaman. Utang: terapkan mutasi di host.
        if (MenuCommand(message) is { } menu)
        {
            _ = menu;
            return Reply.Failed("unsupported", "Perintah menu ekstensi belum didukung host v1.");
        }

        // 8. Daftar link menu klik-kanan.
        // v1: intake hanya melayani satu URL per job — menolak di sini
        // supaya daftar link tidak ditulis jadi file job lalu disalahartikan
        // sebagai unduhan URL halaman. Utang: satu job per link.
        if (message.Links.Count != 0 || message.LinksPart != null)
        {
            var linksResult = LinksCommand(message);
            if (linksResult.Error != null)
            {
                return Reply.Failed(linksResult.Error.Value.Why, linksResult.Error.Value.Message);
            }

            _ = linksResult;
            return Reply.Failed("unsupported", "Daftar link (semua link halaman) belum didukung host v1.");
        }

        // 9. Video dari tombol unduhan.
        if (message.Video)
        {
            var videoError = VideoCommandError(message, rules, browser);
            if (videoError != null)
            {
                return Reply.Failed(videoError.Value.Why, videoError.Value.Message);
            }

            var job = JobBuilder.VideoJob(message, browser);
            // Hanya video langsung (src + direct) yang bisa masuk antrean
            // unduhan; HLS/DASH butuh alur pilih kualitas yang belum ada
            // di intake v1 — menolak supaya URL manifest tidak diunduh
            // sebagai file biasa.
            if (job.Direct && job.Src != null)
            {
                return DeliverJob(job);
            }
            return Reply.Failed("unsupported", "Pemilih kualitas video (HLS/DASH) belum didukung host v1.");
        }

        // 10. Unduhan tunggal (default).
        if (!UrlRules.Downloadable(message.Url) && !(message.Explicit && UrlRules.IsMagnet(message.Url)))
        {
            return Reply.Failed("refused", "not an http(s) or ftp(s) URL");
        }

        var verdict = Verdict(message, rules, browser);
        if (verdict.HasValue)
        {
            var declined = verdict.Value;
            var site = CaptureRules.HostOf(message.Url);
            _logLeft(browser, site, UrlRules.FileNameOf(message), DeclinedInfo.Reason(declined), message.Private);
            return new Reply
            {
                Declined = DeclinedInfo.Code(declined),
                Why = "options",
                Error = $"left to the browser by Options ({declined})",
            };
        }

        var downloadJob = JobBuilder.DownloadJob(message, browser);
        return DeliverJob(downloadJob);
    }

    private CaptureRules LoadRules()
    {
        // Pemuatan aturan tidak boleh menggagalkan jawaban: file
        // hilang/rusak -> default aman.
        try
        {
            return _rulesLoader();
        }
        catch
        {
            return new CaptureRules();
        }
    }

    private static string? HostVersionText()
    {
        try
        {
            var version = typeof(HostDispatcher).Assembly.GetName().Version;
            return version == null ? null : version.ToString();
        }
        catch
        {
            return null;
        }
    }

    private static string NoticeReason(string code)
    {
        if (DeclinedInfo.FromCode(code) is { } declined)
        {
            return DeclinedInfo.Reason(declined);
        }

        if (code == "site-access")
        {
            return "the browser doesn't let the extension read this site (its site access is limited)";
        }

        return UrlRules.Clean(code, 32);
    }

    private enum MenuAskKind
    {
        Lookup,
        Poll,
        Pick,
    }

    private static MenuAskKind? MenuAsk(HostMessage message)
    {
        if (message.VideoLookup != null) return MenuAskKind.Lookup;
        if (message.VideoPoll != null) return MenuAskKind.Poll;
        if (message.VideoPick != null) return MenuAskKind.Pick;
        return null;
    }

    private VideoLookupAnswer LookupAnswer(
        MenuAskKind ask, HostMessage message, CaptureRules rules, string browser)
    {
        // Meniru menu_command upstream sebelum bertanya ke app:
        // - lookup untuk page non-web -> use-window;
        // - lookup di tempat tombol off -> off;
        // - poll/pick tanpa token yang dikenal host -> gone;
        // - selain itu -> use-window (jendela Download video MJR
        //   yang mengerjakannya; host tidak menjalankan yt-dlp).
        // Tidak ada satu pun cabang di sini yang membangunkan app.
        switch (ask)
        {
            case MenuAskKind.Lookup:
            {
                var lookup = message.VideoLookup!;
                if (!lookup.Page.StartsWith("http://", StringComparison.Ordinal)
                    && !lookup.Page.StartsWith("https://", StringComparison.Ordinal))
                {
                    return VideoLookupAnswer.Of(LookupStates.UseWindow);
                }

                if (!rules.PanelOn(lookup.Page, lookup.Referrer, browser))
                {
                    return VideoLookupAnswer.Of(LookupStates.Off);
                }

                HostLogger.AppendLine(
                    HostLogger.LookupLine(browser, lookup.Page, message.Private, LookupStates.UseWindow),
                    _dataFolder);
                return VideoLookupAnswer.Of(LookupStates.UseWindow);
            }

            case MenuAskKind.Poll:
            {
                var token = UrlRules.CleanToken(message.VideoPoll!.Token);
                if (token == null) return VideoLookupAnswer.Of(LookupStates.Gone);
                return VideoLookupAnswer.Of(LookupStates.Gone);
            }

            default:
            {
                var pick = message.VideoPick!;
                var token = UrlRules.CleanToken(pick.Token);
                if (token == null) return VideoLookupAnswer.Of(LookupStates.Gone);
                return VideoLookupAnswer.Of(LookupStates.Gone);
            }
        }
    }

    private sealed record MenuCommandInfo(string Action, string? Target, string? Page);

    private static MenuCommandInfo? MenuCommand(HostMessage message)
    {
        static string? Trimmed(string? value)
        {
            if (value == null) return null;
            var trimmed = value.Trim();
            return trimmed.Length == 0 ? null : trimmed;
        }

        if (Trimmed(message.HideSite) is { } hide)
        {
            return new MenuCommandInfo("panelHideSite", hide, null);
        }

        if (Trimmed(message.ShowSite) is { } showSite)
        {
            return new MenuCommandInfo("panelShowSite", showSite, null);
        }

        if (Trimmed(message.ShowDownload) is { } showDownload
            && (showDownload.StartsWith("http://", StringComparison.Ordinal)
                || showDownload.StartsWith("https://", StringComparison.Ordinal)))
        {
            return new MenuCommandInfo("showDownload", showDownload, null);
        }

        if (message.OpenOptions)
        {
            var page = message.Page == "general" ? "options:general" : "options:panels";
            return new MenuCommandInfo("openOptions", null, page);
        }

        if (message.Open)
        {
            return new MenuCommandInfo("open", null, null);
        }

        if (Trimmed(message.ExcludeSite) is { } exclude)
        {
            return new MenuCommandInfo("excludeSite", exclude, null);
        }

        if (Trimmed(message.IncludeSite) is { } include)
        {
            return new MenuCommandInfo("includeSite", include, null);
        }

        return null;
    }

    private sealed record LinksResult(List<string> Links, List<string> PageImages, (string Why, string Message)? Error);

    private static LinksResult LinksCommand(HostMessage message)
    {
        var links = message.Links.Where(UrlRules.Downloadable).ToList();

        if (message.LinksPart != null && !message.LinksPart.IsValid())
        {
            return new LinksResult(links, new List<string>(), ("refused", "a part of a page's links that doesn't fit"));
        }

        if (links.Count == 0 && message.LinksPart == null)
        {
            return new LinksResult(links, new List<string>(), ("refused", "no link MDM downloads"));
        }

        // Gambar pada page di antara link yang diserahkan, masing-masing sekali.
        var listed = new HashSet<string>(links, StringComparer.Ordinal);
        var seenImages = new HashSet<string>(StringComparer.Ordinal);
        var pageImages = new List<string>();
        foreach (var image in message.PageImages)
        {
            if (listed.Contains(image) && seenImages.Add(image)) pageImages.Add(image);
        }

        return new LinksResult(links, pageImages, null);
    }

    private static (string Why, string Message)? VideoCommandError(
        HostMessage message, CaptureRules rules, string browser)
    {
        if (!message.Url.StartsWith("http://", StringComparison.Ordinal)
            && !message.Url.StartsWith("https://", StringComparison.Ordinal))
        {
            return ("refused", "not an http(s) page");
        }

        if (!message.Explicit && !rules.PanelOn(message.Url, message.Referrer, browser))
        {
            return ("options", "the video button is off here");
        }

        return null;
    }

    /// <summary>Verdict aturan untuk unduhan tunggal (meniru verdict upstream).</summary>
    public static Declined? Verdict(HostMessage message, CaptureRules rules, string browser)
    {
        if (message.Explicit) return null;

        var name = UrlRules.FileNameOf(message);
        var page = message.Referrer;

        var accepted = rules.Accepts(message.Url, name, browser, page);
        if (accepted.HasValue) return accepted.Value;

        if (!rules.TakesTorrents()
            && CaptureRules.IsTorrent(message.Url, name, message.Mime))
        {
            return Declined.Torrents;
        }

        if (rules.TooSmall(message.Size)) return Declined.Small;

        if (message.FinalUrl is { } final && final != message.Url)
        {
            return rules.Accepts(final, name, browser, page);
        }

        return null;
    }

    private Reply DeliverJob(ExtensionJob job)
    {
        try
        {
            if (!_browserWake.EnsureRunning())
            {
                return Reply.Failed("not-running", "MJR Browser did not start");
            }

            _jobSink.WriteJob(job);
            return Reply.Done();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Job gagal ditulis: jawab refused supaya ekstensi memakai
            // perilaku browser; jangan klaim ok bila job tidak tertulis.
            return Reply.Failed("refused", "the download could not be handed over");
        }
    }
}
