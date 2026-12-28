package com.bangmujer.mjrbrowser
import org.junit.Assert.*
import org.junit.Test
import java.util.Base64

class SyncParityTest {
    @Test fun decryptIndependentUtf8Fixture() {
        val fixture = Base64.getDecoder().decode("AAECAwQFBgcICQoLDA0ODxAREhMUFRYXGBkaG+qfsdAn+ofcW+SeGYZIUiu6k4Doz4/1/OLWShCtzz7B502TfSJeTdrEQPQkFOTiXZOC+D66gmrTmogyC4pl7RRUfKC3R8azdqQ=")
        val plain = """[{"Id":"test","Title":"MJR","Url":"https://example.com"}]"""
        assertEquals(plain, String(SyncCrypto.decrypt(fixture, "MJR-sync-é-test"), Charsets.UTF_8))
        assertArrayEquals(plain.toByteArray(), SyncCrypto.decrypt(SyncCrypto.encrypt(plain.toByteArray(), "MJR-sync-é-test"), "MJR-sync-é-test"))
        assertTrue(runCatching { SyncCrypto.decrypt(fixture, "wrong-password") }.isFailure)
    }
    @Test fun readingListSwiftFormatAndMerge() {
        val a = MjrSync.Item("dcba45da-04d7-4eef-96a7-632f5c7fa76e", "Example", "https://example.com", 1700000000000, true)
        assertEquals(listOf(a), MjrSync.parse(MjrSync.encode("reading-list", listOf(a))))
        val b = a.copy(title = "duplicate")
        assertEquals(listOf(a), MjrSync.merge("reading-list", listOf(a), listOf(b)))
        assertTrue(runCatching { MjrSync.endpoint("http://example.com") }.isFailure)
    }
}
