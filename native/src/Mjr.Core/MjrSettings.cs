using System.Text.Json;
using System.Text.Json.Serialization;

namespace Mjr.Core;

/// <summary>
/// Pengaturan minimal (slice 3): cookie Terabox (ndus), instance Cobalt,
/// dan API key layanan debrid. Disimpan sebagai JSON di AppDataFolder
/// (mjr_settings.json) — API key tidak pernah dikirim ke mana pun selain
/// API layanan itu sendiri. UI pengaturannya ada di halaman Unduhan
/// sampai slice 5 membangun halaman Tools yang lengkap.
/// </summary>
public sealed class MjrSettings
{
    public string? TeraboxNdus { get; set; }
    public string CobaltInstance { get; set; } = "api.cobalt.tools";
    public Dictionary<string, string> DebridKeys { get; set; } = new();
    /// Koneksi paralel per file (Tools; 8/16/32/48/60, default 32).
    public int Connections { get; set; } = 32;
    /// Base URL + model AI (kunci API-nya di SecretStore, bukan di sini).
    public string? AiBaseUrl { get; set; }
    public string? AiModel { get; set; }
    /// <summary>Provider AI aktif (nama tampil; default "Custom" = perilaku lama). Port Android Batch A.</summary>
    public string AiProvider { get; set; } = "Custom";
    /// <summary>Model per provider (nama tampil -&gt; model). Custom memakai <see cref="AiModel"/>.</summary>
    public Dictionary<string, string> AiModelsByProvider { get; set; } = new();
    /// Saklar script bawaan (id file JS -> aktif). Kosong = semua aktif.
    public Dictionary<string, bool> BuiltinScripts { get; set; } = new();

    /// <summary>Jadwal unduhan (v0.6.0, port iOS): aktif + jam mulai/selesai "HH:mm" waktu lokal.</summary>
    public bool SchedulerEnabled { get; set; }
    public string SchedulerStart { get; set; } = "22:00";
    public string SchedulerEnd { get; set; } = "06:00";
    /// <summary>Link clipboard yang sudah pernah ditawarkan (v0.6.0 — masing-masing sekali saja).</summary>
    public List<string> ClipboardOfferedLinks { get; set; } = new();

    /// <summary>Grup tab browser (v0.6.0, port iOS) + penugasan tabId → groupId.</summary>
    public List<TabGroup> TabGroups { get; set; } = new();
    public Dictionary<string, string> TabGroupAssignments { get; set; } = new();
    /// <summary>Pengaturan per situs (v0.6.0, port iOS): host → setting.</summary>
    public Dictionary<string, SiteSetting> SiteSettings { get; set; } = new();
    /// <summary>Bahasa target terjemah halaman (v0.6.0, port iOS; default Indonesia).</summary>
    public string TranslateTargetLang { get; set; } = "id";
    /// <summary>Mode agen AI (v0.6.0, port iOS; default mati — alat hanya jalan dengan persetujuan per panggilan).</summary>
    public bool AiAgentEnabled { get; set; }

    /// <summary>Gestur sentuh (v0.8.2, port iOS gestureEdgeSwipe): geser tepi back/forward + tarik refresh di Android. Default nyala; di desktop tidak berpengaruh (Chromium mengatur navigasi sentuh sendiri).</summary>
    public bool GesturesEnabled { get; set; } = true;

    /// <summary>Keadaan sidebar desktop (v0.8.7 redesign H1):
    /// 0 = penuh, 1 = rel ikon saja, 2 = sembunyi total.
    /// Default rel ikon supaya konten web jadi pusat (syarat Ruslim:
    /// tidak terlalu full). Diingat antar-restart; Android mengabaikan.</summary>
    public int SidebarState { get; set; } = 1;
    /// <summary>Bookmarks bar tampil (v0.8.13, Ctrl+Shift+O).</summary>
    public bool ShowBookmarksBar { get; set; }
    /// <summary>Penyedia DNS over HTTPS: off/google/cloudflare/quad9
    /// (v0.8.13, argumen CEF saat start).</summary>
    public string DohProvider { get; set; } = "off";
    /// <summary>MJR Sync endpoint Worker Cloudflare (v0.8.13);
    /// kosong = sync mati. Token per perangkat, bisa dicabut di Worker.</summary>
    public string SyncEndpoint { get; set; } = "";
    public string SyncToken { get; set; } = "";
    public string SyncDeviceId { get; set; } = "";
    public long SyncVersion { get; set; }
    public long SyncLastUnixMs { get; set; }
    /// <summary>Hide Distracting Items: selector per host (v0.8.15).</summary>
    public Dictionary<string, List<string>> HideRules { get; set; } = new();
    public List<WebAppEntry> WebApps { get; set; } = new();
    public List<string> Profiles { get; set; } = new() { "Pribadi", "Kerja" };
    public bool HideIpEnabled { get; set; }
    /// Daftar profil proxy tersimpan (port iOS v1.3.51).
    public List<ProxyProfile> ProxyProfiles { get; set; } = new();
    /// <summary>Wallpaper halaman awal ala Safari (v0.8.16): none/aurora/sunset/ocean/graphite.</summary>
    public string StartPageWallpaper { get; set; } = "aurora";

