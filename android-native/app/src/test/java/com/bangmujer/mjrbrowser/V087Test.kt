package com.bangmujer.mjrbrowser

import org.junit.Assert.assertEquals
import org.junit.Assert.assertNotEquals
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test

/**
 * Tes v0.8.7: nonce bridge JS → native (audit keamanan 2026-12-14).
 * Pemetaan harus sama dengan Mjr.Core.BridgeNonce (diuji harness C#).
 */
class V087Test {

    @Test
    fun nonceIs32HexAndUnique() {
        val a = BridgeNonce.generate()
        val b = BridgeNonce.generate()
        assertEquals(32, a.length)
        assertTrue(a.all { it in '0'..'9' || it in 'a'..'f' })
        assertNotEquals(a, b)
    }

    @Test
    fun unwrapValidMessage() {
        val nonce = BridgeNonce.generate()
        assertEquals(
            "{\"type\":\"video\"}",
            BridgeNonce.tryUnwrap(nonce + "\n{\"type\":\"video\"}", nonce)
        )
    }

    @Test
    fun unwrapRejectsWrongNonce() {
        val nonce = BridgeNonce.generate()
        val other = BridgeNonce.generate()
        assertNull(BridgeNonce.tryUnwrap(other + "\nspoof", nonce))
    }

    @Test
    fun unwrapRejectsMissingNonce() {
        val nonce = BridgeNonce.generate()
        assertNull(BridgeNonce.tryUnwrap("{\"type\":\"video\"}", nonce))
        assertNull(BridgeNonce.tryUnwrap(nonce, nonce))
        assertNull(BridgeNonce.tryUnwrap("", nonce))
    }

    @Test
    fun unwrapKeepsMultilinePayload() {
        val nonce = BridgeNonce.generate()
        assertEquals(
            "baris1\nbaris2",
            BridgeNonce.tryUnwrap(nonce + "\nbaris1\nbaris2", nonce)
        )
    }

    @Test
    fun wrapPreludeContainsNonceAndChannels() {
        val nonce = BridgeNonce.generate()
        val js = BridgeNonce.wrapPreludeJs(nonce)
        assertTrue(js.contains(nonce))
        assertTrue(js.contains("__mjrWrapped"))
        assertTrue(js.contains("MjrMeterOCR"))
    }
}
