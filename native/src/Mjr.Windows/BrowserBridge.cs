using CefSharp;
using CefSharp.Wpf;
using Mjr.Core;

namespace Mjr.Windows;

/// <summary>
/// JS → C# bridge untuk browser WPF. Skrip bersama memanggil
/// MjrLog / MjrMedia / MjrShare / MjrDevTools / MjrMeterOCR
/// .postMessage(...); CefSharp mengekspos kelimanya sebagai bound
/// object (CefSharp 156: binding selalu async —
/// Register(name, obj) tanpa parameter isAsync; JS tidak pernah await
/// hasilnya, jadi fire-and-forget aman).
///
/// Objek didaftarkan SEBELUM navigasi pertama (MainWindow memanggil
/// konstruktor ini lalu Load(startUrl) sendiri, bukan Address di XAML),
/// dan skrip bersama diinjeksikan tiap main frame selesai dimuat
/// (konteks JS dibuat ulang tiap navigasi; skrip menjaga diri dengan
/// flag window.__mjr* per halaman).
///
/// MjrLog dirutekan tiga arah: JSON {mjrForensic: true} → ForensicStore,
/// JSON {mjrEval: true} → penyelesaian EvalAsync yang menunggu,
/// sisanya → LogMessage (debug/status bar).
/// MjrMeterOCR ada di semua halaman (CefSharp tidak bisa lepas-pasang
/// bound object per halaman), tetapi auto-normal.js hanya menampilkan
/// tombol "Baca meter" di host inspeksi + kartu arus/tegangan, dan
/// MainWindow juga memeriksa host sebelum membuka konfirmasi.
/// </summary>
public sealed class BrowserBridge
{
    private readonly ChromiumWebBrowser _browser;
    private string? _injectionScript;

    /// <summary>Nonce bridge per tab (v0.8.7): prelude injeksi
    /// membungkus channel Mjr* dengan nonce ini; pesan channel tanpa
    /// nonce yang cocok dibuang (situs tidak bisa spoof bridge).</summary>
    private readonly string _bridgeNonce = BridgeNonce.Generate();

    /// <summary>Log dari halaman (MjrLog). Isi bebas — untuk debug.</summary>
    public event Action<string>? LogMessage;

    /// <summary>Media ditemukan di halaman (MjrMedia): JSON {type, url}.</summary>
    public event Action<string>? MediaFound;

    /// <summary>Tombol "Unduh di MJR Browser" di halaman share Terabox (MjrShare):
    /// JSON info share untuk di-prefill ke tab Unduh (slice 2).</summary>
    public event Action<string>? ShareRequested;

    /// <summary>Pesan DevTools dari halaman (MjrDevTools): JSON {kind: ...}.</summary>
    public event Action<string>? DevToolsMessage;

    /// <summary>Pesan baca meter dari halaman (MjrMeterOCR, tahap E1): JSON payload auto-normal.js.</summary>
    public event Action<string>? MeterMessage;

    /// <summary>Submit form login terdeteksi (login-capture.js).
    /// Dicegat sebelum LogMessage supaya kata sandi tidak pernah
    /// sampai status bar/log.</summary>
    public event Action<LoginSubmission>? LoginSubmitted;

    /// <summary>Frame utama selesai dimuat: (url, kode status HTTP). Dipakai sheet error HTTP (F2).</summary>
    public event Action<string, int>? LoadFinished;

    public BrowserBridge(ChromiumWebBrowser browser)
    {
        _browser = browser;
        var log = new MjrChannel();
        var media = new MjrChannel();
        var share = new MjrChannel();
        var devTools = new MjrChannel();
        var meter = new MjrChannel();
        log.Message += m => { if (BridgeNonce.TryUnwrap(m, _bridgeNonce, out var p)) OnLogMessage(p); };
        media.Message += m => { if (BridgeNonce.TryUnwrap(m, _bridgeNonce, out var p)) MediaFound?.Invoke(p); };
        share.Message += m => { if (BridgeNonce.TryUnwrap(m, _bridgeNonce, out var p)) ShareRequested?.Invoke(p); };
        devTools.Message += m => { if (BridgeNonce.TryUnwrap(m, _bridgeNonce, out var p)) DevToolsMessage?.Invoke(p); };
        meter.Message += m => { if (BridgeNonce.TryUnwrap(m, _bridgeNonce, out var p)) MeterMessage?.Invoke(p); };
        browser.JavascriptObjectRepository.Register("MjrLog", log);
        browser.JavascriptObjectRepository.Register("MjrMedia", media);
        browser.JavascriptObjectRepository.Register("MjrShare", share);
        browser.JavascriptObjectRepository.Register("MjrDevTools", devTools);
        browser.JavascriptObjectRepository.Register("MjrMeterOCR", meter);
        browser.FrameLoadEnd += OnFrameLoadEnd;
        browser.AddressChanged += (_, _) =>
        {
            try { ForensicStore.Instance.SetHost(_browser.Address); } catch { }
        };
    }

