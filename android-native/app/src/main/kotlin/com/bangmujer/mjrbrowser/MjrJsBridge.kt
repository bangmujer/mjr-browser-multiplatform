package com.bangmujer.mjrbrowser

import android.content.Context
import android.webkit.JavascriptInterface
import android.webkit.WebView

/**
 * JS → Kotlin bridge untuk tab Browser. Skrip bersama memanggil
 * MjrLog / MjrMedia / MjrShare .postMessage(...); WebView mengekspos
 * ketiganya lewat addJavascriptInterface (satu objek + satu method
 * postMessage per channel, sama seperti webview_flutter).
 *
 * File .js dibaca dari assets (dicopy saat build dari native/shared-js
 * oleh task copySharedJs di app/build.gradle.kts — satu sumber, tidak
 * ada duplikat di repo). Placeholder diganti seperti builder Dart
 * (buildLiftScript / buildTimerBypassScript).
 */
class MjrChannel(private val onMessage: (String) -> Unit) {
    @JavascriptInterface
    fun postMessage(message: String) {
        onMessage(message)
    }
}

/**
 * Channel baca meter (Batch E, Tahap E1): pola yang sama persis dengan
 * MjrChannel — satu objek + satu method postMessage. HANYA dipakai
 * untuk window.MjrMeterOCR di halaman inspeksi (lihat MeterOcrFlow);
 * channel lain di atas tidak berubah.
 */
class MjrMeterChannel(private val onMessage: (String) -> Unit) {
    @JavascriptInterface
    fun postMessage(message: String) {
        onMessage(message)
    }
}

/**
 * Nonce bridge JS → native per WebView (v0.8.7, audit keamanan
 * 2026-12-14; cerminan Mjr.Core BridgeNonce): channel Mjr* terekspos
 * ke semua situs, jadi tiap pesan sah wajib diawali nonce yang hanya
 * diketahui prelude injeksi (closure) dan sisi native. Pesan tanpa
 * nonce yang cocok dibuang — situs tidak bisa spoof bridge.
 */
object BridgeNonce {
    /** Nonce baru: 16 byte acak kriptografis, hex 32 karakter. */
    fun generate(): String {
        val bytes = ByteArray(16)
        java.security.SecureRandom().nextBytes(bytes)
        return bytes.joinToString("") { "%02x".format(it) }
    }

    /** Validasi + kupas nonce di depan pesan ("<nonce>\n<payload>").
     * Null = pesan bukan dari skrip injeksi MJR, buang. */
    fun tryUnwrap(message: String, nonce: String): String? {
        if (nonce.isEmpty() || message.length <= nonce.length) return null
        if (message[nonce.length] != '\n') return null
        val given = message.substring(0, nonce.length)
            .toByteArray(Charsets.US_ASCII)
        val expected = nonce.toByteArray(Charsets.US_ASCII)
        if (!java.security.MessageDigest.isEqual(given, expected)) return null
        return message.substring(nonce.length + 1)
    }

    /** Prelude pembungkus channel: sama persis dengan
     * Mjr.Core BrowserScripts.BridgeWrapPreludeJs. */
    fun wrapPreludeJs(nonce: String): String = """
        (function () {
          try {
            var n = "$nonce";
            ["MjrLog", "MjrMedia", "MjrShare", "MjrDevTools", "MjrMeterOCR"].forEach(function (name) {
              var orig = window[name];
              if (!orig || typeof orig.postMessage !== "function" || orig.__mjrWrapped) return;
              var wrapped = {
                postMessage: function (m) { try { orig.postMessage(n + "\n" + m); } catch (e) {} }
              };
              wrapped.__mjrWrapped = true;
              try { window[name] = wrapped; } catch (e) {}
            });
          } catch (e) {}
        })();
        """.trimIndent()
}

object MjrJsBridge {
    // Urutan injeksi = urutan di Mjr.Core BrowserScripts (lift dulu).
    private val SCRIPT_FILES = listOf(
        "lift.js",
        "gallery-unlock.js",
        "media-detector.js",
        "adblock.js",
        "sponsored-feed.js",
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
        "devtools-bridge.js"
    )

