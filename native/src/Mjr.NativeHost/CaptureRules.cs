using System.Text.Json;

namespace Mjr.NativeHost;

/// <summary>Alasan unduhan diserahkan kembali ke browser (port Declined upstream).</summary>
public enum Declined
{
    IntegrationOff,
    Browser,
    FileType,
    Site,
    Address,
    Small,
    Torrents,
}

/// <summary>Kode + alasan <see cref="Declined"/>, meniru Declined::code/reason upstream.</summary>
public static class DeclinedInfo
{
    public static string Code(Declined declined) => declined switch
    {
        Declined.IntegrationOff => "integration-off",
        Declined.Browser => "browser",
        Declined.FileType => "file-type",
        Declined.Site => "site",
        Declined.Address => "address",
        Declined.Small => "small",
        Declined.Torrents => "torrents",
        _ => "browser",
    };

    public static Declined? FromCode(string? code) => code switch
    {
        "integration-off" => Declined.IntegrationOff,
        "browser" => Declined.Browser,
        "file-type" => Declined.FileType,
        "site" => Declined.Site,
        "address" => Declined.Address,
        "small" => Declined.Small,
        "torrents" => Declined.Torrents,
        _ => null,
    };

    public static string Reason(Declined declined) => declined switch
    {
        Declined.IntegrationOff => "Options > General > Use advanced browser integration is off",
        Declined.Browser => "the browser is unticked in Options > General > Capture downloads from the following browsers",
        Declined.FileType => "its type isn't in Options > File types",
        Declined.Site => "its site, or the page it came from, is in Options > File types > Don't start downloading automatically from the following sites",
        Declined.Address => "its address is in Options > File types > Edit list (addresses left to the browser)",
        Declined.Small => "it is smaller than Options > File types > Don't take files smaller than",
        Declined.Torrents => "it is a .torrent and Tasks > Torrent settings > Open magnet links and .torrent files with Mister Download Manager is off",
        _ => "the browser keeps it",
    };
}

/// <summary>
/// Aturan capture: apa yang boleh diserahkan ekstensi ke MJR.
/// Port CaptureRules upstream (crates/ipc/src/capture.rs), dengan
/// penyesuaian MJR seminimal mungkin: nama field JSON upstream
/// dipertahankan (snake_case) supaya file pengaturan yang kelak ditulis
/// app MJR dalam bentuk itu tetap terbaca; pembacaan defensif di sini
/// juga menerima alias camelCase MJR.
///
/// FAKTA PENTING: MjrSettings.cs hari ini TIDAK memuat satu pun field
/// capture. Jadi bila file pengaturan MJR yang ada dibaca, semua field
/// di bawah memakai default upstream (lihat <see cref="Default"/>).
/// Itu perilaku aman yang disengaja: default upstream mengambil
/// (integration on, semua browser, daftar tipe default) — sama seperti
/// upstream saat belum ada daftar tersimpan. Bila app MJR kelak
/// menyimpan aturan capture, simpanlah dengan nama field upstream
/// (atau alias camelCase yang didukung di sini) di mjr_settings.json
/// atau di downloads.json di bawah kunci "settings".
/// </summary>
public sealed class CaptureRules
{
    /// <summary>Daftar tipe default upstream (DEFAULT_AUTO_TYPES, IDM 6.42 + perluasan #208/#382). Disalin verbatim dari capture.rs.</summary>
    public const string DefaultAutoTypes =
        "00* 3DM 3DS 3GP 3MF 7Z AAB AAC ABC ACE AFDESIGN AFPHOTO AI AIF AIFF APE APK APKM APKS APPIMAGE APPX APPXBUNDLE ARJ ARROW " +
        "ARW ASF AU AVI AVRO AZW AZW3 BAK BAM BIN BLEND BZ BZ2 C4D CAB CAF CBR CBZ CCD CHD CKPT CPIO CR2 CR3 CRAM CSO DAE DAT DCM DDS DEB DFF DIVX DJVU DMG DNG DOC DOCX " +
        "DSF DWG DXF EPS EPUB EXE EXR F3D F4V FASTA FASTQ FB2 FBX FEATHER FIG FITS FLAC FLATPAK FQ GCODE GCZ GEM GGML GGUF GLB GLTF GPKG GRIB GRIB2 GZ GZIP H5 HDF5 HDR " +
        "IGES IGS IMG INDD IPA ISO ISZ JAR JOBLIB JSONL KERAS KRA LAS LAZ LLAMAFILE LWO LZ LZ4 LZH LZMA M2T M2TS M2V M4A M4B M4V MA MAT MAX MB MBTILES MDF MDS MID MIDI " +
        "MKA MKV MLMODEL MOBI MOV MP3 MP4 MPA MPE MPEG MPG MSI MSIX MSIXBUNDLE MSP MSU MTS MXF NC NDJSON NEF NEMO NII NPY NPZ NRG NSP NSZ NUPKG OBJ ODP ODS ODT OGG OGM " +
        "OGV ONNX OPUS ORC ORF OTF OVA OVF PAK PARQUET PB PBF PDF PICKLE PK3 PK4 PKG PKL PLJ PLY POTX PPS PPSX PPT PPTX PSB PSD PT PTH QCOW QCOW2 QT R0* R1* R2* R3* R4* " +
        "R5* R6* R7* R8* R9* RA RAF RAR RDS RM RMVB RPM RTF RUN RVZ RW2 SAFETENSORS SEA SF2 SFZ SHP SIT SITX SKETCH SKP SLDASM SLDPRT SNAP SQLITE SQLITE3 STEP STL STP " +
        "TAR TBZ TBZ2 TFLITE TGA TGZ TIF TIFF TLZ TORRENT TTA TTC TTF TXZ TZST UNITYPACKAGE USD USDA USDC USDZ VDB VDI VHD VHDX VMDK VOB VPK VSIX WAV WBFS WEBM WHL WIM " +
        "WMA WMV WRL WTV WUA WV X3D XAPK XCF XCI XLS XLSB XLSM XLSX XZ Z Z0* ZIP ZIPX ZPR ZST";

