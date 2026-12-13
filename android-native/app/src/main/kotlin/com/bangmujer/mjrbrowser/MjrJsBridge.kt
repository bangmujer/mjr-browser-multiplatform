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