    /** Pasang channel bridge + buat nonce per WebView (v0.8.7).
     * Mengembalikan nonce: pemanggil wajib meneruskannya ke
     * [buildInjectionScript] (prelude pembungkus) dan ke
     * [attachMeter] supaya pesan sah terbawa nonce. */
    fun attach(
        webView: WebView,
        onLog: (String) -> Unit,
        onMedia: (String) -> Unit,
        onShare: (String) -> Unit,
        onDevTools: (String) -> Unit = {}
    ): String {
        val nonce = BridgeNonce.generate()
        fun guarded(handler: (String) -> Unit): (String) -> Unit = { msg ->
            BridgeNonce.tryUnwrap(msg, nonce)?.let(handler)
        }
        webView.addJavascriptInterface(MjrChannel(guarded(onLog)), "MjrLog")
        webView.addJavascriptInterface(MjrChannel(guarded(onMedia)), "MjrMedia")
        webView.addJavascriptInterface(MjrChannel(guarded(onShare)), "MjrShare")
        webView.addJavascriptInterface(MjrChannel(guarded(onDevTools)), "MjrDevTools")
        return nonce
    }

    /**
     * Pasang bridge baca meter (Batch E, Tahap E1). TIDAK dipanggil
     * dari [attach] — hanya dari MeterOcrFlow.syncBridgeForUrl, yang
     * memasangnya khusus di halaman inspeksi dan melepasnya di
     * halaman lain, supaya window.MjrMeterOCR tidak muncul di situs
     * lain. Fungsi attach() lama tidak berubah.
     */
    fun attachMeter(webView: WebView, bridgeNonce: String, onMessage: (String) -> Unit) {
        webView.addJavascriptInterface(
            MjrMeterChannel { msg ->
                BridgeNonce.tryUnwrap(msg, bridgeNonce)?.let(onMessage)
            },
            "MjrMeterOCR"
        )
    }

    /** Lepas bridge baca meter (halaman bukan inspeksi). */
    fun detachMeter(webView: WebView) {
        try {
            webView.removeJavascriptInterface("MjrMeterOCR")
        } catch (_: Exception) {
            // WebView lama / sudah dilepas — bukan kegagalan alur.
        }
    }

    /** Satu skrip injeksi untuk tiap halaman selesai dimuat.
     * enabledFiles = file bawaan yang aktif (null = semua); customScripts
     * = sumber script kustom yang aktif, ditempel sesudah bawaan. */
    fun buildInjectionScript(
        context: Context,
        chromeHeightPx: Int = 64,
        compressPhotos: Boolean = true,
        timerMode: String = "both",
        autoClickGetLink: Boolean = true,
        enabledFiles: Set<String>? = null,
        customScripts: List<String>? = null,
        bridgeNonce: String? = null
    ): String {
        val sb = StringBuilder()
        // v0.8.7: prelude pembungkus channel ber-nonce paling dulu,
        // sebelum skrip bersama mana pun memanggil channel Mjr*.
        if (!bridgeNonce.isNullOrEmpty()) {
            sb.append(BridgeNonce.wrapPreludeJs(bridgeNonce)).append('\n')
        }
        for (file in SCRIPT_FILES) {
            if (enabledFiles != null && file !in enabledFiles) continue
            val js = context.assets.open(file).bufferedReader().use { it.readText() }
                .replace("__CHROME_HEIGHT__", chromeHeightPx.toString())
                .replace("__COMPRESS__", compressPhotos.toString())
                .replace("__TIMER_MODE__", timerMode)
                .replace("__AUTO_GET_LINK__", autoClickGetLink.toString())
            sb.append(js).append('\n')
        }
        if (customScripts != null) {
            for (src in customScripts) sb.append(src).append('\n')
        }
        return sb.toString()
    }

    fun inject(webView: WebView, script: String) {
        webView.evaluateJavascript(script, null)
    }
}
