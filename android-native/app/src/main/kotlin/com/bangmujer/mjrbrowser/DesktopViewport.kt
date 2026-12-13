package com.bangmujer.mjrbrowser

/**
 * Viewport mode desktop per situs (ronde 2, item F6c) — logika murni.
 *
 * Arti "mode desktop" di iOS, sesuai komentar port di SiteSetting
 * (Android + C#): mode desktop = UA desktop. Tidak ada flag viewport
 * terpisah di pengaturan per situs iOS. Di Android, UA saja tidak
 * cukup: situs yang membaca `viewport` meta tetap menyajikan layout
 * mobile. Karena itu mode Desktop di Android DITAMBAH perilaku
 * viewport WebView yang setara dengan "Request Desktop Site" di
 * Chrome Android: viewport lebar + muat dengan overview, supaya
 * halaman dirender seperti di layar lebar. Mode Mobile/Default/
 * Kustom mengembalikan setelan viewport bawaan WebView (false/false)
 * — nilai default platform, bukan tebakan.
 *
 * Batas jujur: WebView tidak punya emulasi sentuhan/pointer desktop —
 * situs yang mendeteksi perangkat lewat `pointer: coarse` / touch
 * API tetap melihat perangkat sentuh. Perubahan viewport diterapkan
 * di [applySiteSettingsFor]; halaman yang sedang tampil perlu muat
 * ulang agar viewport baru berlaku (dialog pengaturan situs sudah
 * memuat ulang setelah Simpan, seperti sebelumnya). Di desktop CEF
 * tidak ada padanan preferensi viewport: jendela desktop memang
 * sudah lebar, jadi mode desktop di sana tetap UA saja (lihat
 * LIMITATIONS/FEATURES).
 */
data class DesktopViewport(val useWideViewPort: Boolean, val loadWithOverviewMode: Boolean)

object DesktopViewportPolicy {
    fun viewportFor(userAgent: SiteUserAgent): DesktopViewport =
        if (userAgent == SiteUserAgent.DESKTOP) {
            DesktopViewport(useWideViewPort = true, loadWithOverviewMode = true)
        } else {
            DesktopViewport(useWideViewPort = false, loadWithOverviewMode = false)
        }

    /** True bila mode ini mengubah viewport dibanding mode lain. */
    fun isDesktopMode(userAgent: SiteUserAgent): Boolean =
        userAgent == SiteUserAgent.DESKTOP
}
