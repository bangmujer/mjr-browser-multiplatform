using System.Text.Json;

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
