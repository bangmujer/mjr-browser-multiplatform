package com.bangmujer.mjrbrowser

import org.json.JSONObject
import java.net.HttpURLConnection
import java.net.Proxy
import java.net.URL

data class CobaltResult(val filename: String, val url: String)

/**
 * Cobalt (port Kotlin dari Mjr.Core CobaltClient): extractor generik
 * untuk host sosial/video lewat API Cobalt terbuka. Satu POST
 * mengembalikan link media langsung (atau daftar picker).
 */
class CobaltClient(private val instance: String = "api.cobalt.tools") {
    /** Proxy teresolusi (F1); null = koneksi langsung seperti konstruktor lama. */
    private var proxy: Proxy? = null

    /**
     * Konstruktor proxy (F1, aditif): konstruktor lama dipertahankan;
     * yang ini menerima [ProxySettings] dari pemanggil yang punya
     * jalur pengaturan (LinkResolver).
     */
    constructor(instance: String, proxySettings: ProxySettings?) : this(instance) {
        proxy = MjrProxy.resolve(proxySettings)
    }

    /** Proxy efektif klien ini (untuk tes murni, tanpa jaringan). */
    internal fun effectiveProxy(): Proxy? = proxy

    fun resolve(url: String): List<CobaltResult> {
        val endpoint = "https://$instance/"
        val payload = JSONObject().apply {
            put("url", url)
            put("videoQuality", "720")
            put("filenameStyle", "basic")
            put("downloadMode", "auto")
        }.toString()
        // F1: proxy non-null = lewat proxy, tanpa fallback diam-diam.
        val conn = MjrProxy.openConnection(URL(endpoint), proxy)
        conn.requestMethod = "POST"
        conn.connectTimeout = 30_000
        conn.readTimeout = 30_000
        conn.doOutput = true
        conn.setRequestProperty("Accept", "application/json")
        conn.setRequestProperty("Content-Type", "application/json")
        conn.outputStream.use { it.write(payload.toByteArray(Charsets.UTF_8)) }
        val text = conn.inputStream.bufferedReader(Charsets.UTF_8).use { it.readText() }
        conn.disconnect()
        val root = JSONObject(text)
        val status = root.optString("status", "")
        if (status == "error") {
            val err = root.optJSONObject("error")
            val code = err?.optString("code", "") ?: root.optString("text", "gagal")
            throw IllegalStateException(if (code.isNotEmpty()) code else "gagal")
        }
        val results = ArrayList<CobaltResult>()
        if (status == "redirect" || status == "tunnel") {
            val u = root.optString("url", "")
            val fn = root.optString("filename", "video.mp4")
            if (u.isNotEmpty()) results.add(CobaltResult(fn, u))
        } else if (status == "picker") {
            val picker = root.optJSONArray("picker")
            if (picker != null) {
                for (i in 0 until picker.length()) {
                    val item = picker.getJSONObject(i)
                    val u = item.optString("url", "")
                    if (u.isEmpty()) continue
                    results.add(CobaltResult(item.optString("type", "media") + ".mp4", u))
                }
            }
        }
        if (results.isEmpty()) throw IllegalStateException("Tidak ada media yang bisa diambil dari link ini.")
        return results
    }
}
