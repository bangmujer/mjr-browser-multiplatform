package com.bangmujer.mjrbrowser

import android.os.Bundle
import android.view.KeyEvent
import androidx.appcompat.app.AppCompatActivity
import androidx.fragment.app.Fragment
import androidx.fragment.app.FragmentManager
import com.bangmujer.mjrbrowser.databinding.ActivityMainBinding

/**
 * Shell Android native (Kotlin): 5 tab (Browser, Unduh,
 * Riwayat, AI, Tools) — BottomNavigationView maks 5 item; tab Musik
 * (placeholder) dihapus dari menu 2026-12-13 karena item ke-6
 * membuat inflate layout selalu gagal (FC di semua peluncuran).
 * Browser = WebView sistem (Chromium). Satu DownloadManager dipakai
 * bersama Browser + Unduh + Riwayat (slice 2).
 */
class MainActivity : AppCompatActivity() {

    private lateinit var binding: ActivityMainBinding

    val downloadManager: DownloadManager by lazy { DownloadManager(applicationContext) }

    // Fragmen tab dipertahankan (hide/show, bukan replace) supaya WebView
    // browser TIDAK dimuat ulang tiap ganti tab — dan tab Forensik bisa
    // memanggil eval di WebView yang masih hidup (slice 5).
    private val tabFragments = mutableMapOf<Int, Fragment>()
    private var currentTabId = R.id.nav_browser

    override fun onCreate(savedInstanceState: Bundle?) {
        MjrSync.applyTheme(applicationContext)
        super.onCreate(savedInstanceState)
        binding = ActivityMainBinding.inflate(layoutInflater)
        setContentView(binding.root)
        SecretStore.init(applicationContext)
        downloadManager.connections = MjrSettings(applicationContext).connections
        downloadManager.load()
        // Batch B: terapkan proxy tersimpan ke WebView + ApiTester SEBELUM
        // halaman pertama dimuat (override proxy hanya berlaku untuk
        // koneksi yang dibuka setelah listener-nya dipanggil).
        WebViewProxy.apply(applicationContext)
        val proxySettings = MjrSettings(applicationContext)
        ApiTesterSender.proxy = MjrProxy.resolveApiProxy(
            proxySettings.proxyEnabled, proxySettings.proxyHost,
            proxySettings.proxyPort, proxySettings.proxyType
        )
        showTab(R.id.nav_browser)
        binding.bottomNav.setOnItemSelectedListener { item ->
            showTab(item.itemId)
            true
        }
    }

    fun supportsBrowserPip(): Boolean = android.os.Build.VERSION.SDK_INT >= 26 &&
        packageManager.hasSystemFeature(android.content.pm.PackageManager.FEATURE_PICTURE_IN_PICTURE) &&
        currentTabId == R.id.nav_browser

    fun enterBrowserPip(width: Int, height: Int): Boolean {
        if (!supportsBrowserPip() || android.os.Build.VERSION.SDK_INT < 26) return false
        val ratio = (width.toDouble() / height).coerceIn(1.0 / 2.39, 2.39)
        browserFragment()?.setPipChrome(true)
        binding.bottomNav.visibility = android.view.View.GONE
        val ok = runCatching {
            enterPictureInPictureMode(android.app.PictureInPictureParams.Builder()
                .setAspectRatio(android.util.Rational((ratio * 1000).toInt(), 1000)).build())
        }.getOrDefault(false)
        if (!ok) {
            browserFragment()?.setPipChrome(false)
            binding.bottomNav.visibility = android.view.View.VISIBLE
        }
        return ok
    }

    override fun onPictureInPictureModeChanged(isInPictureInPictureMode: Boolean, newConfig: android.content.res.Configuration) {
        super.onPictureInPictureModeChanged(isInPictureInPictureMode, newConfig)
        if (!isInPictureInPictureMode) {
            binding.bottomNav.visibility = android.view.View.VISIBLE
            browserFragment()?.setPipChrome(false)
        }
    }

