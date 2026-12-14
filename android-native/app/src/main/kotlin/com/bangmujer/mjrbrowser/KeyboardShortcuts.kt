package com.bangmujer.mjrbrowser

import android.view.KeyEvent

/**
 * Cerminan Kotlin dari Mjr.Core.KeyboardShortcuts (v0.8.2, parity iOS
 * Cmd+ → Ctrl+). Keduanya harus sama — perubahan di satu sisi wajib
 * dicerminkan di sisi lain + diuji di kedua harness.
 * Ctrl+Shift+B = tampil/sembunyi sidebar (v0.8.7; di Android tidak
 * ada sidebar, aksinya diabaikan handler).
 */
enum class ShortcutAction {
    NewTab, CloseTab, ReopenClosedTab, NewIncognitoTab, NewDownload,
    Reload, HardReload, FocusAddress, Find, Bookmark, Print,
    GoBack, GoForward, Downloads, Settings,
    ZoomIn, ZoomOut, ZoomReset, ToggleDevTools,
    PrevTab, NextTab, SwitchTab, ToggleSidebar
}

data class ShortcutMatch(val action: ShortcutAction, val tabIndex: Int = 0)

object KeyboardShortcuts {
    fun resolve(ctrl: Boolean, shift: Boolean, alt: Boolean, key: String): ShortcutMatch? {
        val k = key.trim().lowercase()
        if (k.isEmpty()) return null
        // F12 tanpa modifier = DevTools (ala Chrome).
        if (!ctrl && !shift && !alt && k == "f12") return ShortcutMatch(ShortcutAction.ToggleDevTools)
        // Alt+Panah = back/forward (standar Chrome).
        if (alt && !ctrl && !shift && (k == "left" || k == "right"))
            return ShortcutMatch(if (k == "left") ShortcutAction.GoBack else ShortcutAction.GoForward)
        if (!ctrl) return null
        if (shift) {
            return when (k) {
                "t" -> ShortcutMatch(ShortcutAction.ReopenClosedTab)
                "r" -> ShortcutMatch(ShortcutAction.HardReload)
                "n" -> ShortcutMatch(ShortcutAction.NewIncognitoTab)
                "b" -> ShortcutMatch(ShortcutAction.ToggleSidebar)
                "i", "c" -> ShortcutMatch(ShortcutAction.ToggleDevTools)
                else -> null
            }
        }
        if (alt) {
            return when (k) {
                "left" -> ShortcutMatch(ShortcutAction.PrevTab)
                "right" -> ShortcutMatch(ShortcutAction.NextTab)
                else -> null
            }
        }
        return when (k) {
            "t" -> ShortcutMatch(ShortcutAction.NewTab)
            "w" -> ShortcutMatch(ShortcutAction.CloseTab)
            "r" -> ShortcutMatch(ShortcutAction.Reload)
            "l" -> ShortcutMatch(ShortcutAction.FocusAddress)
            "f" -> ShortcutMatch(ShortcutAction.Find)
            "d" -> ShortcutMatch(ShortcutAction.Bookmark)
            "p" -> ShortcutMatch(ShortcutAction.Print)
            "n" -> ShortcutMatch(ShortcutAction.NewDownload)
            "j" -> ShortcutMatch(ShortcutAction.Downloads)
            "[" -> ShortcutMatch(ShortcutAction.GoBack)
            "]" -> ShortcutMatch(ShortcutAction.GoForward)
            "," -> ShortcutMatch(ShortcutAction.Settings)
            "-" -> ShortcutMatch(ShortcutAction.ZoomOut)
            "=" -> ShortcutMatch(ShortcutAction.ZoomIn)
            "0" -> ShortcutMatch(ShortcutAction.ZoomReset)
            "1", "2", "3", "4", "5" -> ShortcutMatch(ShortcutAction.SwitchTab, k[0] - '0')
            else -> null
        }
    }

    /** Android KeyEvent.keyCode → nama kunci ternormalisasi. */
    fun resolveKeyCode(keyCode: Int, ctrl: Boolean, shift: Boolean, alt: Boolean): ShortcutMatch? {
        val key = when (keyCode) {
            KeyEvent.KEYCODE_T -> "t"
            KeyEvent.KEYCODE_W -> "w"
            KeyEvent.KEYCODE_R -> "r"
            KeyEvent.KEYCODE_L -> "l"
            KeyEvent.KEYCODE_F -> "f"
            KeyEvent.KEYCODE_D -> "d"
            KeyEvent.KEYCODE_P -> "p"
            KeyEvent.KEYCODE_N -> "n"
            KeyEvent.KEYCODE_J -> "j"
            KeyEvent.KEYCODE_I -> "i"
            KeyEvent.KEYCODE_C -> "c"
            KeyEvent.KEYCODE_0 -> "0"
            KeyEvent.KEYCODE_1 -> "1"
            KeyEvent.KEYCODE_2 -> "2"
            KeyEvent.KEYCODE_3 -> "3"
            KeyEvent.KEYCODE_4 -> "4"
            KeyEvent.KEYCODE_5 -> "5"
            KeyEvent.KEYCODE_LEFT_BRACKET -> "["
            KeyEvent.KEYCODE_RIGHT_BRACKET -> "]"
            KeyEvent.KEYCODE_COMMA -> ","
            KeyEvent.KEYCODE_MINUS -> "-"
            KeyEvent.KEYCODE_EQUALS -> "="
            KeyEvent.KEYCODE_DPAD_LEFT -> "left"
            KeyEvent.KEYCODE_DPAD_RIGHT -> "right"
            KeyEvent.KEYCODE_F12 -> "f12"
            else -> return null
        }
        return resolve(ctrl, shift, alt, key)
    }
}

/**
 * Geser tepi (edge swipe) back/forward (v0.8.2, parity iOS
 * allowsBackForwardNavigationGestures). Pure — bisa diuji JVM.
 * edgePx = lebar zona tepi (48dp), minDxPx = jarak geser minimal (100dp).
 */
object EdgeSwipe {
    enum class Direction { Back, Forward }

    fun resolve(
        downX: Float, viewWidth: Float, dx: Float, dy: Float,
        edgePx: Float, minDxPx: Float
    ): Direction? {
        // Gerakan harus dominan horizontal, bukan scroll vertikal.
        if (kotlin.math.abs(dy) > kotlin.math.abs(dx) * 0.5f) return null
        if (downX <= edgePx && dx >= minDxPx) return Direction.Back
        if (downX >= viewWidth - edgePx && dx <= -minDxPx) return Direction.Forward
        return null
    }
}
