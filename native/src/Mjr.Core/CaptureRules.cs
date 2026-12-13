namespace Mjr.Core;

/// <summary>
/// Aturan capture ekstensi browser (bagian 3c, port dari upstream
/// crates/ipc/src/capture.rs <c>CaptureRules</c>). Field-nya hidup di
/// <see cref="MjrSettings"/> dengan nama JSON snake_case yang sama seperti
/// upstream, supaya host (bagian 1) yang membaca file settings yang sama
/// (<c>mjr_settings.json</c> di <see cref="DownloadPaths.AppDataFolder"/>)
/// menemukan field yang sama. Host membaca settings di tiap hand-off;
/// perubahan berlaku tanpa restart. Logika murni di sini supaya bisa
/// dipakai host maupun app tanpa UI.
/// </summary>
public static class CaptureRules
{
    /// <summary>Daftar tipe default upstream (IDM 6.42 + paket/arsip/format terbuka masa kini). Verbatim dari capture.rs DEFAULT_AUTO_TYPES.</summary>
    public const string DefaultAutoTypes = "00* 3DM 3DS 3GP 3MF 7Z AAB AAC ABC ACE AFDESIGN AFPHOTO AI AIF AIFF APE APK APKM APKS APPIMAGE APPX APPXBUNDLE ARJ ARROW ARW ASF AU AVI AVRO AZW AZW3 BAK BAM BIN BLEND BZ BZ2 C4D CAB CAF CBR CBZ CCD CHD CKPT CPIO CR2 CR3 CRAM CSO DAE DAT DCM DDS DEB DFF DIVX DJVU DMG DNG DOC DOCX DSF DWG DXF EPS EPUB EXE EXR F3D F4V FASTA FASTQ FB2 FBX FEATHER FIG FITS FLAC FLATPAK FQ GCODE GCZ GEM GGML GGUF GLB GLTF GPKG GRIB GRIB2 GZ GZIP H5 HDF5 HDR IGES IGS IMG INDD IPA ISO ISZ JAR JOBLIB JSONL KERAS KRA LAS LAZ LLAMAFILE LWO LZ LZ4 LZH LZMA M2T M2TS M2V M4A M4B M4V MA MAT MAX MB MBTILES MDF MDS MID MIDI MKA MKV MLMODEL MOBI MOV MP3 MP4 MPA MPE MPEG MPG MSI MSIX MSIXBUNDLE MSP MSU MTS MXF NC NDJSON NEF NEMO NII NPY NPZ NRG NSP NSZ NUPKG OBJ ODP ODS ODT OGG OGM OGV ONNX OPUS ORC ORF OTF OVA OVF PAK PARQUET PB PBF PDF PICKLE PK3 PK4 PKG PKL PLJ PLY POTX PPS PPSX PPT PPTX PSB PSD PT PTH QCOW QCOW2 QT R0* R1* R2* R3* R4* R5* R6* R7* R8* R9* RA RAF RAR RDS RM RMVB RPM RTF RUN RVZ RW2 SAFETENSORS SEA SF2 SFZ SHP SIT SITX SKETCH SKP SLDASM SLDPRT SNAP SQLITE SQLITE3 STEP STL STP TAR TBZ TBZ2 TFLITE TGA TGZ TIF TIFF TLZ TORRENT TTA TTC TTF TXZ TZST UNITYPACKAGE USD USDA USDC USDZ VDB VDI VHD VHDX VMDK VOB VPK VSIX WAV WBFS WEBM WHL WIM WMA WMV WRL WTV WUA WV X3D XAPK XCF XCI XLS XLSB XLSM XLSX XZ Z Z0* ZIP ZIPX ZPR ZST ZTL";

    /// <summary>Situs yang dikecualikan default upstream. Verbatim dari capture.rs DEFAULT_EXCLUDED_SITES.</summary>
    public const string DefaultExcludedSites = "*.update.microsoft.com download.windowsupdate.com *.download.windowsupdate.com siteseal.thawte.com ecom.cimetz.com *.voice2page.com";

    /// <summary>Kode alasan penolakan, sama seperti upstream Declined.code (dipakai host → ekstensi).</summary>
    public static class DeclinedCode
    {
        public const string IntegrationOff = "integration-off";
        public const string Browser = "browser";
        public const string FileType = "file-type";
        public const string Site = "site";
        public const string Address = "address";
        public const string Small = "small";
        public const string Torrents = "torrents";
    }

    /// <summary>Apakah .torrent diambil: <c>torrent_handler</c> (null = belum diputuskan = diambil, seperti upstream) mengalahkan <c>takes_torrents</c>.</summary>
    public static bool TakesTorrents(MjrSettings settings) =>
        settings.CaptureTorrentHandler ?? settings.TakesTorrents;

    /// <summary>Apakah link magnet diambil (field <c>takes_magnets</c> di settings).</summary>
    public static bool TakesMagnets(MjrSettings settings) => settings.TakesMagnets;