    /// <summary>Toast saat unduhan selesai (v0.8.8, port iOS
    /// notificationsEnabled). Default nyala.</summary>
    public bool DownloadToastEnabled { get; set; } = true;
    /// <summary>PIN kunci kata sandi (PBKDF2; bukan Windows Hello —
    /// Hello asli butuh proyeksi WinRT, belum aktif).</summary>
    public string? PasswordsPinHash { get; set; }
    public string? PasswordsPinSalt { get; set; }
    /// <summary>Skala antarmuka 0.8-1.5 (chrome saja).</summary>
    public double InterfaceScale { get; set; } = 1.0;
    /// <summary>system | premium-dark | premium-light.</summary>
    public string ThemeVariant { get; set; } = "system";
    /// <summary>id/en/es/fr/de/ar — cakupan menu utama.</summary>
    public string UiLanguage { get; set; } = "id";
    /// <summary>Unduhan lanjutan (port iOS, v0.8.9).</summary>
    public bool DownloadAutoResume { get; set; }
    public bool DownloadStartPaused { get; set; }
    public bool DownloadFastMode { get; set; }
    public int DownloadMaxConcurrent { get; set; } = 5;
    public long DownloadSpeedLimitKbps { get; set; }
    public bool DownloadShutdownAfter { get; set; }
    /// <summary>Host yang tidak pernah ditawari simpan login.</summary>
    public List<string> PasswordNeverSaveHosts { get; set; } = new();

    /// <summary>HTTPS-Only (ronde 2 F6a, default mati = perilaku lama): naikkan navigasi http -&gt; https di titik masuk navigasi; localhost/LAN/IP privat + daftar pengecualian tidak dinaikkan.</summary>
    public bool HttpsOnlyEnabled { get; set; }
    /// <summary>Pengecualian HTTPS-Only: host (cocok persis/subdomain).</summary>
    public List<string> HttpsOnlyExceptions { get; set; } = new();
    /// <summary>Perlindungan pelacakan Ketat (ronde 2 F6b, default mati = Standar/perilaku lama): mengendalikan injeksi tracking-protection.js; pemblokiran subresource tingkat CEF masih berutang.</summary>
    public bool TrackingProtectionStrict { get; set; }

    /// <summary>Mesin pencari halaman awal (v0.7.0, port iOS SearchEngine; default Google).</summary>
    public string SearchEngine { get; set; } = "Google";
    /// <summary>Zoom per situs (v0.7.0, port iOS siteZoom): host bersih → skala, 1.0 = 100%.</summary>
    public Dictionary<string, double> SiteZoom { get; set; } = new();
    /// <summary>Bookmark / favorit halaman awal (v0.7.0, port iOS browserSettings.bookmarks).</summary>
    public List<Bookmark> Bookmarks { get; set; } = new();
    /// <summary>Seksi halaman awal + visibilitasnya (v0.7.0, port iOS StartPageSectionConfig).</summary>
    public List<StartPageSectionConfig> StartPageSections { get; set; } = StartPageSectionConfig.Defaults();

    /// <summary>Proxy + DNS kustom (v0.7.0 Batch C, port iOS Models.swift).</summary>
    public ProxySettings Proxy { get; set; } = new();

    /// <summary>
    /// ID ekstensi Chrome Web Store yang dikonfigurasi (Batch F v0.7.0, port iOS).
    /// Ditulis ke "External Extensions" profil CEF; Chromium mengunduh + memasang
    /// sendiri di latar belakang, aktif luncuran berikutnya.
    /// </summary>
    public List<string> WebStoreExtensionIds { get; set; } = new();

    /// <summary>
    /// Folder ekstensi unpacked (Batch F v0.7.0). Windows: dimuat saat start lewat
    /// flag --load-extension (CefSharp 156 tidak punya API LoadExtension).
    /// Linux: dimuat langsung lewat CefGlue, daftar ini hanya cadangan.
    /// </summary>
    public List<string> UnpackedExtensionPaths { get; set; } = new();

