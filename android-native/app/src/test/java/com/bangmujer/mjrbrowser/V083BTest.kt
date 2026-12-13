package com.bangmujer.mjrbrowser

import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test
import java.net.Proxy

/** Tes Batch B (v0.8.4-batch-B): resolusi proxy murni, tanpa jaringan. */
class V083BTest {

    @Test
    fun disabledProxyResolvesToDirect() {
        assertNull(MjrProxy.resolve(true, "", 8080, "HTTP"))
        assertNull(MjrProxy.resolve(true, "   ", 8080, "HTTP"))
        assertNull(MjrProxy.resolve(false, "127.0.0.1", 8080, "HTTP"))
    }

    @Test
    fun invalidPortResolvesToDirect() {
        assertNull(MjrProxy.resolve(true, "127.0.0.1", 0, "HTTP"))
        assertNull(MjrProxy.resolve(true, "127.0.0.1", -1, "HTTP"))
        assertNull(MjrProxy.resolve(true, "127.0.0.1", 65536, "HTTP"))
        assertTrue(MjrProxy.isValidPort(1))
        assertTrue(MjrProxy.isValidPort(65535))
    }

    @Test
    fun httpProxyUsesHttpTypeAndTrimsHost() {
        val p = MjrProxy.resolve(true, "  proxy.contoh.com ", 8080, "HTTP")!!
        assertEquals(Proxy.Type.HTTP, p.type())
        assertEquals("proxy.contoh.com", (p.address() as java.net.InetSocketAddress).hostString)
        assertEquals(8080, (p.address() as java.net.InetSocketAddress).port)
    }

    @Test
    fun socks5ProxyUsesSocksType() {
        val p = MjrProxy.resolve(true, "127.0.0.1", 1080, "SOCKS5")!!
        assertEquals(Proxy.Type.SOCKS, p.type())
        // Bentuk "SOCKS" dan kapitalisasi lain juga SOCKS.
        assertEquals(Proxy.Type.SOCKS, MjrProxy.resolve(true, "127.0.0.1", 1080, "socks")!!.type())
        assertEquals(Proxy.Type.SOCKS, MjrProxy.resolve(true, "127.0.0.1", 1080, "Socks5")!!.type())
        // Jenis tak dikenal = HTTP (perilaku lama pengaturan).
        assertEquals(Proxy.Type.HTTP, MjrProxy.resolve(true, "127.0.0.1", 8080, "APA")!!.type())
    }

    @Test
    fun apiProxyMirrorsJavaProxyResolution() {
        assertNull(MjrProxy.resolveApiProxy(false, "127.0.0.1", 1080, "SOCKS5"))
        assertNull(MjrProxy.resolveApiProxy(true, "", 1080, "SOCKS5"))
        val a = MjrProxy.resolveApiProxy(true, "127.0.0.1", 1080, "SOCKS5")!!
        assertEquals("127.0.0.1", a.host)
        assertEquals(1080, a.port)
        assertTrue(a.socks)
        val h = MjrProxy.resolveApiProxy(true, "proxy.contoh.com", 8080, "HTTP")!!
        assertTrue(!h.socks)
    }

    @Test
    fun proxyRuleUrlsForWebView() {
        assertEquals("http://127.0.0.1:8080", MjrProxy.proxyRuleUrl("127.0.0.1", 8080, false))
        assertEquals("socks://127.0.0.1:1080", MjrProxy.proxyRuleUrl("127.0.0.1", 1080, true))
        assertEquals("http://proxy.contoh.com:3128", MjrProxy.proxyRuleUrl("proxy.contoh.com", 3128, false))
        // IPv6 dibungkus kurung (RFC 3986).
        assertEquals("socks://[::1]:1080", MjrProxy.proxyRuleUrl("::1", 1080, true))
    }

    @Test
    fun downloadEngineDefaultIsDirect() {
        // Perilaku lama dipertahankan: tanpa proxy yang disetel, engine langsung.
        val engine = DownloadEngine()
        assertNull(engine.proxy)
        assertEquals(32, engine.connections)
    }
}