    /// <summary>Situs yang dikecualikan secara default upstream (DEFAULT_EXCLUDED_SITES).</summary>
    public const string DefaultExcludedSites =
        "*.update.microsoft.com download.windowsupdate.com *.download.windowsupdate.com siteseal.thawte.com ecom.cimetz.com *.voice2page.com";

    /// <summary>Daftar tipe versi lama upstream (EARLIER_AUTO_TYPES) untuk logika upgrade; disalin verbatim dari capture.rs.</summary>
    private static readonly string[] EarlierAutoTypes =
    {
        "3GP 7Z AAC ACE AIF APK ARJ ASF AVI BIN BZ2 EXE GZ GZIP IMG ISO LZH M4A M4V MKV MOV MP3 MP4 MPA MPE MPEG MPG MSI MSU OGG OGV PDF PLJ PPS PPT QT R0* R1* RA RAR RM RMVB SEA SIT SITX TAR TIF TIFF WAV WMA WMV Z ZIP",
        "3GP 7Z AAC ACE AIF APK ARJ ASF AVI BIN BZ2 EXE GZ GZIP IMG ISO LZH M4A M4V MKV MOV MP3 MP4 MPA MPE MPEG MPG MSI MSU OGG OGV PDF PLJ PPS PPT QT R0* R1* RA RAR RM RMVB SEA SIT SITX TAR TIF TIFF TORRENT WAV WMA WMV Z ZIP",
        "3GP 7Z AAC ACE AIF APK APPIMAGE APPX APPXBUNDLE ARJ ASF AVI BIN BZ2 CAB DEB DMG EXE FLAC GZ GZIP IMG ISO JAR LZH M4A M4V MKV MOV MP3 MP4 MPA MPE MPEG MPG MSI MSIX MSU OGG OGV OPUS PDF PKG PLJ PPS PPT QT R0* R1* RA RAR RM RMVB RPM SEA SIT SITX TAR TGZ TIF TIFF TORRENT TXZ WAV WEBM WMA WMV XZ Z ZIP ZST",
    };

    public bool AdvancedIntegration { get; set; } = true;

