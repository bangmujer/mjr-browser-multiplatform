package com.bangmujer.mjrbrowser

import android.content.Context
import androidx.core.content.ContextCompat
import androidx.webkit.ProxyConfig
import androidx.webkit.ProxyController
import androidx.webkit.WebViewFeature

/**
 * Proxy untuk WebView browsing (Batch B, v0.8.4-batch-B).
 *
 * Bukti API (androidx.webkit 1.12.1, sudah jadi dependensi):
 * ProxyController.setProxyOverride(ProxyConfig, Executor, Runnable)
 * mengatur override proses untuk SEMUA WebView di app; getInstance()
 * melempar UnsupportedOperationException bila fitur PROXY_OVERRIDE
 * tidak didukung — karena itu selalu cek WebViewFeature dulu.
 * ProxyConfig.Builder.addProxyRule menerima skema HTTP, HTTPS, atau
 * SOCKS (dok. resmi ProxyConfig.Builder; default port SOCKS 1080) —
 * jadi SOCKS5 BISA untuk browsing, berlawanan dengan dugaan awal
 * "ProxyController hanya HTTP". Bentuk "socks://host:port" dipakai
 * Privacy Browser untuk Tor dan contoh SOCKS ProxyController lainnya.
 *
 * Batas jujur:
 * - TIDAK ada aturan addDirect() — sengaja, supaya proxy yang tidak
 *   terjangkau menghasilkan error muat halaman yang kelihatan, BUKAN
 *   bypass diam-diam ke koneksi langsung.
 * - Override berlaku untuk koneksi yang dibuka SETELAH listener dipanggil;
 *   pemanggil (ToolsFragment) me-reload tab aktif di callback.
 * - Override mengabaikan proxy sistem yang ada (dok. setProxyOverride);
 *   saat proxy dimatikan, clearProxyOverride mengembalikan proxy sistem.
 * - DNS kustom tetap hanya tersimpan (tidak dipakai WebView).
 * - Perangkat yang WebView-nya tidak mendukung PROXY_OVERRIDE:
 *   apply() melaporkan gagal lewat onDone, browsing tetap langsung
 *   seperti sebelumnya — dan itu dilaporkan, bukan disembunyikan.
 */
object WebViewProxy {

    /** True bila WebView perangkat mendukung override proxy. */
    fun isSupported(): Boolean = try {
        WebViewFeature.isFeatureSupported(WebViewFeature.PROXY_OVERRIDE)
    } catch (_: Exception) {
        false
    }

    /**
     * Terapkan pengaturan proxy tersimpan ke semua WebView.
     * [onDone] dipanggil di main thread: (berhasil, pesanErrorBilaGagal).
     * Proxy mati / host kosong = clearProxyOverride (kembali ke proxy sistem).
     */
    fun apply(context: Context, onDone: ((applied: Boolean, error: String?) -> Unit)? = null) {
        if (!isSupported()) {
            onDone?.invoke(false, "WebView perangkat ini tidak mendukung ProxyController (PROXY_OVERRIDE).")
            return
        }
        val settings = MjrSettings(context)
        val proxy = MjrProxy.resolve(
            settings.proxyEnabled, settings.proxyHost, settings.proxyPort, settings.proxyType
        )
        val executor = ContextCompat.getMainExecutor(context)
        try {
            if (proxy == null) {
                ProxyController.getInstance().clearProxyOverride(
                    executor, Runnable { onDone?.invoke(true, null) }
                )
            } else {
                val ruleUrl = MjrProxy.proxyRuleUrl(
                    settings.proxyHost, settings.proxyPort,
                    MjrProxy.isSocksType(settings.proxyType)
                )
                val config = ProxyConfig.Builder().addProxyRule(ruleUrl).build()
                ProxyController.getInstance().setProxyOverride(
                    config, executor, Runnable { onDone?.invoke(true, null) }
                )
            }
        } catch (e: UnsupportedOperationException) {
            onDone?.invoke(false, "ProxyController tidak didukung: ${e.message}")
        } catch (e: IllegalArgumentException) {
            // ProxyConfig tidak valid (mis. host tidak memenuhi RFC 3986).
            onDone?.invoke(false, "Konfigurasi proxy tidak valid: ${e.message}")
        } catch (e: Exception) {
            onDone?.invoke(false, e.message ?: e.toString())
        }
    }
}