    /// <summary>Apakah browser bernama <paramref name="browser"/> diizinkan menangkap (tidak ada di daftar = diizinkan; eksplisit false = tidak).</summary>
    public static bool BrowserEnabled(MjrSettings settings, string? browser)
    {
        if (string.IsNullOrWhiteSpace(browser)) return true;
        foreach (var (name, enabled) in settings.CaptureBrowsers)
        {
            if (string.Equals(name, browser.Trim(), StringComparison.OrdinalIgnoreCase))
                return enabled;
        }
        return true;
    }

    /// <summary>Apakah ekstensi <paramref name="ext"/> (tanpa titik) ada di daftar tipe; pola "R0*" = awalan.</summary>
    public static bool TypeMatches(string autoTypes, string ext)
    {
        if (string.IsNullOrWhiteSpace(ext)) return false;
        var wanted = ext.Trim().TrimStart('.').ToUpperInvariant();
        foreach (var pattern in autoTypes.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var p = pattern.Trim().ToUpperInvariant();
            if (p.EndsWith('*') && wanted.StartsWith(p[..^1], StringComparison.Ordinal)) return true;
            if (string.Equals(p, wanted, StringComparison.Ordinal)) return true;
        }
        return false;
    }

    /// <summary>Apakah host cocok dengan pola pengecualian ("*.example.com" = subdomain juga; pola polos = cocok persis).</summary>
    public static bool SiteExcluded(string excludedSites, string host)
    {
        if (string.IsNullOrWhiteSpace(host)) return false;
        var h = host.Trim().ToLowerInvariant();
        foreach (var pattern in excludedSites.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var p = pattern.Trim().ToLowerInvariant();
            if (p.StartsWith("*.", StringComparison.Ordinal))
            {
                var suffix = p[1..]; // ".example.com"
                if (h.EndsWith(suffix, StringComparison.Ordinal) || h == p[2..]) return true;
            }
            else if (string.Equals(p, h, StringComparison.Ordinal))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// Keputusan capture untuk satu unduhan. <paramref name="reason"/> berisi
    /// kode <see cref="DeclinedCode"/> bila ditolak, atau null bila diambil.
    /// Urutan pemeriksaan mengikuti upstream: integrasi → browser → torrent/magnet
    /// → tipe → situs → alamat → ukuran minimum.
    /// </summary>
    public static bool ShouldTake(
        MjrSettings settings, string url, string? referrer, string? browser,
        long size, string? typeOrExt, out string? reason)
    {
        reason = null;
        if (!settings.AdvancedIntegration)
        {
            reason = DeclinedCode.IntegrationOff;
            return false;
        }
        if (!BrowserEnabled(settings, browser))
        {
            reason = DeclinedCode.Browser;
            return false;
        }

        var isMagnet = url.TrimStart().StartsWith("magnet:", StringComparison.OrdinalIgnoreCase);
        var ext = DeriveExt(url, typeOrExt);
        var isTorrent = isMagnet || string.Equals(ext, "torrent", StringComparison.OrdinalIgnoreCase);
        if (isTorrent && !TakesTorrents(settings))
        {
            reason = DeclinedCode.Torrents;
            return false;
        }
        if (isMagnet && !TakesMagnets(settings))
        {
            reason = DeclinedCode.Torrents;
            return false;
        }

        if (!TypeMatches(settings.CaptureAutoTypes, ext))
        {
            reason = DeclinedCode.FileType;
            return false;
        }

        string? urlHost = null;
        if (Uri.TryCreate(url, UriKind.Absolute, out var uri)) urlHost = uri.Host;
        string? refHost = null;
        if (!string.IsNullOrWhiteSpace(referrer) && Uri.TryCreate(referrer, UriKind.Absolute, out var refUri)) refHost = refUri.Host;
        if ((urlHost != null && SiteExcluded(settings.CaptureExcludedSites, urlHost))
            || (refHost != null && SiteExcluded(settings.CaptureExcludedSites, refHost)))
        {
            reason = DeclinedCode.Site;
            return false;
        }

        foreach (var addr in settings.CaptureExcludedAddresses)
        {
            if (string.Equals(addr.Trim(), url.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                reason = DeclinedCode.Address;
                return false;
            }
        }

        if (size > 0 && settings.CaptureMinKb > 0 && size < settings.CaptureMinKb * 1024)
        {
            reason = DeclinedCode.Small;
            return false;
        }
        return true;
    }

    private static string DeriveExt(string url, string? typeOrExt)
    {
        // Ekstensi dari path URL dulu (paling bisa dipercaya), lalu type.
        try
        {
            var uri = new Uri(url);
            var last = uri.AbsolutePath.TrimEnd('/').Split('/').LastOrDefault() ?? "";
            var dot = last.LastIndexOf('.');
            if (dot >= 0 && dot < last.Length - 1) return last[(dot + 1)..].ToLowerInvariant();
        }
        catch { }
        if (string.IsNullOrWhiteSpace(typeOrExt)) return "";
        var t = typeOrExt.Trim();
        if (t.Contains('/')) return "";
        return t.TrimStart('.').ToLowerInvariant();
    }
}