    /// <summary>(Nama browser seperti di Options, diambil atau tidak.) Kosong = semua browser diambil.</summary>
    public List<(string Browser, bool Enabled)> Browsers { get; set; } = new();

    public string AutoTypes { get; set; } = DefaultAutoTypes;
    public string ExcludedSites { get; set; } = DefaultExcludedSites;
    public List<string> ExcludedAddresses { get; set; } = new();

    public bool VideoPanel { get; set; } = true;
    public string VideoPanelSites { get; set; } = string.Empty;
    public bool VideoPanelCompact { get; set; }
    public bool VideoPanelFull { get; set; }

    /// <summary>Skala tombol panel video, persen (80/100/120; selain itu dibaca 100).</summary>
    public int VideoPanelScale { get; set; } = 100;

    public bool CaptureOpened { get; set; } = true;

    /// <summary>Ukuran minimum (KB); 0 = semua ukuran diambil. Hanya bila browser tahu ukurannya.</summary>
    public ulong CaptureMinKb { get; set; }

    /// <summary>Null = belum diputuskan (diperlakukan seperti on, seperti upstream).</summary>
    public bool? TorrentHandler { get; set; }

    public bool TorrentSaveFile { get; set; }

    public static CaptureRules Default() => new();

    /// <summary>
    /// Daftar tipe versi lama yang belum diedit menjadi daftar hari ini
    /// (meniru CaptureRules::upgraded upstream). Daftar milik pengguna
    /// tidak pernah diubah.
    /// </summary>
    public static string? UpgradedTypes(string saved)
    {
        var savedSet = TypeSet(saved);
        foreach (var old in EarlierAutoTypes)
        {
            if (TypeSet(old).SequenceEqual(savedSet)) return DefaultAutoTypes;
        }

        return null;
    }

    private static List<string> TypeSet(string value) =>
        value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
            .Select(t => t.ToUpperInvariant())
            .OrderBy(t => t, StringComparer.Ordinal)
            .Distinct(StringComparer.Ordinal)
            .ToList();

    /// <summary>Terapkan upgrade daftar tipe versi lama (meniru upgraded()).</summary>
    public CaptureRules Upgraded()
    {
        var upgraded = UpgradedTypes(AutoTypes);
        if (upgraded != null) AutoTypes = upgraded;
        return this;
    }

    /// <summary>Apakah .torrent diserahkan (meniru takes_torrents).</summary>
    public bool TakesTorrents() => TorrentHandler != false || TorrentSaveFile;

    /// <summary>Apakah klik magnet: ditahan untuk MJR (meniru takes_magnets).</summary>
    public bool TakesMagnets() => TorrentHandler != false;

    /// <summary>Apakah ukuran (byte, bila diketahui) terlalu kecil (meniru too_small).</summary>
    public bool TooSmall(long? size) =>
        size.HasValue && size.Value > 0 && (ulong)size.Value < CaptureMinKb * 1024UL;

    /// <summary>Apakah ekstensi nama file ada di daftar tipe (meniru auto_type).</summary>
    public bool AutoType(string name) => TypeListed(AutoTypes, name);

    /// <summary>Apakah unduhan dari browser ini diambil sama sekali (meniru captures).</summary>
    public bool Captures(string browser) => CaptureOff(browser) is null;

    /// <summary>Alasan unduhan dari browser ini tidak diambil, bila ada (meniru capture_off).</summary>
    public Declined? CaptureOff(string browser)
    {
        if (!AdvancedIntegration) return Declined.IntegrationOff;
        if (Browsers.Any(b => string.Equals(b.Browser, browser, StringComparison.Ordinal) && !b.Enabled))
        {
            return Declined.Browser;
        }

        return null;
    }

    /// <summary>
    /// Bolehkah browser menyerahkan url (disimpan sebagai file_name)?
    /// Meniru CaptureRules::accepts: situs pengecualian berlaku juga
    /// untuk halaman asal (page) bila diketahui.
    /// </summary>
    public Declined? Accepts(string url, string fileName, string browser, string? page)
    {
        var off = CaptureOff(browser);
        if (off.HasValue) return off.Value;

        if (!AutoType(fileName)) return Declined.FileType;

        if (!TakesTorrents() && IsTorrent(url, fileName, null)) return Declined.Torrents;

        if (SiteExcluded(url) || (page != null && IsWeb(page) && SiteExcluded(page)))
        {
            return Declined.Site;
        }

        if (ExcludedAddresses.Any(pattern => AddressMatches(pattern, url))) return Declined.Address;

        return null;
    }

