package com.bangmujer.mjrbrowser

import org.junit.Assert.*
import org.junit.Test

class ProxyProfilesTest {
    @Test fun profilesRoundTripAndKeepDifferentTypes() {
        val http = ProxyProfile.create(" Proxy.Example.com ", 8080, "http")!!
        val socks = ProxyProfile.create("proxy.example.com", 8080, "SOCKS")!!
        assertEquals("http://proxy.example.com:8080", http.label)
        assertEquals("socks://proxy.example.com:8080", socks.label)
        assertEquals(listOf(http, socks), ProxyProfile.decode(ProxyProfile.encode(listOf(http, socks, http))))
        assertTrue(http.matches(ProxySettings(true, "PROXY.EXAMPLE.COM", 8080, "HTTP")))
        assertFalse(http.matches(ProxySettings(false, "proxy.example.com", 8080, "HTTP")))
        assertFalse(socks.matches(ProxySettings(true, "proxy.example.com", 8080, "HTTP")))
    }

    @Test fun invalidEntriesAreNotAccepted() {
        for (host in listOf("", "https://example.com", "user@example.com", "example.com/a", "example com", "example.com:8080"))
            assertNull(host, ProxyProfile.create(host, 8080, "HTTP"))
        assertNull(ProxyProfile.create("host.example", 0, "HTTP"))
        assertNull(ProxyProfile.create("host.example", 65536, "HTTP"))
        assertNull(ProxyProfile.create("host.example", 80, "unknown"))
        assertTrue(ProxyProfile.decode("broken").isEmpty())
        assertTrue(ProxyProfile.decode("""[{"host":"a/b","port":80,"type":"HTTP"}]""").isEmpty())
        assertEquals("socks://[::1]:1080", ProxyProfile.create("::1", 1080, "SOCKS5")!!.label)
    }
}
