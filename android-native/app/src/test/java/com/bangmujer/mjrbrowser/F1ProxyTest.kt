package com.bangmujer.mjrbrowser

import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test
import java.net.InetSocketAddress
import java.net.Proxy

/**
 * Tes F1 (ronde 2): resolusi proxy murni per klien, tanpa jaringan.
 * Setiap klien yang diubah memakai jalur resolusi yang sama
 * (MjrProxy.resolve) lewat fungsi proxyFor/effectiveProxy-nya
 * sendiri — tes ini memanggil fungsi itu, bukan menebak perilaku
 * dari nama kliennya. Jalur jaringan tidak dipanggil di sini:
 * proxy tak terjangkau / SOCKS-vs-HTTP di perangkat harus
 * dibuktikan di tes perangkat.
 */
class F1ProxyTest {

    private val httpOn = ProxySettings(true, "127.0.0.1", 8080, "HTTP")
    private val socksOn = ProxySettings(true, "127.0.0.1", 1080, "SOCKS5")
    private val off = ProxySettings(false, "127.0.0.1", 8080, "HTTP")
    private val emptyHost = ProxySettings(true, "   ", 8080, "HTTP")
    private val badPort = ProxySettings(true, "127.0.0.1", 0, "HTTP")

    private fun assertHttp(p: Proxy?) {
        val proxy = p!!
        assertEquals(Proxy.Type.HTTP, proxy.type())
        assertEquals("127.0.0.1", (proxy.address() as InetSocketAddress).hostString)
        assertEquals(8080, (proxy.address() as InetSocketAddress).port)
    }

    private fun assertSocks(p: Proxy?) {
        val proxy = p!!
        assertEquals(Proxy.Type.SOCKS, proxy.type())
        assertEquals(1080, (proxy.address() as InetSocketAddress).port)
    }

    @Test
    fun proxySettingsResolution() {
        assertHttp(MjrProxy.resolve(httpOn))
        assertSocks(MjrProxy.resolve(socksOn))
        assertNull(MjrProxy.resolve(off))
        assertNull(MjrProxy.resolve(emptyHost))
        assertNull(MjrProxy.resolve(badPort))
        assertNull(MjrProxy.resolve(null))
        // Jenis tak dikenal = HTTP (perilaku lama MjrProxy).
        assertEquals(
            Proxy.Type.HTTP,
            MjrProxy.resolve(ProxySettings(true, "127.0.0.1", 8080, "APA"))!!.type()
        )
    }

    @Test
    fun youtubeProxyResolution() {
        assertHttp(YoutubeClient.proxyFor(httpOn))
        assertSocks(YoutubeClient.proxyFor(socksOn))
        assertNull(YoutubeClient.proxyFor(off))
        assertNull(YoutubeClient.proxyFor(emptyHost))
        assertNull(YoutubeClient.proxyFor(null))
    }

    @Test
    fun megaProxyResolution() {
        assertHttp(MegaClient.proxyFor(httpOn))
        assertSocks(MegaClient.proxyFor(socksOn))
        assertNull(MegaClient.proxyFor(off))
        assertNull(MegaClient.proxyFor(badPort))
        assertNull(MegaClient.proxyFor(null))
    }

    @Test
    fun cloudProxyResolution() {
        assertHttp(CloudClients.proxyFor(httpOn))
        assertSocks(CloudClients.proxyFor(socksOn))
        assertNull(CloudClients.proxyFor(off))
        assertNull(CloudClients.proxyFor(emptyHost))
        assertNull(CloudClients.proxyFor(null))
    }

    @Test
    fun linkResolverProxyResolution() {
        assertHttp(LinkResolver.proxyFor(httpOn))
        assertSocks(LinkResolver.proxyFor(socksOn))
        assertNull(LinkResolver.proxyFor(off))
        assertNull(LinkResolver.proxyFor(badPort))
        assertNull(LinkResolver.proxyFor(null))
    }

    @Test
    fun pageTranslateProxyResolution() {
        assertHttp(PageTranslate.proxyFor(httpOn))
        assertSocks(PageTranslate.proxyFor(socksOn))
        assertNull(PageTranslate.proxyFor(off))
        assertNull(PageTranslate.proxyFor(emptyHost))
        assertNull(PageTranslate.proxyFor(null))
    }

    @Test
    fun aiToolsProxyResolution() {
        assertHttp(AiToolsFactory.proxyFor(httpOn))
        assertSocks(AiToolsFactory.proxyFor(socksOn))
        assertNull(AiToolsFactory.proxyFor(off))
        assertNull(AiToolsFactory.proxyFor(badPort))
        assertNull(AiToolsFactory.proxyFor(null))
    }

    @Test
    fun teraboxConstructorKeepsDirectByDefaultAndUsesProxyWhenGiven() {
        assertNull(TeraboxClient("ndus-test").effectiveProxy())
        assertNull(TeraboxClient("ndus-test", off).effectiveProxy())
        assertNull(TeraboxClient("ndus-test", emptyHost).effectiveProxy())
        assertHttp(TeraboxClient("ndus-test", httpOn).effectiveProxy())
        assertSocks(TeraboxClient("ndus-test", socksOn).effectiveProxy())
    }

    @Test
    fun cobaltConstructorKeepsDirectByDefaultAndUsesProxyWhenGiven() {
        assertNull(CobaltClient().effectiveProxy())
        assertNull(CobaltClient("api.cobalt.tools", off).effectiveProxy())
        assertHttp(CobaltClient("api.cobalt.tools", httpOn).effectiveProxy())
        assertSocks(CobaltClient("api.cobalt.tools", socksOn).effectiveProxy())
    }

    @Test
    fun debridConstructorKeepsDirectByDefaultAndUsesProxyWhenGiven() {
        assertNull(DebridClient("key-test").effectiveProxy())
        assertNull(DebridClient("key-test", badPort).effectiveProxy())
        assertHttp(DebridClient("key-test", httpOn).effectiveProxy())
        assertSocks(DebridClient("key-test", socksOn).effectiveProxy())
    }

    @Test
    fun torrentDownloadKeepsDirectByDefaultAndUsesProxyWhenGiven() {
        val meta = TorrentMeta("test", 0, emptyList(), emptyList(), "00".repeat(20))
        assertNull(TorrentDownload(meta, "/tmp").effectiveProxy())
        assertNull(TorrentDownload(meta, "/tmp", off).effectiveProxy())
        assertHttp(TorrentDownload(meta, "/tmp", httpOn).effectiveProxy())
        assertSocks(TorrentDownload(meta, "/tmp", socksOn).effectiveProxy())
    }

    @Test
    fun fetchUrlRejectsInvalidUrlWithoutNetwork() {
        // Jalur validasi murni fetchUrl: tidak ada koneksi dibuka.
        assertTrue(AiToolsFactory.fetchUrl("bukan-url").startsWith("URL tidak valid"))
        assertTrue(AiToolsFactory.fetchUrl("ftp://contoh.com/x").startsWith("URL tidak valid"))
    }

    @Test
    fun openConnectionHelperReturnsDirectWhenProxyNull() {
        // Hanya konstruksi objek koneksi (tanpa connect): membuktikan
        // helper F1 tidak mengubah perilaku langsung lama.
        val conn = MjrProxy.openConnection(java.net.URL("http://127.0.0.1:9/"), null)
        assertEquals(java.net.URL("http://127.0.0.1:9/"), conn.url)
        conn.disconnect()
    }
}