    /// <summary>Apakah alamat berada di situs yang dikecualikan (meniru site_excluded).</summary>
    public bool SiteExcluded(string address)
    {
        var host = HostOf(address);
        return host.Length != 0 && SiteListed(ExcludedSites, host);
    }

    /// <summary>Bolehkah tombol unduhan tampil di atas video pada page ini (meniru panel_on).</summary>
    public bool PanelOn(string page, string? top, string browser) =>
        Captures(browser)
        && VideoPanel
        && !PanelHiddenOn(page)
        && !(top != null && top.Length != 0 && PanelHiddenOn(top));

    /// <summary>Apakah tombol disembunyikan di page ini (meniru panel_hidden_on).</summary>
    public bool PanelHiddenOn(string page) => SiteListed(VideoPanelSites, HostOf(page));

    /// <summary>
    /// Parse aturan capture dari teks JSON pengaturan secara defensif.
    /// Menerima: objek datar (field snake_case upstream atau camelCase
    /// MJR), objek di bawah kunci "settings" (bentuk downloads.json
    /// upstream), atau di bawah "capture"/"captureRules". Field yang
    /// hilang/rusak memakai default; JSON yang rusak total memakai
    /// default penuh. Tidak pernah melempar.
    /// </summary>
    public static CaptureRules ParseSettingsJson(string? json)
    {
        var rules = new CaptureRules();
        if (string.IsNullOrWhiteSpace(json)) return rules;

        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return rules;

            var candidates = new List<JsonElement> { root };
            foreach (var key in new[] { "settings", "capture", "captureRules" })
            {
                if (root.TryGetProperty(key, out var nested) && nested.ValueKind == JsonValueKind.Object)
                {
                    candidates.Insert(0, nested);
                }
            }

            if (GetBoolField(candidates, "advanced_integration", "advancedIntegration") is { } advanced)
            {
                rules.AdvancedIntegration = advanced;
            }

            if (GetStringField(candidates, "auto_types", "autoTypes") is { } autoTypes)
            {
                rules.AutoTypes = autoTypes;
            }

            if (GetStringField(candidates, "excluded_sites", "excludedSites") is { } excludedSites)
            {
                rules.ExcludedSites = excludedSites;
            }

            if (GetStringListField(candidates, "excluded_addresses", "excludedAddresses") is { } excludedAddresses)
            {
                rules.ExcludedAddresses = excludedAddresses;
            }

            if (GetBoolField(candidates, "video_panel", "videoPanel") is { } videoPanel)
            {
                rules.VideoPanel = videoPanel;
            }

            if (GetStringField(candidates, "video_panel_sites", "videoPanelSites") is { } videoPanelSites)
            {
                rules.VideoPanelSites = videoPanelSites;
            }

            if (GetBoolField(candidates, "video_panel_compact", "videoPanelCompact") is { } compact)
            {
                rules.VideoPanelCompact = compact;
            }

            if (GetBoolField(candidates, "video_panel_full", "videoPanelFull") is { } full)
            {
                rules.VideoPanelFull = full;
            }

            if (GetULongField(candidates, "video_panel_scale", "videoPanelScale") is { } scale)
            {
                rules.VideoPanelScale = (int)Math.Min(scale, int.MaxValue);
            }

            if (GetBoolField(candidates, "capture_opened", "captureOpened") is { } captureOpened)
            {
                rules.CaptureOpened = captureOpened;
            }

            if (GetULongField(candidates, "capture_min_kb", "captureMinKb") is { } minKb)
            {
                rules.CaptureMinKb = minKb;
            }

            if (GetBoolField(candidates, "torrent_handler", "torrentHandler") is { } torrentHandler)
            {
                rules.TorrentHandler = torrentHandler;
            }

            if (GetBoolField(candidates, "torrent_save_file", "torrentSaveFile") is { } torrentSaveFile)
            {
                rules.TorrentSaveFile = torrentSaveFile;
            }

            // Daftar browser: [[nama, bool], ...] (bentuk upstream) atau
            // [{browser/name, enabled/on}, ...] (bentuk defensif).
            foreach (var candidate in candidates)
            {
                foreach (var name in new[] { "browsers" })
                {
                    if (!candidate.TryGetProperty(name, out var value)
                        || value.ValueKind != JsonValueKind.Array)
                    {
                        continue;
                    }

                    var browsers = new List<(string, bool)>();
                    foreach (var item in value.EnumerateArray())
                    {
                        if (item.ValueKind == JsonValueKind.Array)
                        {
                            var parts = item.EnumerateArray().ToList();
                            if (parts.Count >= 2
                                && parts[0].ValueKind == JsonValueKind.String
                                && parts[0].GetString() is { } browserName
                                && (parts[1].ValueKind == JsonValueKind.True
                                    || parts[1].ValueKind == JsonValueKind.False))
                            {
                                browsers.Add((browserName, parts[1].GetBoolean()));
                            }
                        }
                        else if (item.ValueKind == JsonValueKind.Object)
                        {
                            string? browserName = null;
                            if (item.TryGetProperty("browser", out var b) && b.ValueKind == JsonValueKind.String)
                            {
                                browserName = b.GetString();
                            }
                            else if (item.TryGetProperty("name", out var n) && n.ValueKind == JsonValueKind.String)
                            {
                                browserName = n.GetString();
                            }

                            var enabled = true;
                            foreach (var flag in new[] { "enabled", "on", "capture" })
                            {
                                if (item.TryGetProperty(flag, out var f)
                                    && (f.ValueKind == JsonValueKind.True || f.ValueKind == JsonValueKind.False))
                                {
                                    enabled = f.GetBoolean();
                                }
                            }

                            if (!string.IsNullOrEmpty(browserName))
                            {
                                browsers.Add((browserName, enabled));
                            }
                        }
                    }

                    if (browsers.Count != 0) rules.Browsers = browsers;
                }
            }

            rules.Upgraded();
        }
        catch
        {
            // JSON rusak = default aman (perilaku lama dipertahankan).
            return new CaptureRules();
        }

