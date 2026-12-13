package com.bangmujer.mjrbrowser

import java.net.HttpURLConnection
import java.net.InetSocketAddress
import java.net.Proxy
import java.net.URL

/**
 * Resolusi konfigurasi proxy dari pengaturan pengguna (Batch B, v0.8.4-batch-B).
 *
 * Murni (tanpa Context/Android) supaya bisa diuji unit tanpa jaringan:
 * masukan = nilai mentah MjrSettings, keluaran = java.net.Proxy / ApiProxy
 * / URL aturan ProxyController, atau null bila proxy mati / tidak valid.
 *
 * Aturan jujur: proxy MATI atau host kosong / port di luar 1-65535 =
 * langsung (null) — pemanggil TIDAK boleh memakai proxy sebagian.
 * Proxy NYALA = semua koneksi pemanggil lewat proxy; kegagalan proxy
 * HARUS diteruskan sebagai error, tidak pernah fallback diam-diam ke
 * koneksi langsung. Tidak ada bypass list: tidak ada host yang dikecualikan.
 */
/**
 * Nilai mentah pengaturan proxy (F1, ronde 2): pembawa murni tanpa
 * Context supaya klien objek/kelas yang tidak punya jalur Context
 * tetap bisa menerima pengaturan lewat overload/konstruktor baru
 * tanpa mengubah signature lama. null (bukan ProxySettings) di
 * overload klien = perilaku lama = koneksi langsung.
 */
data class ProxySettings(
    val enabled: Boolean,
    val host: String,
    val port: Int,
    val type: String
)

object MjrProxy {

    /** "SOCKS5"/"SOCKS" (apa pun kapitalisasinya) = SOCKS; sisanya = HTTP. */
    fun isSocksType(type: String): Boolean {
        val t = type.trim().uppercase()
        return t == "SOCKS5" || t == "SOCKS"
    }

    fun isValidPort(port: Int): Boolean = port in 1..65535

    /**
     * java.net.Proxy untuk klien HttpURLConnection, atau null bila proxy
     * mati/tidak valid. HTTP -> Proxy.Type.HTTP, SOCKS5 -> Proxy.Type.SOCKS.
     */
    fun resolve(enabled: Boolean, host: String, port: Int, type: String): Proxy? {
        if (!enabled) return null
        val h = host.trim()
        if (h.isEmpty() || !isValidPort(port)) return null
        return Proxy(
            if (isSocksType(type)) Proxy.Type.SOCKS else Proxy.Type.HTTP,
            InetSocketAddress(h, port)
        )
    }

    /** Resolusi dari pembawa [ProxySettings]; null = langsung (proxy mati/tidak valid). */
    fun resolve(settings: ProxySettings?): Proxy? {
        if (settings == null) return null
        return resolve(settings.enabled, settings.host, settings.port, settings.type)
    }

    /**
     * Buka HttpURLConnection lewat [proxy] bila non-null, langsung bila
     * null. Satu-satunya jalur buka-koneksi klien F1: tidak ada fallback
     * diam-diam — kegagalan proxy diteruskan sebagai error oleh pemanggil.
     */
    fun openConnection(url: URL, proxy: Proxy?): HttpURLConnection {
        return (if (proxy != null) url.openConnection(proxy) else url.openConnection()) as HttpURLConnection
    }

    /** Varian string dari [openConnection]. */
    fun openConnection(url: String, proxy: Proxy?): HttpURLConnection =
        openConnection(URL(url), proxy)

    /** ApiProxy untuk ApiTesterSender (bentuk yang sudah dipakai sejak Batch C). */
    fun resolveApiProxy(enabled: Boolean, host: String, port: Int, type: String): ApiProxy? {
        if (resolve(enabled, host, port, type) == null) return null
        return ApiProxy(host.trim(), port, isSocksType(type))
    }

    /**
     * URL aturan untuk ProxyConfig.Builder.addProxyRule (WebView).
     * Skema mengikuti dokumentasi resmi ProxyConfig: HTTP / HTTPS / SOCKS,
     * default port 80 / 443 / 1080. Di sini hanya HTTP + SOCKS yang dipakai
     * (sesuai pilihan "HTTP"/"SOCKS5" di pengaturan): HTTP -> "http://",
     * SOCKS5 -> "socks://" — bentuk yang dipakai Privacy Browser (Tor) dan
     * contoh SOCKS ProxyController lainnya. Host IPv6 tanpa kurung dibungkus
     * kurung supaya memenuhi sintaks RFC 3986.
     */
    fun proxyRuleUrl(host: String, port: Int, socks: Boolean): String {
        val h = host.trim()
        val bracketed = if (h.contains(":") && !h.startsWith("[")) "[$h]" else h
        val scheme = if (socks) "socks" else "http"
        return "$scheme://$bracketed:$port"
    }
}
