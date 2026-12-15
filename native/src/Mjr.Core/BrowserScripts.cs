using System.Globalization;

namespace Mjr.Core;

/// <summary>
/// Shared browser JS (native/shared-js/*.js) — kekuatan browser MJR Browser iOS,
/// di-port verbatim dari kode Flutter (lib/src/browser/*.dart), yang
/// memirror Sources/Browser/ di mjr-browser-ios-macos v1.1.18.
///
/// File-file .js dicopy ke output oleh .csproj (Content link
/// ..\..\shared-js\*.js → shared-js\) dan dibaca dari disk saat runtime,
/// jadi regenerasi via tools/extract-shared-js.py langsung kepakai tanpa
/// rebuild resource. Placeholder diganti seperti builder Dart
/// (buildLiftScript / buildGalleryUnlockScript / buildTimerBypassScript).
/// </summary>
public static class BrowserScripts
{
    /// <summary>Channel JS → C# yang dipakai skrip bersama (satu nama objek
    /// + satu method postMessage per channel, ala webview_flutter).</summary>
    public static readonly string[] ChannelNames = { "MjrLog", "MjrMedia", "MjrShare", "MjrDevTools", "MjrMeterOCR" };

    /// <summary>File .js yang diinjeksikan tiap halaman selesai dimuat,
    /// sesuai urutan dependensi (lift dulu, forensik + offline terakhir).
    /// hide-guard.js TIDAK diinjeksikan sendiri — sudah di-inline di
    /// adblock.js + terabox-cleanup.js. storage-snapshot.js hanya
    /// dipakai on-demand oleh forensik, bukan tiap halaman.</summary>
    private static readonly string[] OrderedFiles =
    {
        "lift.js",
        "gallery-unlock.js",
        "media-detector.js",
        "adblock.js",
        "sponsored-feed.js",
        "login-capture.js",
        "timer-bypass.js",
        "terabox-cleanup.js",
        "terabox-share-button.js",
        "terabox-stream.js",
        "generic-stream.js",
        // Ronde 2 F6b: SEBELUM intercept.js (pembungkus fetch pertama);
        // aktif hanya bila flag __mjrTrackingStrict disetel native.
        "tracking-protection.js",
        "intercept.js",
        "forensic-recorder.js",
        "collect-offline-page.js",
        "auto-normal.js",
        "devtools-bridge.js",
    };

    /// <summary>Nama process message render → browser untuk channel
    /// JS → C# di Linux (CefGlue 120 TIDAK punya CefMessageRouter, jadi
    /// tidak ada window.cefQuery). Argumen: [0] = nama channel
    /// ("MjrLog"/"MjrMedia"/"MjrShare"/"MjrDevTools"/"MjrMeterOCR"), [1] = payload string.
    /// Objek Mjr* di halaman didefinisikan V8 extension di render process
    /// (MjrRenderProcessHandler), bukan lewat shim JS.</summary>
    public const string ProcessMessageName = "MjrMessage";

    /// <summary>Folder shared-js di samping assembly/executable.</summary>
    public static string SharedJsDirectory =>
        Path.Combine(AppContext.BaseDirectory, "shared-js");

    public static string Load(string fileName) =>
        File.ReadAllText(Path.Combine(SharedJsDirectory, fileName));

    /// <summary>Satu skrip injeksi untuk tiap halaman selesai dimuat.
    /// chromeHeightPx = tinggi chrome MJR (dipakai lift.js);
    /// timerMode = "virtualClock" | "resolver" | "both".
    /// enabledBuiltins = id file JS bawaan yang aktif (null = semua);
    /// customScripts = sumber script kustom pengguna (diinjeksikan
    /// setelah script bawaan). trackingProtectionStrict = flag
    /// tracking-protection.js (ronde 2 F6b); false = skrip itu
    /// terinjeksikan tapi tidak aktif. Selalu diawali helper __mjrEval untuk
    /// eval JS berbalikan-nilai di Linux (CefGlue tidak punya
    /// EvaluateScriptAsync — hasilnya diposting balik lewat MjrLog).
    /// bridgeNonce (v0.8.7, audit keamanan): nonce per tab; bila diisi,
    /// prelude membungkus kelima channel Mjr* supaya tiap pesan membawa
    /// nonce di closure (tidak terbaca skrip halaman) dan sisi native
    /// menolak pesan tanpa nonce — situs jahat tidak bisa spoof
    /// media/share/forensik atau menyelesaikan EvalAsync.</summary>
    public static string BuildInjectionScript(
        double chromeHeightPx = 64, bool compressPhotos = true,
        string timerMode = "both", bool autoClickGetLink = true,
        IReadOnlySet<string>? enabledBuiltins = null,
        IEnumerable<string>? customScripts = null,
        bool trackingProtectionStrict = false,
        string? bridgeNonce = null)
    {
        var parts = new List<string>(OrderedFiles.Length + 3);
        if (!string.IsNullOrEmpty(bridgeNonce))
            parts.Add(BridgeWrapPreludeJs.Replace("__BRIDGE_NONCE__", bridgeNonce));
        parts.Add(EvalHelperJs);
        if (trackingProtectionStrict) parts.Add("window.__mjrTrackingStrict = true;");
        foreach (var file in OrderedFiles)
        {
            if (enabledBuiltins != null && !enabledBuiltins.Contains(file)) continue;
            var js = Load(file)
                .Replace("__CHROME_HEIGHT__", chromeHeightPx.ToString("0", CultureInfo.InvariantCulture))
                .Replace("__COMPRESS__", compressPhotos ? "true" : "false")
                .Replace("__TIMER_MODE__", timerMode)
                .Replace("__AUTO_GET_LINK__", autoClickGetLink ? "true" : "false");
            parts.Add(js);
        }
        if (customScripts != null)
        {
            foreach (var js in customScripts) parts.Add(js);
        }
        return string.Join("\n", parts);
    }

