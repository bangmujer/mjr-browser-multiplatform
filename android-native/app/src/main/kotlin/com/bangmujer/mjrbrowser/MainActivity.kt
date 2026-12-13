package com.bangmujer.mjrbrowser

import android.os.Bundle
import android.view.KeyEvent
import android.view.View
import java.io.File
import androidx.appcompat.app.AppCompatActivity
import androidx.fragment.app.Fragment
import androidx.fragment.app.FragmentManager
import com.bangmujer.mjrbrowser.databinding.ActivityMainBinding

/**
 * Shell Android native (Kotlin): 6 tab sama seperti Flutter
 * (Browser, Unduh, Riwayat, Musik, AI, Tools).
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
        setupMiniPlayer()
    }

    // Batch D: mini-player di atas bilah bawah, tampil selama ada lagu yang
    // sedang diputar/dijeda; ketuk barnya → tab Musik, tombolnya → putar/jeda.
    private val miniPlayerListener = object : MusicPlayerListener {
        override fun onMusicStateChanged() {
            updateMiniPlayer()
        }
    }

    private fun setupMiniPlayer() {
        binding.miniPlayerBar.setOnClickListener { navigateToMusic() }
        binding.miniPlayerPlayPause.setOnClickListener { MusicPlayer.toggle() }
        MusicPlayer.addListener(miniPlayerListener)
        updateMiniPlayer()
    }

    private fun updateMiniPlayer() {
        val path = MusicPlayer.currentPath
        if (path == null) {
            binding.miniPlayerBar.visibility = View.GONE
            return
        }
        binding.miniPlayerBar.visibility = View.VISIBLE
        binding.miniPlayerTitle.text = File(path).nameWithoutExtension
        binding.miniPlayerPlayPause.text = if (MusicPlayer.isPlaying) "⏸" else "▶"
    }

    /**
     * Batch D: TIDAK ada background playback (tidak ada foreground service
     * di batch ini) — pemutaran dijeda begitu app meninggalkan foreground.
     * Pindah tab di dalam app TIDAK menjeda (activity tetap foreground).
     */
    override fun onPause() {
        super.onPause()
        MusicPlayer.pause()
    }

    override fun onDestroy() {
        MusicPlayer.removeListener(miniPlayerListener)
        MusicPlayer.release()
        super.onDestroy()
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

    // Batch D: tab File Saya ditambahkan; tab Musik kini memakai MusicFragment
    // (pemutar asli) sebagai pengganti placeholder-nya — PlaceholderFragment
    // sendiri tetap ada dan tetap dipakai cabang else di bawah.
    private fun createTab(id: Int): Fragment = when (id) {
        R.id.nav_browser -> BrowserFragment()
        R.id.nav_downloads -> DownloadsFragment()
        R.id.nav_history -> HistoryFragment()
        R.id.nav_files -> MyFilesFragment()
        R.id.nav_music -> MusicFragment()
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

    /** Pindah ke tab Musik (dipakai tombol "Putar" di File Saya). */
    fun navigateToMusic() {
        binding.bottomNav.selectedItemId = R.id.nav_music
    }
}
