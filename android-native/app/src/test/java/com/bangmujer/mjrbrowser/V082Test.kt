package com.bangmujer.mjrbrowser

import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
import org.junit.Test

/**
 * Tes v0.8.2: pintasan keyboard + gestur tepi (parity iOS Cmd+ → Ctrl+).
 * Pemetaan harus sama dengan Mjr.Core.KeyboardShortcuts (diuji harness C#).
 */
class V082Test {

    @Test
    fun ctrlTNewTab() {
        assertEquals(ShortcutAction.NewTab, KeyboardShortcuts.resolve(true, false, false, "t")?.action)
    }

    @Test
    fun ctrlShiftTReopen() {
        assertEquals(ShortcutAction.ReopenClosedTab, KeyboardShortcuts.resolve(true, true, false, "t")?.action)
    }

    @Test
    fun ctrlShiftRHhardReload() {
        assertEquals(ShortcutAction.HardReload, KeyboardShortcuts.resolve(true, true, false, "r")?.action)
    }

    @Test
    fun ctrlLFocusAddress() {
        assertEquals(ShortcutAction.FocusAddress, KeyboardShortcuts.resolve(true, false, false, "l")?.action)
    }

    @Test
    fun ctrlBracketsBackForward() {
        assertEquals(ShortcutAction.GoBack, KeyboardShortcuts.resolve(true, false, false, "[")?.action)
        assertEquals(ShortcutAction.GoForward, KeyboardShortcuts.resolve(true, false, false, "]")?.action)
    }

    @Test
    fun ctrlJDownloadsAndCommaSettings() {
        assertEquals(ShortcutAction.Downloads, KeyboardShortcuts.resolve(true, false, false, "j")?.action)
        assertEquals(ShortcutAction.Settings, KeyboardShortcuts.resolve(true, false, false, ",")?.action)
    }

    @Test
    fun ctrlDigitsSwitchTab() {
        val m = KeyboardShortcuts.resolve(true, false, false, "3")
        assertEquals(ShortcutAction.SwitchTab, m?.action)
        assertEquals(3, m?.tabIndex)
    }

    @Test
    fun ctrlAltArrowsPrevNextTab() {
        assertEquals(ShortcutAction.PrevTab, KeyboardShortcuts.resolve(true, false, true, "left")?.action)
        assertEquals(ShortcutAction.NextTab, KeyboardShortcuts.resolve(true, false, true, "right")?.action)
    }

    @Test
    fun f12DevTools() {
        assertEquals(ShortcutAction.ToggleDevTools, KeyboardShortcuts.resolve(false, false, false, "f12")?.action)
    }

    @Test
    fun unmappedReturnsNull() {
        assertNull(KeyboardShortcuts.resolve(true, false, false, "x"))
        assertNull(KeyboardShortcuts.resolve(false, false, false, "t"))
        assertNull(KeyboardShortcuts.resolve(true, false, false, "6"))
    }

    @Test
    fun keyCodeMapping() {
        assertEquals(
            ShortcutAction.NewTab,
            KeyboardShortcuts.resolveKeyCode(android.view.KeyEvent.KEYCODE_T, true, false, false)?.action
        )
        assertEquals(
            ShortcutAction.GoBack,
            KeyboardShortcuts.resolveKeyCode(android.view.KeyEvent.KEYCODE_LEFT_BRACKET, true, false, false)?.action
        )
        assertNull(KeyboardShortcuts.resolveKeyCode(android.view.KeyEvent.KEYCODE_A, true, false, false))
    }

    @Test
    fun edgeSwipeLeftEdgeBack() {
        // Lebar layar 1080, tepi 48, geser minimal 100.
        assertEquals(
            EdgeSwipe.Direction.Back,
            EdgeSwipe.resolve(10f, 1080f, 150f, 10f, 48f, 100f)
        )
    }

    @Test
    fun edgeSwipeRightEdgeForward() {
        assertEquals(
            EdgeSwipe.Direction.Forward,
            EdgeSwipe.resolve(1070f, 1080f, -150f, -5f, 48f, 100f)
        )
    }

    @Test
    fun edgeSwipeRejected() {
        // Dari tengah layar → bukan gestur tepi.
        assertNull(EdgeSwipe.resolve(540f, 1080f, 200f, 0f, 48f, 100f))
        // Terlalu pendek → bukan gestur.
        assertNull(EdgeSwipe.resolve(10f, 1080f, 50f, 0f, 48f, 100f))
        // Dominan vertikal → scroll, bukan back.
        assertNull(EdgeSwipe.resolve(10f, 1080f, 150f, 200f, 48f, 100f))
        // Arah salah (geser kiri dari tepi kiri) → bukan back.
        assertNull(EdgeSwipe.resolve(10f, 1080f, -150f, 0f, 48f, 100f))
    }
}