    /**
     * Pintasan keyboard eksternal (v0.8.2, parity iOS Cmd+ → Ctrl+):
     * diteruskan ke BrowserFragment apa pun tab bawah yang aktif.
     * Ctrl+A/C/V/X dll. tidak dipetakan → jalan normal di kolom teks.
     */
    override fun dispatchKeyEvent(event: KeyEvent): Boolean {
        if (event.action == KeyEvent.ACTION_DOWN) {
            val match = KeyboardShortcuts.resolveKeyCode(
                event.keyCode, event.isCtrlPressed, event.isShiftPressed, event.isAltPressed
            )
            if (match != null) return browserFragment()?.handleShortcut(match) ?: false
        }
        return super.dispatchKeyEvent(event)
    }

    private fun createTab(id: Int): Fragment = when (id) {
        R.id.nav_browser -> BrowserFragment()
        R.id.nav_downloads -> DownloadsFragment()
        R.id.nav_history -> HistoryFragment()
        R.id.nav_ai -> AiFragment()
        R.id.nav_tools -> ToolsFragment()
        else -> PlaceholderFragment.newInstance("?", "")
    }

    private fun showTab(id: Int) {
        // Tutup dulu halaman alat/forensik yang mungkin sedang terbuka.
        supportFragmentManager.popBackStackImmediate(null, FragmentManager.POP_BACK_STACK_INCLUSIVE)
        val fm = supportFragmentManager
        val tx = fm.beginTransaction()
        for ((_, f) in tabFragments) tx.hide(f)
        val f = tabFragments.getOrPut(id) { createTab(id) }
        if (!f.isAdded) tx.add(R.id.fragmentContainer, f) else tx.show(f)
        tx.commit()
        currentTabId = id
    }

    /** Fragmen Browser yang sedang hidup (untuk eval forensik). */
    fun browserFragment(): BrowserFragment? =
        tabFragments[R.id.nav_browser] as? BrowserFragment

    /** URL halaman browser saat ini (untuk alat AI page_info, v0.6.0). */
    fun currentBrowserUrl(): String = browserFragment()?.currentUrl ?: ""

    /** Fragmen Unduh yang sedang hidup (untuk fokus kotak Tempel Link). */
    fun downloadsFragment(): DownloadsFragment? =
        tabFragments[R.id.nav_downloads] as? DownloadsFragment

    /** Pindah ke tab Unduh + fokus kotak Tempel Link (tujuan kartu Terabox/YouTube/MEGA). */
    fun navigateToDownloadsAndFocusLink() {
        navigateToDownloads()
        downloadsFragment()?.focusLinkInput()
    }

    /** Buka halaman Forensik untuk URL browser saat ini (dari toolbar). */
    fun showForensics() {
        if (browserFragment()?.isPrivateActive() == true) {
            android.widget.Toast.makeText(this, "Forensik tidak merekam tab samaran.", android.widget.Toast.LENGTH_SHORT).show()
            return
        }
        val f = ForensicsFragment()
        val tx = supportFragmentManager.beginTransaction()
        tabFragments[currentTabId]?.let { tx.hide(it) }
        tx.add(R.id.fragmentContainer, f)
        tx.addToBackStack("forensics")
        tx.commit()
    }

    /** Buka fragmen alat (Kata Sandi / QR / Userscript / Berbagi) di atas tab. */
    fun openTool(f: Fragment, tag: String) {
        val tx = supportFragmentManager.beginTransaction()
        tabFragments[currentTabId]?.let { tx.hide(it) }
        tx.add(R.id.fragmentContainer, f)
        tx.addToBackStack(tag)
        tx.commit()
    }

    /** Pindah ke tab Unduh (dipakai tombol "Unduh" di Browser). */
    fun navigateToDownloads() {
        binding.bottomNav.selectedItemId = R.id.nav_downloads
    }

    fun navigateToTools() {
        binding.bottomNav.selectedItemId = R.id.nav_tools
    }

    fun navigateToBrowser() {
        binding.bottomNav.selectedItemId = R.id.nav_browser
    }
}