    /// <summary>Helper eval berbalikan-nilai (Linux/CefGlue).
    /// window.__mjrEval(id, code) mengevaluasi code lalu memposting
    /// {mjrEval: true, id, result} ke MjrLog; hasil string apa adanya,
    /// selain itu JSON.stringify. Error eval jadi string "ERR: ...".
    /// Dipakai halaman Forensik (judul, daftar skrip, storage, probe).</summary>
    public const string EvalHelperJs = """
        (function () {
          if (window.__mjrEval) return;
          window.__mjrEval = function (id, code) {
            var r;
            try { r = eval(code); } catch (e) { r = 'ERR:' + (e && e.message || e); }
            try {
              MjrLog.postMessage(JSON.stringify({mjrEval: true, id: id,
                result: typeof r === 'string' ? r : JSON.stringify(r)}));
            } catch (_) {}
          };
        })();
        """;

    /// <summary>Prelude pembungkus channel (v0.8.7): menangkap objek
    /// bound asli Mjr* ke closure, mengganti window.Mjr* dengan
    /// pembungkus yang menyisipkan nonce per tab di depan payload.
    /// Nonce hanya hidup di closure ini — skrip halaman yang memanggil
    /// channel sesudah injeksi otomatis terbawa nonce, sedangkan
    /// panggilan langsung ke objek asli (disimpan sebelum injeksi,
    /// atau ditebak) tidak punya nonce dan ditolak sisi native.
    /// Placeholder __BRIDGE_NONCE__ diganti nonce hex per tab.</summary>
    public const string BridgeWrapPreludeJs = """
        (function () {
          // v0.8.20 (QA v0.8.19): CefSharp async binding — objek
          // Register tidak muncul di window sebelum BindObjectAsync,
          // jadi prelude lama melewati wrap dan semua channel mati.
          // Bind dulu (async), lalu wrap nonce; skrip berikutnya
          // memakai window[name] yang sudah ter-wrap saat klik.
          var n = "__BRIDGE_NONCE__";
          function wrap(name, orig) {
            if (!orig || typeof orig.postMessage !== "function" || orig.__mjrWrapped) return;
            var wrapped = {
              postMessage: function (m) { try { orig.postMessage(n + "\n" + m); } catch (e) {} }
            };
            wrapped.__mjrWrapped = true;
            try { window[name] = wrapped; } catch (e) {}
          }
          ["MjrLog", "MjrMedia", "MjrShare", "MjrDevTools", "MjrMeterOCR"].forEach(function (name) {
            try {
              if (window.CefSharp && CefSharp.BindObjectAsync) {
                CefSharp.BindObjectAsync(name).then(function () { wrap(name, window[name]); });
              } else {
                wrap(name, window[name]);
              }
            } catch (e) {}
          });
        })();
        """;
}

/// <summary>Nonce bridge JS → native per tab (v0.8.7, audit keamanan
/// 2026-12-14): channel Mjr* terekspos ke semua situs, jadi tiap pesan
/// sah wajib diawali nonce yang hanya diketahui prelude injeksi
/// (closure) dan sisi native. Pesan tanpa nonce yang cocok dibuang.</summary>
public static class BridgeNonce
{
    /// <summary>Nonce baru: 16 byte acak kriptografis, hex 32 karakter.</summary>
    public static string Generate() =>
        Convert.ToHexString(
            System.Security.Cryptography.RandomNumberGenerator.GetBytes(16))
            .ToLowerInvariant();

    /// <summary>Validasi + kupas nonce di depan pesan
    /// ("&lt;nonce&gt;\n&lt;payload&gt;"). Perbandingan waktu-tetap.
    /// False = pesan bukan dari skrip injeksi MJR, buang.</summary>
    public static bool TryUnwrap(string message, string nonce, out string payload)
    {
        payload = "";
        if (string.IsNullOrEmpty(nonce) || message.Length <= nonce.Length)
            return false;
        if (message[nonce.Length] != '\n') return false;
        var given = System.Text.Encoding.ASCII.GetBytes(message[..nonce.Length]);
        var expected = System.Text.Encoding.ASCII.GetBytes(nonce);
        if (!System.Security.Cryptography.CryptographicOperations
                .FixedTimeEquals(given, expected))
            return false;
        payload = message[(nonce.Length + 1)..];
        return true;
    }
}
