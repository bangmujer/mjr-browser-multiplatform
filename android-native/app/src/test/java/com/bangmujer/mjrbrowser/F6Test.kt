package com.bangmujer.mjrbrowser

import org.json.JSONObject
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test

/** Tes ronde 2 item F6 (Android + desktop, tanpa tema): logika murni, tanpa jaringan. */
class F6Test {

    // --- (a) HTTPS-Only ---

    @Test
    fun httpsOnlyUpgradesHttpMainNavigation() {
        assertTrue(HttpsOnlyPolicy.shouldUpgrade("http://example.com/a?b=1", true))
        assertEquals(
            "https://example.com/a?b=1",
            HttpsOnlyPolicy.upgradeUrl("http://example.com/a?b=1", true)
        )
    }

    @Test
    fun httpsOnlyDisabledKeepsHttp() {
        assertFalse(HttpsOnlyPolicy.shouldUpgrade("http://example.com/", false))
        assertEquals("http://example.com/", HttpsOnlyPolicy.upgradeUrl("http://example.com/", false))
    }

    @Test
    fun httpsOnlyIgnoresHttpsAndNonHttp() {
        assertFalse(HttpsOnlyPolicy.shouldUpgrade("https://example.com/", true))
        assertFalse(HttpsOnlyPolicy.shouldUpgrade("about:blank", true))
        assertFalse(HttpsOnlyPolicy.shouldUpgrade("", true))
        assertFalse(HttpsOnlyPolicy.shouldUpgrade(null, true))
    }

    @Test
    fun httpsOnlyExemptsLocalAndLanHosts() {
        // Situs inspeksi LAN + layanan lokal tidak boleh dinaikkan.
        assertTrue(HttpsOnlyPolicy.isExemptHost("localhost"))
        assertTrue(HttpsOnlyPolicy.isExemptHost("127.0.0.1"))
        assertTrue(HttpsOnlyPolicy.isExemptHost("10.128.4.218"))
        assertTrue(HttpsOnlyPolicy.isExemptHost("10.0.0.5"))
        assertTrue(HttpsOnlyPolicy.isExemptHost("192.168.1.10"))
        assertTrue(HttpsOnlyPolicy.isExemptHost("172.16.0.9"))
        assertTrue(HttpsOnlyPolicy.isExemptHost("172.31.255.254"))
        assertTrue(HttpsOnlyPolicy.isExemptHost("printer.local"))
        assertTrue(HttpsOnlyPolicy.isExemptHost("serverlan"))
        assertFalse(HttpsOnlyPolicy.isExemptHost("172.32.0.1"))
        assertFalse(HttpsOnlyPolicy.isExemptHost("8.8.8.8"))
        assertFalse(HttpsOnlyPolicy.isExemptHost("example.com"))
        assertFalse(HttpsOnlyPolicy.shouldUpgrade("http://10.128.4.218/inspeksi", true))
    }

    @Test
    fun httpsOnlyRespectsUserExceptions() {
        val ex = setOf("example.com")
        assertTrue(HttpsOnlyPolicy.isExcepted("example.com", ex))
        assertTrue(HttpsOnlyPolicy.isExcepted("www.example.com", ex))
        assertFalse(HttpsOnlyPolicy.isExcepted("notexample.com", ex))
        assertFalse(HttpsOnlyPolicy.shouldUpgrade("http://example.com/", true, ex))
        assertTrue(HttpsOnlyPolicy.shouldUpgrade("http://other.com/", true, ex))
    }

    @Test
    fun httpsOnlyParsesExceptionJson() {
        assertEquals(setOf("a.com", "b.org"), HttpsOnlyPolicy.parseExceptions("""["a.com","b.org"]"""))
        assertEquals(emptySet<String>(), HttpsOnlyPolicy.parseExceptions("bukan json"))
        assertEquals(emptySet<String>(), HttpsOnlyPolicy.parseExceptions(null))
        assertEquals(emptySet<String>(), HttpsOnlyPolicy.parseExceptions("[]"))
    }

    // --- (b) Perlindungan pelacakan ---

    @Test
    fun trackerHostsAndSubdomainsDetected() {
        assertTrue(TrackingProtection.isTrackerUrl("https://www.google-analytics.com/g/collect"))
        assertTrue(TrackingProtection.isTrackerUrl("https://sub.doubleclick.net/x"))
        assertTrue(TrackingProtection.isTrackerUrl("https://connect.facebook.net/en_US/fbevents.js"))
        assertFalse(TrackingProtection.isTrackerUrl("https://example.com/doubleclick.net/x"))
        assertFalse(TrackingProtection.isTrackerUrl("https://notdoubleclick.net/"))
        assertFalse(TrackingProtection.isTrackerUrl("https://example.com/"))
        assertFalse(TrackingProtection.isTrackerUrl(null))
    }

    @Test
    fun trackerBlockingOnlyStrictSubresources() {
        assertTrue(
            TrackingProtection.shouldBlockRequest(
                "https://www.google-analytics.com/g/collect", isForMainFrame = false, strict = true
            )
        )
        // Frame utama tidak pernah diblokir.
        assertFalse(
            TrackingProtection.shouldBlockRequest(
                "https://www.google-analytics.com/", isForMainFrame = true, strict = true
            )
        )
        // Standar tidak memblokir apa pun.
        assertFalse(
            TrackingProtection.shouldBlockRequest(
                "https://www.google-analytics.com/g/collect", isForMainFrame = false, strict = false
            )
        )
        assertFalse(
            TrackingProtection.shouldBlockRequest(
                "https://example.com/img.png", isForMainFrame = false, strict = true
            )
        )
    }