    // --- Ekstensi browser: aturan capture + registrasi host (bagian 3c/3e/3f, aditif) ---
    // Nama JSON snake_case = nama upstream CaptureRules/Settings supaya host
    // (bagian 1) yang membaca file settings yang sama menemukan field yang
    // sama. File: mjr_settings.json di DownloadPaths.AppDataFolder
    // (Windows %APPDATA%\MisterDownloadManager, Linux ~/.config/MisterDownloadManager).
    // Default mengikuti upstream; perilaku lama dipertahankan karena tidak
    // ada host/ekstensi yang menangkap apa pun sebelum host didaftarkan.
    /// <summary>Integrasi browser lanjutan (upstream "advanced_integration"); mati = host menolak semua hand-off.</summary>
    [JsonPropertyName("advanced_integration")]
    public bool AdvancedIntegration { get; set; } = true;
    /// <summary>On/off per browser (upstream "browsers"): nama browser → tangkap dari browser itu? Tidak ada di daftar = diizinkan.</summary>
    [JsonPropertyName("browsers")]
    public Dictionary<string, bool> CaptureBrowsers { get; set; } = new();
    /// <summary>Tipe file yang diambil, dipisah spasi, pola "R0*" = awalan (upstream "auto_types").</summary>
    [JsonPropertyName("auto_types")]
    public string CaptureAutoTypes { get; set; } = CaptureRules.DefaultAutoTypes;
    /// <summary>Situs yang dikecualikan, dipisah spasi, "*.example.com" = subdomain juga (upstream "excluded_sites").</summary>
    [JsonPropertyName("excluded_sites")]
    public string CaptureExcludedSites { get; set; } = CaptureRules.DefaultExcludedSites;
    /// <summary>Alamat yang dibiarkan ke browser, cocok persis per URL (upstream "excluded_addresses").</summary>
    [JsonPropertyName("excluded_addresses")]
    public List<string> CaptureExcludedAddresses { get; set; } = new();
    /// <summary>Ambil juga tipe yang akan dibuka browser sendiri (upstream "capture_opened").</summary>
    [JsonPropertyName("capture_opened")]
    public bool CaptureOpened { get; set; } = true;
    /// <summary>File lebih kecil dari ini (KB) dibiarkan ke browser; 0 = semua ukuran (upstream "capture_min_kb").</summary>
    [JsonPropertyName("capture_min_kb")]
    public long CaptureMinKb { get; set; } = 0;
    /// <summary>Keputusan handler torrent upstream ("torrent_handler"): null = belum diputuskan = diambil. Mengalahkan <see cref="TakesTorrents"/>.</summary>
    [JsonPropertyName("torrent_handler")]
    public bool? CaptureTorrentHandler { get; set; }
    /// <summary>Ambil file .torrent (efektif bila <see cref="CaptureTorrentHandler"/> null).</summary>
    [JsonPropertyName("takes_torrents")]
    public bool TakesTorrents { get; set; } = true;
    /// <summary>Ambil link magnet.</summary>
    [JsonPropertyName("takes_magnets")]
    public bool TakesMagnets { get; set; } = true;
    /// <summary>"Jangan tanya lagi" penawaran ekstensi (upstream "extension_never_ask").</summary>
    [JsonPropertyName("extension_never_ask")]
    public bool ExtensionNeverAsk { get; set; }
    /// <summary>ID ekstensi Chromium yang didaftarkan pengguna (Load Unpacked) → allowed_origins manifest host. Banyak ID didukung.</summary>
    [JsonPropertyName("extension_host_ids")]
    public List<string> ExtensionHostIds { get; set; } = new();
    /// <summary>ID add-on Firefox MJR (bagian 1); kosong = belum ditentukan.</summary>
    [JsonPropertyName("extension_firefox_id")]
    public string ExtensionFirefoxId { get; set; } = "";
    /// <summary>Path exe host (Mjr.NativeHost.exe) bila tidak di samping exe app; kosong = auto-detect.</summary>
    [JsonPropertyName("extension_host_exe_path")]
    public string ExtensionHostExePath { get; set; } = "";
    /// <summary>Penawaran satu-kali setelah registrasi host sudah ditampilkan (jendela Ekstensi Browser itu sendiri).</summary>
    [JsonPropertyName("extension_registration_offer_shown")]
    public bool ExtensionRegistrationOfferShown { get; set; }

    public bool IsBuiltinEnabled(string id) =>
        !BuiltinScripts.TryGetValue(id, out var v) || v;

    public void SetBuiltinEnabled(string id, bool value) => BuiltinScripts[id] = value;

    public string? GetDebridKey(DebridService service) =>
        DebridKeys.TryGetValue(service.ToString(), out var k) ? k : null;

    public void SetDebridKey(DebridService service, string? key)
    {
        if (string.IsNullOrWhiteSpace(key)) DebridKeys.Remove(service.ToString());
        else DebridKeys[service.ToString()] = key.Trim();
    }

    public static MjrSettings Load()
    {
        try
        {
            var path = DownloadPaths.ResolveDataPath("mjr_settings.json", "mdm_settings.json");
            if (!File.Exists(path)) return new MjrSettings();
            var migrated = !string.Equals(path, Path.Combine(DownloadPaths.AppDataFolder, "mjr_settings.json"), StringComparison.Ordinal);
            var json = File.ReadAllText(path);
            var settings = JsonSerializer.Deserialize<MjrSettings>(json) ?? new MjrSettings();
            if (migrated)
            {
                // Migrasi sekali jalan dari nama lama (v0.8.0) ke nama baru.
                settings.Save();
                DownloadPaths.DeleteLegacyDataFile("mdm_settings.json");
            }
            return settings;
        }
        catch
        {
            return new MjrSettings();
        }
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(DownloadPaths.AppDataFolder);
            var path = Path.Combine(DownloadPaths.AppDataFolder, "mjr_settings.json");
            var json = JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(path, json);
        }
        catch
        {
            // Pengaturan gagal disimpan — app tetap jalan.
        }
    }
}

public sealed record WebAppEntry(string Name, string Url);
