package com.bangmujer.mjrbrowser

/**
 * Perlindungan pelacakan / Enhanced Tracking Protection (ronde 2,
 * item F6b) — logika murni, tanpa API Android.
 *
 * Bukan saklar kosmetik: saklar "Ketat" di Tools tersambung ke tiga
 * mekanisme yang SUDAH ADA / tersedia di platform:
 * 1. `WebViewClient.shouldInterceptRequest` — [shouldBlockRequest]
 *    memblokir subresource ke host pelacak (frame utama TIDAK
 *    pernah diblokir, supaya halaman tidak rusak total).
 * 2. Userscript `tracking-protection.js` (diinjeksikan selalu, tapi
 *    hanya aktif bila flag `window.__mjrTrackingStrict` disetel) —
 *    membungkus fetch/XHR/sendBeacon ke host pelacak yang sama.
 * 3. `CookieManager.setAcceptThirdPartyCookies(webView, false)` saat
 *    Ketat, true saat Standar (default platform).
 *
 * Mode Standar (default, perilaku lama dipertahankan) TIDAK mengubah
 * apa pun: Safe Browsing WebView tetap dinyalakan eksplisit di
 * BrowserFragment (API 26+, default platform memang nyala — saklar
 * ini tidak pernah mematikan Safe Browsing), dan userscript adblock
 * tetap mengikuti saklarnya sendiri. Mode Ketat MEMAKSA adblock
 * ikut terinjeksikan walau saklar adblock dimatikan pengguna —
 * itu disengaja dan didokumentasikan, karena pemblokiran pelacak
 * tanpa penyembunyian elemen iklan setengah jalan.
 *
 * Daftar host di sini adalah kurasi kecil host pelacak/iklan yang
 * dikenal luas; daftar yang sama (inti) ada di
 * tracking-protection.js. Bukan Ghostery: tidak ada daftar aturan
 * lengkap, tidak ada pemblokiran <script>/<img> tingkat jaringan
 * di luar shouldInterceptRequest, dan tracker first-party / CNAME
 * cloaking tidak terdeteksi. Jumlah yang diblokir TIDAK pernah
 * dihitung/ditampilkan (aturan FEATURES: tanpa angka blokir palsu).
 */
object TrackingProtection {

    /** Host pelacak yang diblokir dalam mode Ketat (kurasi, bukan daftar lengkap). */
    val TRACKER_HOSTS: Set<String> = setOf(
        "doubleclick.net",
        "googlesyndication.com",
        "google-analytics.com",
        "googletagmanager.com",
        "googleadservices.com",
        "connect.facebook.net",
        "facebook.net",
        "analytics.twitter.com",
        "hotjar.com",
        "segment.io",
        "mixpanel.com",
        "matomo.cloud",
        "scorecardresearch.com",
        "quantserve.com",
        "criteo.com",
        "adsrvr.org"
    )

    /** True bila host URL adalah host pelacak atau subdomainnya. */
    fun isTrackerHost(host: String?): Boolean {
        if (host.isNullOrBlank()) return false
        val h = host.trim().lowercase().removeSuffix(".")
        for (t in TRACKER_HOSTS) {
            if (h == t || h.endsWith(".$t")) return true
        }
        return false
    }

    fun isTrackerUrl(url: String?): Boolean {
        if (url.isNullOrBlank()) return false
        val host = try { java.net.URI(url.trim()).host } catch (_: Exception) { null }
        return isTrackerHost(host)
    }

    /**
     * Keputusan blokir di shouldInterceptRequest: hanya bila mode
     * Ketat, hanya subresource (bukan frame utama), hanya URL
     * pelacak. Selain itu kembalikan false (= teruskan, perilaku lama).
     */
    fun shouldBlockRequest(url: String?, isForMainFrame: Boolean, strict: Boolean): Boolean {
        if (!strict) return false
        if (isForMainFrame) return false
        return isTrackerUrl(url)
    }

    /** Adblock ikut terinjeksikan bila saklarnya nyala ATAU mode Ketat. */
    fun adblockInjected(adblockBuiltinEnabled: Boolean, strict: Boolean): Boolean =
        adblockBuiltinEnabled || strict
}
