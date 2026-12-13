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

object MjrJsBridge {
    // Urutan injeksi = urutan di Mjr.Core BrowserScripts (lift dulu).
    private val SCRIPT_FILES = listOf(
        "lift.js",
        "gallery-unlock.js",
        "media-detector.js",
        "adblock.js",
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

    fun attach(
        webView: WebView,
        onLog: (String) -> Unit,
        onMedia: (String) -> Unit,
        onShare: (String) -> Unit,
        onDevTools: (String) -> Unit = {}
    ) {
        webView.addJavascriptInterface(MjrChannel(onLog), "MjrLog")
        webView.addJavascriptInterface(MjrChannel(onMedia), "MjrMedia")
        webView.addJavascriptInterface(MjrChannel(onShare), "MjrShare")
        webView.addJavascriptInterface(MjrChannel(onDevTools), "MjrDevTools")
    }

    /**
     * Pasang bridge baca meter (Batch E, Tahap E1). TIDAK dipanggil
     * dari [attach] — hanya dari MeterOcrFlow.syncBridgeForUrl, yang
     * memasangnya khusus di halaman inspeksi dan melepasnya di
     * halaman lain, supaya window.MjrMeterOCR tidak muncul di situs
     * lain. Fungsi attach() lama tidak berubah.
     */
    fun attachMeter(webView: WebView, onMessage: (String) -> Unit) {
        webView.addJavascriptInterface(MjrMeterChannel(onMessage), "MjrMeterOCR")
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
        customScripts: List<String>? = null
    ): String {
        val sb = StringBuilder()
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
