package com.bangmujer.mjrbrowser

/**
 * HTTPS-Only (ronde 2, item F6a) — logika murni, tanpa API Android.
 *
 * Batas jujur (didokumentasikan di CHANGELOG/LIMITATIONS, bukan
 * disembunyikan): WebView TIDAK punya API HTTPS-Only native seperti
 * Firefox/Safari. Yang dilakukan di sini hanyalah menaikkan navigasi
 * frame utama `http://` menjadi `https://` di
 * `WebViewClient.shouldOverrideUrlLoading` (+ entri navigasi
 * `loadUrl`/`navigate` lewat [upgradeUrl] yang sama). Subresource
 * (gambar/skrip/fetch) TIDAK dinaikkan — mixed content ditangani
 * WebView/Chromium sendiri — dan TIDAK ada dialog fallback otomatis:
 * kalau versi https gagal dimuat, WebView menampilkan error biasa dan
 * pengguna mematikan saklar atau mengecualikan host itu. Perilaku
 * lama adalah default: saklar mati ([HttpsOnlyMode.OFF]).
 *
 * Pengecualian bawaan (jangan pernah dinaikkan, supaya situs
 * inspeksi LAN + layanan lokal tidak rusak):
 * localhost/127.0.0.1/[::1], host `.local`, IP privat RFC 1918
 * (10/8, 172.16/12, 192.168/16), dan host tanpa titik (nama tunggal
 * LAN). Host inspeksi `10.128.4.218` masuk kategori IP privat.
 */
enum class HttpsOnlyMode { OFF, UPGRADE }

object HttpsOnlyPolicy {

    /** Naikkan URL http menjadi https, atau kembalikan URL apa adanya. */
    fun upgradeUrl(url: String?, enabled: Boolean, exceptions: Set<String> = emptySet()): String? {
        if (!enabled || url.isNullOrBlank()) return url
        if (!shouldUpgrade(url, enabled, exceptions)) return url
        return try {
            val uri = java.net.URI(url.trim())
            java.net.URI("https", uri.userInfo, uri.host, uri.port, uri.path, uri.query, uri.fragment).toString()
        } catch (_: Exception) {
            url
        }
    }

    /** True hanya untuk navigasi frame utama http yang boleh dinaikkan. */
    fun shouldUpgrade(url: String?, enabled: Boolean, exceptions: Set<String> = emptySet()): Boolean {
        if (!enabled || url.isNullOrBlank()) return false
        val trimmed = url.trim()
        if (!trimmed.startsWith("http://", ignoreCase = true)) return false
        val host = try { java.net.URI(trimmed).host } catch (_: Exception) { null } ?: return false
        if (isExemptHost(host)) return false
        if (isExcepted(host, exceptions)) return false
        return true
    }

    /** Host yang tidak pernah dinaikkan (lokal/LAN/privat). */
    fun isExemptHost(host: String?): Boolean {
        if (host.isNullOrBlank()) return true
        val h = host.trim().lowercase().removeSuffix(".")
        if (h == "localhost" || h == "127.0.0.1" || h == "[::1]" || h == "::1") return true
        if (h.endsWith(".local")) return true
        if (!h.contains('.')) return true
        if (isPrivateIpv4(h)) return true
        return false
    }

    private fun isPrivateIpv4(host: String): Boolean {
        val parts = host.split('.')
        if (parts.size != 4) return false
        val nums = parts.map { it.toIntOrNull() ?: return false }
        if (nums.any { it < 0 || it > 255 }) return false
        if (nums[0] == 10) return true
        if (nums[0] == 172 && nums[1] in 16..31) return true
        if (nums[0] == 192 && nums[1] == 168) return true
        if (nums[0] == 127) return true
        return false
    }

    /** Pengecualian pengguna: cocok persis atau subdomain dari entri. */
    fun isExcepted(host: String, exceptions: Set<String>): Boolean {
        val h = host.trim().lowercase().removeSuffix(".")
        for (e in exceptions) {
            val clean = e.trim().lowercase().removeSuffix(".")
            if (clean.isEmpty()) continue
            if (h == clean || h.endsWith(".$clean")) return true
        }
        return false
    }

    /** Parse JSON array string pengecualian dari MjrSettings; rusak = kosong. */
    fun parseExceptions(json: String?): Set<String> {
        if (json.isNullOrBlank()) return emptySet()
        return try {
            val arr = org.json.JSONArray(json)
            (0 until arr.length()).map { arr.optString(it, "") }
                .filter { it.isNotBlank() }.toSet()
        } catch (_: Exception) {
            emptySet()
        }
    }

    fun exceptionsToJson(exceptions: Set<String>): String =
        org.json.JSONArray(exceptions.toList()).toString()
}