    @Test
    fun strictForcesAdblockInjection() {
        assertTrue(TrackingProtection.adblockInjected(adblockBuiltinEnabled = false, strict = true))
        assertTrue(TrackingProtection.adblockInjected(adblockBuiltinEnabled = true, strict = false))
        assertFalse(TrackingProtection.adblockInjected(adblockBuiltinEnabled = false, strict = false))
    }

    // --- (c) Mode desktop / viewport ---

    @Test
    fun desktopModeUsesWideViewport() {
        val desktop = DesktopViewportPolicy.viewportFor(SiteUserAgent.DESKTOP)
        assertTrue(desktop.useWideViewPort)
        assertTrue(desktop.loadWithOverviewMode)
        assertTrue(DesktopViewportPolicy.isDesktopMode(SiteUserAgent.DESKTOP))
        for (mode in listOf(SiteUserAgent.DEFAULT, SiteUserAgent.MOBILE, SiteUserAgent.CUSTOM)) {
            val v = DesktopViewportPolicy.viewportFor(mode)
            assertFalse(v.useWideViewPort)
            assertFalse(v.loadWithOverviewMode)
            assertFalse(DesktopViewportPolicy.isDesktopMode(mode))
        }
    }

    @Test
    fun siteSettingDesktopModeStillMeansDesktopUa() {
        // Perilaku lama dipertahankan: desktopMode + UA efektif tidak berubah.
        assertTrue(SiteSetting(userAgent = SiteUserAgent.DESKTOP).desktopMode)
        assertFalse(SiteSetting(userAgent = SiteUserAgent.MOBILE).desktopMode)
        assertEquals(
            "D-UA",
            SiteSetting(userAgent = SiteUserAgent.DESKTOP).effectiveUserAgent("def", "M-UA", "D-UA")
        )
    }

    // --- (d) Forensik dalam: Resource Timing + timeline ---

    @Test
    fun resourceTimingParsesEntries() {
        val entries = ResourceTimingEntry.parseResourceTimings(
            """[{"name":"https://example.com/a.png","initiatorType":"img","duration":42.5,"transferSize":1024,"startTime":10.0}]"""
        )
        assertEquals(1, entries.size)
        assertEquals("https://example.com/a.png", entries[0].name)
        assertEquals("img", entries[0].initiatorType)
        assertEquals(42.5, entries[0].durationMs, 0.0001)
        assertEquals(1024L, entries[0].transferSize)
    }

    @Test
    fun resourceTimingRejectsMalformedInput() {
        assertEquals(emptyList<ResourceTimingEntry>(), ResourceTimingEntry.parseResourceTimings("bukan json"))
        assertEquals(emptyList<ResourceTimingEntry>(), ResourceTimingEntry.parseResourceTimings(null))
        assertEquals(emptyList<ResourceTimingEntry>(), ResourceTimingEntry.parseResourceTimings(""))
        assertEquals(emptyList<ResourceTimingEntry>(), ResourceTimingEntry.parseResourceTimings("{}"))
        // Field hilang = default 0, bukan gagal total.
        val partial = ResourceTimingEntry.parseResourceTimings("""[{"name":"x"}]""")
        assertEquals(1, partial.size)
        assertEquals(0.0, partial[0].durationMs, 0.0001)
        assertEquals(0L, partial[0].transferSize)
        assertTrue(ResourceTimingEntry.SNAPSHOT_SCRIPT.contains("getEntriesByType('resource')"))
    }

    @Test
    fun forensicTimelineSummarizesNetEvents() {
        fun net(url: String, status: Int, ms: Long): ForensicEvent {
            val detail = JSONObject().put("method", "GET").put("status", status).put("ms", ms)
            return ForensicEvent("net", 1L, url, "GET $status", detail)
        }
        val events = listOf(
            net("https://a.com/1", 200, 100),
            net("https://a.com/2", 404, 300),
            net("https://b.com/1", 500, 50),
            net("https://a.com/3", 0, 10),
            ForensicEvent("ws", 1L, "wss://a.com/", "ws", JSONObject())
        )
        val s = ForensicTimeline.summarize(events)
        assertEquals(4, s.totalNetEvents)
        assertEquals(1, s.byStatusClass["2xx"])
        assertEquals(1, s.byStatusClass["4xx"])
        assertEquals(1, s.byStatusClass["5xx"])
        assertEquals(1, s.byStatusClass["0"])
        assertEquals("a.com" to 3, s.byHost.first())
        assertEquals("https://a.com/2" to 300L, s.slowest.first())
        assertEquals(460L, s.totalMs)
    }

    @Test
    fun forensicTimelineEmptyIsZeroed() {
        val s = ForensicTimeline.summarize(emptyList())
        assertEquals(0, s.totalNetEvents)
        assertEquals(0L, s.totalMs)
        assertTrue(s.slowest.isEmpty())
        assertTrue(s.byHost.isEmpty())
    }
}