        return rules;
    }

    private static string? GetStringField(List<JsonElement> candidates, params string[] names)
    {
        foreach (var candidate in candidates)
        {
            foreach (var name in names)
            {
                if (candidate.TryGetProperty(name, out var value)
                    && value.ValueKind == JsonValueKind.String)
                {
                    return value.GetString();
                }
            }
        }

        return null;
    }

    private static bool? GetBoolField(List<JsonElement> candidates, params string[] names)
    {
        foreach (var candidate in candidates)
        {
            foreach (var name in names)
            {
                if (!candidate.TryGetProperty(name, out var value)) continue;
                if (value.ValueKind == JsonValueKind.True) return true;
                if (value.ValueKind == JsonValueKind.False) return false;
                if (value.ValueKind == JsonValueKind.String
                    && bool.TryParse(value.GetString(), out var parsed))
                {
                    return parsed;
                }
            }
        }

        return null;
    }

    private static ulong? GetULongField(List<JsonElement> candidates, params string[] names)
    {
        foreach (var candidate in candidates)
        {
            foreach (var name in names)
            {
                if (!candidate.TryGetProperty(name, out var value)) continue;
                if (value.ValueKind == JsonValueKind.Number && value.TryGetUInt64(out var number))
                {
                    return number;
                }

                if (value.ValueKind == JsonValueKind.String
                    && ulong.TryParse(value.GetString(), out var parsed))
                {
                    return parsed;
                }
            }
        }

        return null;
    }

    private static List<string>? GetStringListField(List<JsonElement> candidates, params string[] names)
    {
        foreach (var candidate in candidates)
        {
            foreach (var name in names)
            {
                if (!candidate.TryGetProperty(name, out var value)) continue;
                if (value.ValueKind == JsonValueKind.Array)
                {
                    var list = new List<string>();
                    foreach (var item in value.EnumerateArray())
                    {
                        if (item.ValueKind == JsonValueKind.String && item.GetString() is { } itemText)
                        {
                            list.Add(itemText);
                        }
                    }

                    return list;
                }

                if (value.ValueKind == JsonValueKind.String && value.GetString() is { } text)
                {
                    return text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).ToList();
                }
            }
        }

        return null;
    }

    /// <summary>Skala panel video yang dibersihkan (meniru clean_video_panel_scale).</summary>
    public static int CleanVideoPanelScale(int scale) =>
        scale is 80 or 100 or 120 ? scale : 100;

    /// <summary>Apakah nama file berakhiran .torrent, dari nama/URL/MIME (meniru is_torrent).</summary>
    public static bool IsTorrent(string url, string name, string? mime)
    {
        static bool EndsTorrent(string value) =>
            value.ToLowerInvariant().EndsWith(".torrent", StringComparison.Ordinal);

        var rest = url.Contains("://", StringComparison.Ordinal)
            ? url[(url.IndexOf("://", StringComparison.Ordinal) + 3)..]
            : url;
        var path = rest.Split('?', '#')[0];
        var slash = path.IndexOf('/');
        path = slash >= 0 ? path[(slash + 1)..] : string.Empty;

        if (EndsTorrent(name) || EndsTorrent(path)) return true;

        if (mime != null)
        {
            var first = mime.Split(';')[0].Trim();
            if (string.Equals(first, "application/x-bittorrent", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Apakah ekstensi nama ada di daftar tipe, pola `R0*` didukung (meniru type_listed).</summary>
    public static bool TypeListed(string types, string name)
    {
        var dot = name.LastIndexOf('.');
        if (dot < 0) return false;
        var ext = name[(dot + 1)..].ToUpperInvariant();

        foreach (var token in types.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
        {
            var upper = token.ToUpperInvariant();
            if (upper.EndsWith('*'))
            {
                if (ext.StartsWith(upper[..^1], StringComparison.Ordinal)) return true;
            }
            else if (string.Equals(ext, upper, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Apakah host ada di daftar situs (meniru site_listed).</summary>
    public static bool SiteListed(string sites, string host)
    {
        foreach (var pattern in sites.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
        {
            if (PanelSiteMatches(host, pattern)) return true;
            if (!pattern.StartsWith('*') && PanelSiteMatches(host, "*." + pattern)) return true;
        }

        return false;
    }

    /// <summary>Alamat http(s) (meniru is_web).</summary>
    public static bool IsWeb(string address)
    {
        var lower = address.TrimStart().ToLowerInvariant();
        return lower.StartsWith("http://", StringComparison.Ordinal)
            || lower.StartsWith("https://", StringComparison.Ordinal);
    }

    /// <summary>Host dari alamat http(s), huruf kecil (meniru host_of).</summary>
    public static string HostOf(string url)
    {
        var rest = url.Contains("://", StringComparison.Ordinal)
            ? url[(url.IndexOf("://", StringComparison.Ordinal) + 3)..]
            : url;
        var authority = rest.Split('/', '?', '#')[0];
        var at = authority.LastIndexOf('@');
        var host = at >= 0 ? authority[(at + 1)..] : authority;

        if (host.StartsWith('['))
        {
            var close = host.IndexOf(']');
            host = close >= 0 ? host[1..close] : host;
        }
        else
        {
            var colon = host.IndexOf(':');
            if (colon >= 0) host = host[..colon];
        }

        return host.TrimEnd('.').ToLowerInvariant();
    }

    /// <summary>
    /// Kecocokan host dengan pola situs panel unduhan, wildcard didukung
    /// (meniru panel_site_matches, #759 upstream).
    /// </summary>
    public static bool PanelSiteMatches(string host, string pattern)
    {
        pattern = pattern.Trim().ToLowerInvariant();
        var scheme = pattern.IndexOf("://", StringComparison.Ordinal);
        if (scheme >= 0) pattern = pattern[(scheme + 3)..];
        pattern = pattern.Split('/')[0].TrimEnd('.');
        if (pattern.Length == 0) return false;

        if (pattern.StartsWith("*.", StringComparison.Ordinal))
        {
            var basePattern = pattern[2..];
            return Wildcard(basePattern, host) || Wildcard(pattern, host);
        }

        return Wildcard(pattern, host);
    }

    /// <summary>Pola alamat terhadap URL, case-insensitive (meniru address_matches).</summary>
    public static bool AddressMatches(string pattern, string url)
    {
        pattern = pattern.Trim().ToLowerInvariant();
        url = url.ToLowerInvariant();
        if (pattern.Length == 0) return false;

        var text = pattern.Contains("://", StringComparison.Ordinal)
            ? url
            : url.Contains("://", StringComparison.Ordinal)
                ? url[(url.IndexOf("://", StringComparison.Ordinal) + 3)..]
                : url;
        return Wildcard(pattern, text);
    }

    /// <summary>`*` cocok dengan karakter apa pun (meniru wildcard upstream).</summary>
    public static bool Wildcard(string pattern, string text)
    {
        var parts = pattern.Split('*');
        if (parts.Length == 1) return string.Equals(pattern, text, StringComparison.Ordinal);

        var rest = text;
        for (var i = 0; i < parts.Length; i++)
        {
            var part = parts[i];
            if (i == 0)
            {
                if (!rest.StartsWith(part, StringComparison.Ordinal)) return false;
                rest = rest[part.Length..];
            }
            else if (i == parts.Length - 1)
            {
                return rest.EndsWith(part, StringComparison.Ordinal);
            }
            else
            {
                var at = rest.IndexOf(part, StringComparison.Ordinal);
                if (at < 0) return false;
                rest = rest[(at + part.Length)..];
            }
        }

        return true;
    }

    /// <summary>Browser dari User-Agent + brands (meniru browser_named/browser_of).</summary>
    public static string BrowserNamed(string userAgent, IReadOnlyList<string> brands)
    {
        bool HasBrand(string brand) => brands.Any(b => string.Equals(b, brand, StringComparison.Ordinal));
        if (HasBrand("Zen")) return "Zen Browser";
        if (HasBrand("LibreWolf")) return "LibreWolf";
        if (HasBrand("Floorp")) return "Floorp";
        if (HasBrand("Waterfox")) return "Waterfox";
        if (HasBrand("Brave")) return "Brave Browser";
        if (HasBrand("Opera") || HasBrand("Opera GX")) return "Opera";
        if (HasBrand("Microsoft Edge")) return "Microsoft Edge";
        return BrowserOf(userAgent);
    }

    /// <summary>Browser dari User-Agent saja (meniru browser_of).</summary>
    public static string BrowserOf(string userAgent)
    {
        if (userAgent.Contains("Edg/", StringComparison.Ordinal)) return "Microsoft Edge";
        if (userAgent.Contains("OPR/", StringComparison.Ordinal)
            || userAgent.Contains("Opera", StringComparison.Ordinal))
        {
            return "Opera";
        }

        if (userAgent.Contains("Firefox/", StringComparison.Ordinal)) return "Mozilla Firefox";
        if (userAgent.Contains("Chrome/", StringComparison.Ordinal)) return "Google Chrome";
        if (userAgent.Contains("Safari/", StringComparison.Ordinal)) return "Apple Safari";
        return string.Empty;
    }

    /// <summary>Apakah host cocok dengan pola (meniru host_matches; dipakai pembaca lain bila perlu).</summary>
    public static bool HostMatches(string host, string pattern)
    {
        pattern = pattern.Trim().ToLowerInvariant();
        var scheme = pattern.IndexOf("://", StringComparison.Ordinal);
        if (scheme >= 0) pattern = pattern[(scheme + 3)..];
        pattern = pattern.Split('/')[0];
        if (pattern.StartsWith("*.", StringComparison.Ordinal))
        {
            var basePattern = pattern[2..];
            return string.Equals(host, basePattern, StringComparison.Ordinal)
                || host.EndsWith("." + basePattern, StringComparison.Ordinal);
        }

        return pattern.Length != 0 && string.Equals(host, pattern, StringComparison.Ordinal);
    }
}