    /// <summary>Scope tab pemilik bridge (id tab) — diteruskan ke ForensicStore supaya breakpoint tahu tab asalnya.</summary>
    public string Scope { get; set; } = "";

    private void OnLogMessage(string message)
    {
        if (LoginCapture.TryParse(message) is { } login)
        {
            LoginSubmitted?.Invoke(login);
            return;
        }
        // v0.8.8 BlockStats: laporan blokir pelacak dari
        // tracking-protection.js (hanya mode Ketat yang memblokir).
        if (message.StartsWith("MJR_BLOCKSTAT|", StringComparison.Ordinal))
        {
            var parts = message.Split('|');
            if (parts.Length == 3)
                BlockStatsStore.Record(parts[1], parts[2]);
            return;
        }
        if (ForensicStore.Instance.RecordFromJson(message, Scope))
        {
            MjrDebug.Log("forensic recorded");
            return;
        }
        if (ForensicStore.Instance.TryCompleteEval(message, out var id, out var result))
        {
            lock (_pendingEvals)
            {
                if (_pendingEvals.TryGetValue(id, out var tcs))
                {
                    _pendingEvals.Remove(id);
                    tcs.TrySetResult(result);
                }
            }
            return;
        }
        LogMessage?.Invoke(message);
    }

    private readonly Dictionary<string, TaskCompletionSource<string>> _pendingEvals = new();

    /// <summary>Evaluasi JS dengan nilai balik (CefSharp EvaluateScriptAsync).
    /// Dipakai halaman Forensik (judul, daftar skrip, storage, probe).</summary>
    public async Task<string> EvalAsync(string js, int timeoutMs = 10000)
    {
        var main = _browser.GetMainFrame();
        if (main == null) return "";
        try
        {
            using var cts = new CancellationTokenSource(timeoutMs);
            var res = await main.EvaluateScriptAsync(js).WaitAsync(cts.Token);
            if (!res.Success) return "";
            return res.Result?.ToString() ?? "";
        }
        catch
        {
            return "";
        }
    }

    /// <summary>Isi otomatis kata sandi untuk host halaman saat ini.
    /// Mengembalikan situs yang diisi, atau null bila tidak ada
    /// kredensial tersimpan / tidak ada kolom kata sandi.</summary>
    public string? AutofillForCurrentHost()
    {
        Uri uri;
        try { uri = new Uri(_browser.Address); } catch { return null; }
        // v0.8.7 (audit keamanan): jangan isi kata sandi ke halaman
        // HTTP — host sama pun bisa disadap/di-MITM di jaringan lokal.
        // Pengecualian loopback (dev lokal), pola browser modern.
        if (!AutofillPolicy.IsSchemeAllowed(uri)) return null;
        var entries = PasswordStore.ForHost(uri.Host);
        if (entries.Count == 0) return null;
        var main = _browser.GetMainFrame();
        if (main == null) return null;
        main.ExecuteJavaScriptAsync(AutofillScript.Build(entries[0]));
        return entries[0].Site;
    }

    /// <summary>Bangun ulang skrip injeksi (sesudah saklar userscript /
    /// pengaturan berubah). Dipanggil UI setelah dialog ditutup.</summary>
    public void RefreshInjectionScript() => _injectionScript = null;

    private string BuildCurrentInjectionScript()
    {
        var settings = MjrSettings.Load();
        var us = new UserscriptManager();
        us.Load();
        return BrowserScripts.BuildInjectionScript(
            enabledBuiltins: us.EnabledBuiltinIds(settings),
            customScripts: us.EnabledCustomSources(),
            trackingProtectionStrict: settings.TrackingProtectionStrict,
            bridgeNonce: _bridgeNonce);
    }

    private void OnFrameLoadEnd(object? sender, FrameLoadEndEventArgs e)
    {
        if (!e.Frame.IsMain) return;
        try
        {
            LoadFinished?.Invoke(e.Frame.Url, e.HttpStatusCode);
        }
        catch { }
        try
        {
            _injectionScript ??= BuildCurrentInjectionScript();
            // Guard IsValid (bug Cubmu QA v0.8.28): frame bisa berganti
            // navigasi sebelum injeksi; lewati frame tak valid.
            if (e.Frame.IsValid)
                e.Frame.ExecuteJavaScriptAsync(_injectionScript);
        }
        catch (Exception ex)
        {
            // Injeksikan gagal (mis. shared-js tidak ikut ter-copy):
            // jangan jatuhkan browser, laporkan lewat status bar.
            LogMessage?.Invoke("inject gagal: " + ex.Message);
        }
    }
}

/// <summary>Satu channel JS → C#. CefSharp mengekspos method publik
/// sebagai fungsi JS; nama method sudah camelCase (postMessage).</summary>
public sealed class MjrChannel
{
    public event Action<string>? Message;

    public void postMessage(string message) => Message?.Invoke(message);
}
