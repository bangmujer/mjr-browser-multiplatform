package com.bangmujer.mjrbrowser

import android.annotation.SuppressLint
import android.app.AlertDialog
import android.content.Context
import android.os.Bundle
import android.os.Looper
import android.view.LayoutInflater
import android.view.MotionEvent
import android.view.View
import android.view.ViewGroup
import android.view.inputmethod.InputMethodManager
import android.webkit.WebChromeClient
import android.webkit.WebResourceRequest
import android.webkit.WebSettings
import android.webkit.WebResourceError
import android.webkit.WebResourceResponse
import android.webkit.WebView
import android.webkit.WebViewClient
import android.widget.ArrayAdapter
import android.widget.Button
import android.widget.LinearLayout
import android.widget.Spinner
import android.widget.TextView
import android.widget.Toast
import androidx.activity.OnBackPressedCallback
import androidx.fragment.app.Fragment
import com.google.android.material.bottomsheet.BottomSheetDialog
import com.bangmujer.mjrbrowser.databinding.FragmentBrowserBinding
import java.util.UUID
import java.util.concurrent.CountDownLatch
import java.util.concurrent.Executors
import java.util.concurrent.TimeUnit

/**
 * Tab Browser: WebView sistem (Chromium) + address bar + tombol navigasi.
 * Sistem tab (paritas iOS v1.1.20): satu WebView + state per tab disimpan
 * lewat saveState/restoreState — judul/URL dicatat per tab, tab halaman
 * awal tidak dicatat saat ditutup, tab terakhir yang ditutup dibuka ulang
 * dari pengalih tab (tombol jumlah tab di toolbar). Daftar tab hanya
 * di memori (tidak persisten antar proses — beda dengan iOS).
 * Batch C: tab biasa (bukan incognito/halaman awal) dipersistensi
 * sebagai id/judul/URL/grup/waktu-terakhir-dipakai di TabStore dan
 * dipulihkan saat launch dengan muat ulang segar (tanpa bundle WebView
 * di disk); tab incognito tetap tidak pernah ditulis ke disk.
 */
class BrowserFragment : Fragment() {

    private var _binding: FragmentBrowserBinding? = null
    private val binding get() = _binding!!
    private var privateView: WebView? = null
    private var privateProfileName: String? = null
    private val activeWebView: WebView get() = activeWebViewOrNull()!!
    private fun activeWebViewOrNull(): WebView? = _binding?.let {
        if (activeTab?.isIncognito == true) privateView else it.webView
    }
    fun isPrivateActive(): Boolean = activeTab?.isIncognito == true
    private fun privateSupported(): Boolean = runCatching {
        androidx.webkit.WebViewFeature.isFeatureSupported(androidx.webkit.WebViewFeature.MULTI_PROFILE)
    }.getOrDefault(false)
    private fun sweepPrivateProfiles() {
        if (!privateSupported()) return
        runCatching {
            val store = androidx.webkit.ProfileStore.getInstance()
            store.getAllProfileNames().filter { it.startsWith("mjr-private-") }.forEach { name ->
                runCatching { store.deleteProfile(name) }
            }
        }
    }
    private fun ensurePrivateView(): Boolean {
        if (privateView != null) return true
        if (!privateSupported()) {
            Toast.makeText(requireContext(), "WebView ini tidak mendukung samaran terisolasi. Perbarui Android System WebView.", Toast.LENGTH_LONG).show()
            return false
        }
        val view = WebView(requireContext())
        val name = "mjr-private-" + UUID.randomUUID()
        return try {
            androidx.webkit.WebViewCompat.setProfile(view, name) // before any other WebView operation
            privateView = view
            privateProfileName = name
            configureWebView(view, true)
            true
        } catch (e: Exception) {
            privateView = null; privateProfileName = null
            view.destroy()
            runCatching { androidx.webkit.ProfileStore.getInstance().deleteProfile(name) }
            Toast.makeText(requireContext(), "Profil samaran gagal dibuat.", Toast.LENGTH_LONG).show()
            false
        }
    }
    private fun mountActiveWebView() {
        val target = activeWebView
        val parent = binding.refreshLayout
        val other = if (target === binding.webView) privateView else binding.webView
        if (other != null && other.parent === parent) {
            other.stopLoading(); other.onPause()
            parent.removeView(other)
        }
        if (target.parent !== parent) {
            (target.parent as? ViewGroup)?.removeView(target)
            parent.addView(target, ViewGroup.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.MATCH_PARENT))
        }
        target.onResume()
    }
    private fun destroyPrivateProfile() {
        privateView?.let {
            (it.parent as? ViewGroup)?.removeView(it)
            it.stopLoading(); it.destroy()
        }
        privateView = null
        val name = privateProfileName
        privateProfileName = null
        if (name != null) runCatching {
            val store = androidx.webkit.ProfileStore.getInstance()
            if (!store.deleteProfile(name)) {
                // If Chromium has not released the WebView yet, retry after destruction.
                android.os.Handler(Looper.getMainLooper()).postDelayed({
                    runCatching { store.deleteProfile(name) }
                }, 1000)
            }
        }
    }

    private var lastMediaJson: String? = null
    // Batch E Tahap E1: alur baca meter (bridge + konfirmasi). Null
    // sampai dibuat di onCreateView; tidak mengubah tab/tab lain.
    private var meterOcrFlow: MeterOcrFlow? = null
    // Sheet error halaman (port iOS 1.2.84, F2): satu sheet sekali jalan
    // untuk muat yang sedang berjalan; kunci "url|http|kode" mencegah
    // sheet ganda untuk kegagalan yang sama. Sheet hanya overlay —
    // WebView di belakangnya tidak diblokir/diganti halaman error.
    private var pageErrorSheet: BottomSheetDialog? = null
    private var pageErrorKey: String? = null

    private class BrowserTab(
        val id: String,
        var title: String,
        var url: String,
        var state: Bundle?,
        /** Incognito (v0.6.0): tanpa cache persisten, tidak dicatat saat ditutup. */
        var isIncognito: Boolean = false,
        /** Grup tab (v0.6.0): id grup, atau null = tanpa grup. */
        var groupId: String? = null,
        /** Tab halaman awal (v0.7.0, port iOS showsStartPage): belum ada URL. */
        var isStartPage: Boolean = false,
        /** Terakhir dipakai (Batch C, port iOS lastUsedAt): batas tab tidak aktif 21 hari. */
        var lastUsedAt: Long = System.currentTimeMillis()
    )

    /** Satu aksi di grid menu berpaging (Batch C, port iOS 1.2.68). */
    private data class BrowserMenuItem(
        val icon: String,
        val label: String,
        val action: () -> Unit
    )

    private val tabs = mutableListOf<BrowserTab>()
    private val closedTabs = ClosedTabStack()
    private var activeTab: BrowserTab? = null
    private lateinit var interceptRules: InterceptRuleStore
    private var findText = ""
    // v0.8.2: gestur — tombol kembali sistem + hard reload tertunda.
    private var backPressedCallback: OnBackPressedCallback? = null
    private var hardReloadPending = false
    // v0.7.0: halaman awal — mode edit favorit + tampilkan semua favorit.
    private var editingFavorites = false
    private var showAllFavorites = false
    // v0.7.0: cari suara di halaman awal (SpeechRecognizer sistem, pola AiFragment).
    private var speechRecognizer: android.speech.SpeechRecognizer? = null
    private var voiceListening = false
    private var pendingVoiceSearch: android.widget.EditText? = null
    private val requestMicPermission = registerForActivityResult(
        androidx.activity.result.contract.ActivityResultContracts.RequestPermission()
    ) { granted ->
        if (granted) pendingVoiceSearch?.let { startVoiceSearch(it) }
        else android.widget.Toast.makeText(
            requireContext(), "Izin mikrofon diperlukan untuk cari suara.", android.widget.Toast.LENGTH_SHORT
        ).show()
    }

    companion object {
        private const val HOME_URL = "https://www.google.com"
        private const val DEFAULT_MOBILE_UA =
            "Mozilla/5.0 (Linux; Android 13; Pixel 7) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/126.0.0.0 Mobile Safari/537.36"
        private const val DEFAULT_DESKTOP_UA =
            "Mozilla/5.0 (X11; Linux x86_64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/126.0.0.0 Safari/537.36"
    }

    @SuppressLint("SetJavaScriptEnabled")
    override fun onCreateView(
        inflater: LayoutInflater, container: ViewGroup?, savedInstanceState: Bundle?
    ): View {
        _binding = FragmentBrowserBinding.inflate(inflater, container, false)
        interceptRules = InterceptRuleStore(requireContext().filesDir).also { it.load() }
        // v0.7.0 Batch D: breakpoint ditahan → dialog jeda (antrean,
        // satu dialog sekali jalan; JS auto-lanjut setelah 60 dtk).
        ForensicStore.onBreakpoint = { _, ev ->
            activity?.runOnUiThread {
                bpQueue.add("" to ev)
                showNextBreakpoint()
            }
        }
        sweepPrivateProfiles()
        configureWebView(binding.webView, false)
        binding.goButton.setOnClickListener { navigate() }
        binding.bookmarkButton.setOnClickListener { addBookmark() }
        binding.readingListButton.setOnClickListener { showReadingListDialog() }
        binding.printButton.setOnClickListener { printPage() }
        binding.downloadButton.setOnClickListener { downloadLastMedia() }
        binding.autofillButton.setOnClickListener { autofillForCurrentHost() }
        binding.forensicsButton.setOnClickListener {
            (requireActivity() as MainActivity).showForensics()
        }
        binding.readerButton.setOnClickListener { showReaderMode() }
        binding.translateButton.setOnClickListener { translatePage() }
        binding.siteSettingsButton.setOnClickListener { showSiteSettings() }
        binding.findButton.setOnClickListener { showFindBar() }
        binding.tabsButton.setOnClickListener { showTabSwitcher() }
        binding.menuButton.setOnClickListener { showPagedMenu() }
        binding.findNextButton.setOnClickListener { findNext() }
        binding.findPrevButton.setOnClickListener { findPrev() }
        binding.findCloseButton.setOnClickListener { hideFindBar() }
        binding.findInput.addTextChangedListener(object : android.text.TextWatcher {
            override fun beforeTextChanged(s: CharSequence?, start: Int, count: Int, after: Int) {}
            override fun onTextChanged(s: CharSequence?, start: Int, before: Int, count: Int) {}
            override fun afterTextChanged(editable: android.text.Editable?) {
                findText = editable?.toString() ?: ""
                if (findText.isEmpty()) {
                    activeWebView.clearMatches()
                    binding.findCount.text = "0/0"
                } else {
                    activeWebView.findAllAsync(findText)
                }
            }
        })
        binding.findInput.setOnEditorActionListener { _, _, _ -> findNext(); true }
        binding.backButton.setOnClickListener { if (activeWebView.canGoBack()) activeWebView.goBack() }
        binding.forwardButton.setOnClickListener { if (activeWebView.canGoForward()) activeWebView.goForward() }
        // --- Gestur (v0.8.2, parity iOS) ---
        // Tombol reload: klik = reload, tahan = hard reload (tanpa cache).
        binding.reloadButton.setOnClickListener { activeWebView.reload() }
        binding.reloadButton.setOnLongClickListener { hardReload(); true }
        // Tahan tombol back = daftar riwayat mundur (ala iOS long-press back).
        binding.backButton.setOnLongClickListener { showBackHistory(); true }
        // Tarik refresh: SwipeRefreshLayout membungkus WebView di layout.
        binding.refreshLayout?.let { swipe ->
            swipe.isEnabled = MjrSettings(requireContext()).gesturesEnabled
            swipe.setOnRefreshListener { activeWebView.reload() }
        }
        setupPillSwipe()
        setupBackPressed()
        binding.addressBar.setOnEditorActionListener { _, _, _ -> navigate(); true }
        if (tabs.isEmpty()) {
            // Batch C: pulihkan tab tersimpan (bukan incognito) bila ada;
            // tanpa file tersimpan, perilaku lama: satu tab halaman awal.
            if (!restorePersistedTabs()) {
                val tab = BrowserTab(UUID.randomUUID().toString(), "Tab baru", "", null, isStartPage = true)
                tabs.add(tab)
                activeTab = tab
                showStartPage(true)
            }
        }
        refreshTabsButton()
        return binding.root
    }

    @SuppressLint("SetJavaScriptEnabled")
    private fun configureWebView(webView: WebView, privateMode: Boolean) {
        webView.settings.javaScriptEnabled = true
        webView.settings.domStorageEnabled = true
        webView.settings.mediaPlaybackRequiresUserGesture = false
        // Ronde 2 F6b: Safe Browsing tetap NYALA di semua mode (tidak
        // ada saklar yang mematikannya). API 26+ — di bawah itu
        // pemanggilannya tidak ada, jadi dijaga versi SDK-nya.
        if (android.os.Build.VERSION.SDK_INT >= 26) {
            try { webView.settings.safeBrowsingEnabled = true } catch (_: Exception) { }
        }
        // Ronde 2 F6b: cookie pihak ketiga hanya ditolak dalam mode
        // Ketat; Standar mengembalikan default platform (diterima).
        try {
            (if (privateMode) androidx.webkit.WebViewCompat.getProfile(webView).cookieManager
                else android.webkit.CookieManager.getInstance()).setAcceptThirdPartyCookies(
                webView, !MjrSettings(requireContext()).trackingProtectionStrict
            )
        } catch (_: Exception) { }
        // Bridge JS → Kotlin (MjrLog/MjrMedia/MjrShare) + skrip bersama MJR.
        // MjrLog: pertama forensik (rekaman jaringan dll.), sisanya log biasa.
        // v0.8.7: attach membuat nonce bridge per WebView; nonce yang
        // sama diteruskan ke prelude injeksi + bridge meter.
        val bridgeNonce = MjrJsBridge.attach(
            webView,
            onLog = { msg -> if (!privateMode && activeWebViewOrNull() === webView) ForensicStore.recordFromJson(msg, activeTabId()) },
            onMedia = { json ->
                if (activeWebViewOrNull() === webView) {
                    lastMediaJson = json
                    binding.addressBar.hint = "Media: $json"
                }
            },
            onShare = { json ->
                if (activeWebViewOrNull() === webView) binding.addressBar.hint = "Share Terabox: $json"
            },
            onDevTools = { json ->
                if (!privateMode && activeWebViewOrNull() === webView) DevToolsStore.recordFromJson(activeTabId(), json)
            }
        )
        // Batch E Tahap E1: bridge baca meter — dipasang/dilepas per
        // halaman oleh syncBridgeForUrl (hanya host inspeksi). Isi
        // form HANYA lewat __mjrMeterFill setelah konfirmasi, batal
        // lewat __mjrMeterDone; AVG tidak pernah dikirim ke form.
        if (!privateMode) meterOcrFlow = MeterOcrFlow(
            requireContext(),
            bridgeNonce = bridgeNonce,
            onFill = { req, values ->
                evalPageJsAsync(MeterFillScript.buildFillScript(req, values))
            },
            onDone = { req ->
                evalPageJsAsync(MeterFillScript.buildDoneScript(req))
            }
        )
        val userscripts = UserscriptManager(requireContext())
        userscripts.load()
        // Ronde 2 F6b: mode Ketat memaksa adblock terinjeksikan dan
        // menyetel flag tracking-protection.js; Standar = skrip itu
        // terinjeksikan tapi tidak aktif (flag tidak disetel).
        val trackingStrict = MjrSettings(requireContext()).trackingProtectionStrict
        val enabledBuiltinFiles = userscripts.enabledBuiltinFiles().toMutableSet()
        if (privateMode) enabledBuiltinFiles.removeAll { it.contains("forensic", true) || it.contains("devtools", true) || it.contains("meter", true) }
        if (TrackingProtection.adblockInjected("adblock.js" in enabledBuiltinFiles, trackingStrict)) {
            enabledBuiltinFiles.add("adblock.js")
        }
        val injectionScript = (if (trackingStrict) "window.__mjrTrackingStrict = true;\n" else "") +
            MjrJsBridge.buildInjectionScript(
                requireContext(),
                enabledFiles = enabledBuiltinFiles,
                customScripts = if (privateMode) emptyList() else userscripts.enabledCustomSources(),
                bridgeNonce = bridgeNonce
            )
        webView.webViewClient = object : WebViewClient() {
            override fun shouldOverrideUrlLoading(
                view: WebView, request: WebResourceRequest
            ): Boolean {
                if (activeWebViewOrNull() !== view) return false
                // Ronde 2 F6a: HTTPS-Only hanya untuk navigasi frame
                // utama; subresource + skema non-http tidak disentuh.
                if (request.isForMainFrame) {
                    try {
                        val s = MjrSettings(view.context)
                        val upgraded = HttpsOnlyPolicy.upgradeUrl(
                            request.url.toString(), s.httpsOnlyEnabled,
                            HttpsOnlyPolicy.parseExceptions(s.httpsOnlyExceptionsJson)
                        )
                        if (upgraded != null && upgraded != request.url.toString()) {
                            binding.addressBar.setText(upgraded)
                            view.loadUrl(upgraded)
                            return true
                        }
                    } catch (_: Exception) { }
                }
                binding.addressBar.setText(request.url.toString())
                return false
            }

            override fun shouldInterceptRequest(
                view: WebView, request: WebResourceRequest
            ): android.webkit.WebResourceResponse? {
                // Ronde 2 F6b: mode Ketat memblokir subresource pelacak
                // dengan respons kosong 204. Frame utama tidak pernah
                // diblokir; selain itu kembalikan null (= perilaku lama).
                try {
                    val strict = MjrSettings(view.context).trackingProtectionStrict
                    if (TrackingProtection.shouldBlockRequest(
                            request.url.toString(), request.isForMainFrame, strict
                        )
                    ) {
                        return android.webkit.WebResourceResponse(
                            "text/plain", "UTF-8", 204, "No Content",
                            emptyMap<String, String>(), java.io.ByteArrayInputStream(ByteArray(0))
                        )
                    }
                } catch (_: Exception) { }
                return null
            }

            override fun onPageStarted(view: WebView, url: String, favicon: android.graphics.Bitmap?) {
                // Navigasi baru menggantikan kegagalan sebelumnya (pola iOS:
                // navigateSelected menghapus loadErrorCode/httpErrorCode) —
                // sheet lama ditutup supaya tidak menutupi muat yang baru.
                if (activeWebViewOrNull() !== view) return
                dismissPageErrorSheet()
                if (!privateMode) ForensicStore.setHost(url)
                // Batch E: lepas bridge meter saat meninggalkan halaman
                // inspeksi, supaya tidak menempel di halaman lain.
                if (!privateMode) meterOcrFlow?.syncBridgeForUrl(view, url)
            }

            override fun onPageFinished(view: WebView, url: String) {
                if (activeWebViewOrNull() !== view || activeTab?.isIncognito != privateMode || activeTab?.isStartPage == true) return
                binding.addressBar.setText(url)
                binding.progressBar.visibility = View.GONE
                activeTab?.let {
                    it.url = url
                    it.title = view.title ?: it.title
                    it.isStartPage = false
                    // Batch C: halaman yang selesai dimuat = baru dipakai.
                    it.lastUsedAt = System.currentTimeMillis()
                }
                persistTabs()
                showStartPage(false)
                // v0.8.2: hard reload selesai → kembalikan mode cache normal
                // (incognito tetap tanpa cache) + hentikan indikator tarik refresh.
                if (hardReloadPending) {
                    hardReloadPending = false
                    activeWebView.settings.cacheMode =
                        WebSettings.LOAD_DEFAULT
                }
                binding.refreshLayout?.isRefreshing = false
                backPressedCallback?.isEnabled =
                    activeWebView.visibility == View.VISIBLE && activeWebView.canGoBack()
                // v0.7.0: terapkan pengaturan situs untuk host ini.
                applySiteSettingsFor(url)
                // v0.7.0: terapkan zoom per situs + perbaikan viewport pinch-zoom
                // + catat riwayat browser (bukan tab incognito).
                applyZoomFor(url)
                val tab = activeTab
                if (tab != null && !tab.isIncognito) {
                    BrowserHistoryStore.add(requireContext(), tab.title, url)
                }
                // v0.7.0 Batch D: push aturan intercept ke halaman.
                if (!privateMode) evalPageJsAsync(interceptRules.buildPushScript())
                // Batch E: pasang bridge meter SEBELUM injeksi skrip,
                // supaya auto-normal.js melihat window.MjrMeterOCR di
                // halaman inspeksi (di halaman lain bridge dilepas).
                if (!privateMode) meterOcrFlow?.syncBridgeForUrl(view, url)
                // Konteks JS dibuat ulang tiap navigasi — injeksikan lagi.
                // Skrip menjaga diri dengan flag window.__mjr* per halaman.
                try {
                    MjrJsBridge.inject(view, injectionScript)
                } catch (_: Exception) {
                    // shared-js tidak ikut ter-copy: halaman tetap tampil.
                }
                // Sheet error TIDAK dihapus di onPageFinished (pola iOS:
                // didFinish hanya menghapus loadErrorCode, httpErrorCode
                // bertahan sampai navigasi berikutnya / ditutup user) —
                // kalau status error bertahan, sheet tetap terlihat dan
                // halaman server tetap bisa dilihat lewat Tutup.
            }

            override fun onReceivedError(
                view: WebView, request: WebResourceRequest, error: WebResourceError
            ) {
                // Hanya frame utama (pola iOS: subframe/iklan yang gagal
                // tidak boleh mencap seluruh halaman sebagai rusak) dan
                // hanya http/https. Pemeriksaan host pendingURL ala iOS
                // sengaja TIDAK direplikasi: URL tab Android baru
                // diperbarui di onPageFinished, jadi pemeriksaan itu akan
                // menyembunyikan kegagalan asli lintas-situs/redirect;
                // isForMainFrame di Android sudah menjamin kegagalan ini
                // milik halaman utama itu sendiri.
                if (activeWebViewOrNull() !== view || !request.isForMainFrame) return
                val failingUrl = request.url.toString()
                if (!isHttpUrl(failingUrl)) return
                val message = PageLoadError.loadErrorMessage(
                    error.errorCode, error.description?.toString()
                )
                showPageErrorSheet(failingUrl, error.errorCode, message, isHttpError = false)
            }

            override fun onReceivedHttpError(
                view: WebView, request: WebResourceRequest, errorResponse: WebResourceResponse
            ) {
                // Status HTTP error frame utama: sheet informatif di atas
                // halaman server — navigasi TETAP diizinkan (tidak ada
                // loadUrl/pemblokiran di sini), halaman server tetap di
                // belakang sheet, dan login 401 tetap jalan (Tutup =
                // lihat form login aslinya; tidak ada override autentikasi
                // di fragment ini, jadi perilaku auth WebView tidak berubah).
                if (activeWebViewOrNull() !== view || !request.isForMainFrame) return
                val status = errorResponse.statusCode
                if (status < 400) return
                val failingUrl = request.url.toString()
                if (!isHttpUrl(failingUrl)) return
                val info = PageLoadError.httpErrorInfo(status) ?: return
                showPageErrorSheet(failingUrl, status, info.message, isHttpError = true)
            }
        }
        webView.webChromeClient = object : WebChromeClient() {
            override fun onProgressChanged(view: WebView, progress: Int) {
                if (activeWebViewOrNull() !== view || pipVisibility.isNotEmpty()) return
                binding.progressBar.visibility = View.VISIBLE
                binding.progressBar.progress = progress
            }

            override fun onReceivedTitle(view: WebView, title: String?) {
                if (activeWebViewOrNull() === view && !title.isNullOrBlank()) activeTab?.title = title
            }
        }
        webView.setFindListener { activeMatchOrdinal, numberOfMatches, _ ->
            if (activeWebViewOrNull() === webView) binding.findCount.text =
                if (numberOfMatches == 0) "0/0" else "${activeMatchOrdinal + 1}/$numberOfMatches"
        }
        setupEdgeSwipe(webView)
    }

    val currentUrl: String get() = if (activeTab?.isStartPage != false) "" else activeWebViewOrNull()?.url ?: ""

    // --- Akses alat agen AI (v0.7.0 Batch B) ---
    /** Jalankan blok di UI thread dan tunggu hasilnya (alat AI dipanggil dari thread pekerja). */
    private fun <T> runOnUiSync(block: () -> T): T? {
        if (!isAdded) return null
        val act = activity ?: return null
        if (Looper.getMainLooper().thread == Thread.currentThread()) return runCatching { block() }.getOrNull()
        var result: T? = null
        val latch = CountDownLatch(1)
        act.runOnUiThread {
            result = runCatching { block() }.getOrNull()
            latch.countDown()
        }
        latch.await(10, TimeUnit.SECONDS)
        return result
    }

    /** Daftar tab untuk alat agen (id, judul, URL, aktif, incognito). */
    fun tabInfos(): List<AiTabInfo> {
        val active = activeTab
        return tabs.filterNot { it.isIncognito }.map { AiTabInfo(it.id, it.title, it.url, it == active, false) }
    }

    /** Tab untuk backup (Batch E): bukan tab incognito / halaman awal. */
    fun backupTabs(): List<BackupTab> =
        tabs.filter { !it.isStartPage && !it.isIncognito && it.url.isNotEmpty() && it.url != "about:blank" }
            .map { BackupTab(it.id, it.title, it.url, it.groupId) }

    /** Buka tab-tab hasil restore (Batch E). */
    fun openRestoredTabs(restored: List<BackupTab>) {
        for (t in restored) newTab(t.url, groupId = t.groupId)
    }

    /** Id tab aktif (scope log console DevTools). */
    fun activeTabId(): String = activeTab?.id ?: ""

    /** Buka URL di tab baru (alat agen open_url). */
    fun openUrlInNewTab(url: String): String {
        val ok = runOnUiSync { newTab(url); true } ?: false
        return if (ok) "Dibuka di tab baru: $url" else "Tab browser tidak tersedia."
    }

    /** Tutup tab by id (alat agen close_tab). */
    fun closeTabById(id: String): String {
        val title = runOnUiSync {
            val tab = tabs.firstOrNull { it.id == id } ?: return@runOnUiSync null
            closeTab(tab)
            tab.title
        }
        return if (title != null) "Tab ditutup: $title." else "Tab tidak ditemukan: $id."
    }

    /** Pindah ke tab by id (alat agen switch_tab). */
    fun switchToTab(id: String): String {
        val title = runOnUiSync {
            val tab = tabs.firstOrNull { it.id == id } ?: return@runOnUiSync null
            switchTab(tab)
            tab.title
        }
        return if (title != null) "Pindah ke tab: $title." else "Tab tidak ditemukan: $id."
    }

    /** Evaluasi JS di WebView aktif (alat agen get_page_text/run_javascript/dll). */
    // v0.7.0 Batch D: eval tanpa menunggu hasil (aman dari thread UI —
    // evalPageJs mengembalikan "" di thread utama tanpa mengevaluasi).
    fun evalPageJsAsync(script: String) {
        val wv = activeWebViewOrNull() ?: return
        if (Looper.getMainLooper().thread == Thread.currentThread()) {
            wv.evaluateJavascript(script, null)
        } else {
            activity?.runOnUiThread { wv.evaluateJavascript(script, null) }
        }
    }

    // --- Breakpoint (Batch D): antrean dialog jeda, satu sekali jalan ---
    private val bpQueue = ArrayDeque<Pair<String, ForensicEvent>>()
    private var bpDialogOpen = false

    private fun showNextBreakpoint() {
        if (bpDialogOpen || bpQueue.isEmpty()) return
        val (scope, ev) = bpQueue.removeFirst()
        val bpId = ev.detail.optString("bpId", "")
        if (bpId.isEmpty()) {
            // Tab sudah ditutup — JS auto-lanjut sendiri setelah 60 dtk.
            showNextBreakpoint()
            return
        }
        val ctx = requireContext()
        val urlEdit = android.widget.EditText(ctx).apply { setText(ev.url) }
        val headersEdit = android.widget.EditText(ctx).apply {
            setSingleLine(false)
            val reqH = ev.detail.optJSONObject("reqHeaders")
            val lines = StringBuilder()
            if (reqH != null) {
                for (k in reqH.keys()) {
                    if (lines.isNotEmpty()) lines.append("\n")
                    lines.append(k).append(": ").append(reqH.optString(k, ""))
                }
            }
            setText(lines.toString())
            minLines = 3
        }
        val bodyEdit = android.widget.EditText(ctx).apply {
            setSingleLine(false)
            setText(ev.detail.optString("reqBody", ""))
            minLines = 3
        }
        val layout = android.widget.LinearLayout(ctx).apply {
            orientation = android.widget.LinearLayout.VERTICAL
            setPadding(48, 24, 48, 0)
            addView(android.widget.TextView(ctx).apply { text = "${ev.summary}" })
            addView(android.widget.TextView(ctx).apply { text = "URL (bisa diedit):" })
            addView(urlEdit)
            addView(android.widget.TextView(ctx).apply { text = "Header (satu per baris, format nama: nilai):" })
            addView(headersEdit)
            addView(android.widget.TextView(ctx).apply { text = "Body:" })
            addView(bodyEdit)
        }
        fun parseHeaders(text: String): Map<String, String> {
            val map = mutableMapOf<String, String>()
            for (line in text.split("\n")) {
                val i = line.indexOf(':')
                if (i <= 0) continue
                val k = line.substring(0, i).trim()
                if (k.isEmpty()) continue
                map[k] = line.substring(i + 1).trim()
            }
            return map
        }
        fun resolve(action: String, newUrl: String?, newHeaders: Map<String, String>?, newBody: String?) {
            evalPageJsAsync(InterceptRuleStore.buildResolveScript(bpId, action, newUrl, newHeaders, newBody))
        }
        bpDialogOpen = true
        androidx.appcompat.app.AlertDialog.Builder(ctx)
            .setTitle("Breakpoint: ${ev.detail.optString("message", "Breakpoint")}")
            .setView(layout)
            .setPositiveButton("Lanjutkan") { _, _ -> resolve("continue", null, null, null) }
            .setNeutralButton("Lanjutkan dengan edit") { _, _ ->
                resolve("continue", urlEdit.text.toString(), parseHeaders(headersEdit.text.toString()), bodyEdit.text.toString())
            }
            .setNegativeButton("Batalkan request") { _, _ -> resolve("cancel", null, null, null) }
            .setOnDismissListener {
                bpDialogOpen = false
                showNextBreakpoint()
            }
            .show()
    }

    fun evalPageJs(script: String): String {
        if (!isAdded || Looper.getMainLooper().thread == Thread.currentThread()) return ""
        var out: String? = null
        val latch = CountDownLatch(1)
        activity?.runOnUiThread {
            activeWebViewOrNull()?.evaluateJavascript(script) { value ->
                out = value
                latch.countDown()
            } ?: latch.countDown()
        } ?: return ""
        latch.await(10, TimeUnit.SECONDS)
        val raw = out ?: return ""
        // evaluateJavascript mengembalikan string ber-JSON-quote — buka kutipnya.
        return try {
            val v = org.json.JSONTokener(raw).nextValue()
            if (v is String) v else raw
        } catch (_: Exception) {
            raw
        }
    }

    // --- Sistem tab + buka-ulang tab (paritas v1.1.20) ---
    private fun refreshTabsButton() {
        _binding?.tabsButton?.text = tabs.size.coerceAtLeast(1).toString()
    }

    private fun saveActiveTabState() {
        val tab = activeTab ?: return
        val webView = activeWebViewOrNull() ?: return
        if (tab.isStartPage) return
        tab.url = webView.url ?: tab.url
        tab.title = webView.title ?: tab.title
        // Both types keep only in-memory navigation bundles; private never persists to disk.
        val bundle = Bundle()
        webView.saveState(bundle)
        tab.state = bundle
        lastMediaJson = null
    }

    // --- Persistensi tab + tab tidak aktif (Batch C, port iOS saveTabs/inactiveTabs) ---

    /**
     * Simpan tab biasa ke disk (TabStore). Tab incognito dan tab halaman
     * awal dibuang oleh TabStore.serialize — tidak pernah tertulis.
     * Dipanggil setelah perubahan tab; gagal tulis tidak mengganggu tab
     * yang sedang berjalan (tetap di memori).
     */
    private fun persistTabs() {
        if (!isAdded) return
        try {
            val records = tabs.map {
                SavedTabRecord(it.id, it.title, it.url, it.groupId, it.lastUsedAt, it.isIncognito)
            }
            TabStore.save(requireContext(), records, activeTab?.id)
        } catch (_: Exception) {
        }
    }

    /**
     * Pulihkan tab tersimpan saat launch. Mengembalikan true bila ada
     * tab yang dipulihkan (tab aktif dimuat segar dari URL-nya — bundle
     * WebView tidak disimpan di disk, sama seperti iOS reload segar).
     * False = tidak ada file/isi: pemanggil memakai jalur tab awal lama.
     */
    private fun restorePersistedTabs(): Boolean {
        val session = try {
            TabStore.load(requireContext())
        } catch (_: Exception) {
            return false
        }
        if (session.tabs.isEmpty()) return false
        for (r in session.tabs) {
            tabs.add(
                BrowserTab(r.id, r.title, r.url, null, isIncognito = false, groupId = r.groupId,
                    isStartPage = false, lastUsedAt = r.lastUsedAt)
            )
        }
        val restored = tabs.firstOrNull { it.id == session.activeTabId } ?: tabs.first()
        activeTab = restored
        restored.lastUsedAt = System.currentTimeMillis()
        showStartPage(false)
        activeWebView.loadUrl(restored.url)
        binding.addressBar.setText(restored.url)
        return true
    }

    /** Tab tidak aktif: bukan tab aktif dan tidak dipakai 21+ hari (port iOS inactiveTabs). */
    private fun isInactiveTab(tab: BrowserTab): Boolean =
        TabStore.isInactive(tab.lastUsedAt, tab == activeTab)

    private fun inactiveTabs(): List<BrowserTab> = tabs.filter { isInactiveTab(it) }

    /** Buang state WebView tab tidak aktif (data tab tetap, muat ulang segar saat dibuka lagi). */
    private fun dropInactiveTabStates() {
        for (tab in inactiveTabs()) tab.state = null
    }

    private fun switchTab(tab: BrowserTab) {
        if (tab == activeTab) return
        if (tab.isIncognito && !ensurePrivateView()) return
        dismissPageErrorSheet()
        saveActiveTabState()
        lastMediaJson = null
        activeTab = tab
        mountActiveWebView()
        tab.lastUsedAt = System.currentTimeMillis()
        val webView = activeWebView
        webView.stopLoading()
        webView.settings.cacheMode = WebSettings.LOAD_DEFAULT
        if (tab.isStartPage) {
            showStartPage(true)
            binding.addressBar.setText("")
        } else if (tab.state != null) {
            showStartPage(false)
            if (webView.restoreState(tab.state!!) == null) webView.loadUrl(tab.url)
        } else {
            showStartPage(false)
            webView.loadUrl(tab.url)
        }
        binding.addressBar.hint = if (tab.isIncognito) "Samaran — profil terpisah" else "Cari atau ketik URL"
        applySiteSettingsFor(tab.url)
        refreshTabsButton(); persistTabs(); applyProxyLive()
    }

    private fun newTab(url: String? = null, incognito: Boolean = false, groupId: String? = null) {
        if (incognito && !ensurePrivateView()) return
        dismissPageErrorSheet()
        saveActiveTabState(); lastMediaJson = null
        val tab = BrowserTab(UUID.randomUUID().toString(), "Tab baru", url ?: "", null, incognito, groupId, isStartPage = url == null)
        tabs.add(tab); activeTab = tab
        mountActiveWebView()
        activeWebView.stopLoading()
        activeWebView.settings.cacheMode = WebSettings.LOAD_DEFAULT
        if (url == null) {
            showStartPage(true); binding.addressBar.setText("")
        } else {
            showStartPage(false); activeWebView.loadUrl(url); binding.addressBar.setText(url)
        }
        binding.addressBar.hint = if (incognito) "Samaran — profil terpisah" else "Cari atau ketik URL"
        refreshTabsButton(); persistTabs(); applyProxyLive()
    }

    private fun closeTab(tab: BrowserTab) {
        if (!tab.isIncognito && !tab.isStartPage && tab.url.isNotEmpty()) closedTabs.record(tab.title, tab.url)
        val idx = tabs.indexOf(tab)
        if (idx < 0) return
        val wasActive = tab == activeTab
        tabs.remove(tab)
        if (wasActive) {
            activeTab = null
            if (tabs.isEmpty()) newTab() else switchTab(tabs[maxOf(0, idx - 1)])
        }
        if (tabs.none { it.isIncognito }) destroyPrivateProfile()
        refreshTabsButton(); persistTabs()
    }

    /** Tampilkan/sembunyikan panel halaman awal (v0.7.0). */
    private fun showStartPage(show: Boolean) {
        _binding?.let {
            it.startPageScroll.visibility = if (show) View.VISIBLE else View.GONE
            it.refreshLayout?.visibility = if (show) View.GONE else View.VISIBLE
            activeWebView.visibility = if (show) View.GONE else View.VISIBLE
            backPressedCallback?.isEnabled = !show && activeWebView.canGoBack()
            if (show) buildStartPage()
        }
    }

    // --- Gestur + pintasan keyboard (v0.8.2, parity iOS) ---

    /**
     * Dispatcher pintasan keyboard eksternal (dipanggil MainActivity).
     * Mengembalikan true kalau aksi ditangani.
     */
    fun handleShortcut(match: ShortcutMatch): Boolean {
        val webView = activeWebViewOrNull() ?: return false
        when (match.action) {
            ShortcutAction.NewTab -> newTab()
            ShortcutAction.CloseTab -> activeTab?.let { closeTab(it) }
            ShortcutAction.ReopenClosedTab -> reopenClosedTab()
            ShortcutAction.NewIncognitoTab -> newTab(incognito = true)
            ShortcutAction.NewDownload -> (activity as? MainActivity)?.navigateToDownloadsAndFocusLink()
            ShortcutAction.Reload -> webView.reload()
            ShortcutAction.HardReload -> hardReload()
            ShortcutAction.FocusAddress -> focusAddressBar()
            ShortcutAction.Find -> showFindBar()
            ShortcutAction.Bookmark -> addBookmark()
            ShortcutAction.Print -> printPage()
            ShortcutAction.GoBack -> if (webView.canGoBack()) webView.goBack()
            ShortcutAction.GoForward -> if (webView.canGoForward()) webView.goForward()
            ShortcutAction.Downloads -> (activity as? MainActivity)?.navigateToDownloads()
            ShortcutAction.Settings -> (activity as? MainActivity)?.navigateToTools()
            ShortcutAction.ZoomIn -> adjustZoom(SiteZoom.STEP)
            ShortcutAction.ZoomOut -> adjustZoom(-SiteZoom.STEP)
            ShortcutAction.ZoomReset -> setZoomScale(1.0)
            ShortcutAction.ToggleDevTools -> (activity as? MainActivity)?.openTool(DevToolsFragment(), "devtools")
            ShortcutAction.PrevTab -> switchTabRelative(-1)
            ShortcutAction.NextTab -> switchTabRelative(1)
            ShortcutAction.SwitchTab -> {
                val t = tabs.getOrNull(match.tabIndex - 1)
                if (t != null) switchTab(t)
            }
            // v0.8.7: sidebar hanya desktop; Android tidak punya sidebar.
            ShortcutAction.ToggleSidebar -> Unit
        }
        return true
    }

    /** Muat ulang tanpa cache (Ctrl+Shift+R / tahan tombol reload). */
    private fun hardReload() {
        hardReloadPending = true
        activeWebView.settings.cacheMode = WebSettings.LOAD_NO_CACHE
        activeWebView.reload()
    }

    /** Fokus address bar + pilih semua teks + tampilkan keyboard (Ctrl+L). */
    private fun focusAddressBar() {
        (activity as? MainActivity)?.navigateToBrowser()
        binding.addressBar.requestFocus()
        binding.addressBar.selectAll()
        val imm = requireContext().getSystemService(Context.INPUT_METHOD_SERVICE) as InputMethodManager
        imm.showSoftInput(binding.addressBar, InputMethodManager.SHOW_IMPLICIT)
    }

    /** Zoom per situs untuk tab aktif (pola sama seperti dialog pengaturan situs). */
    private fun adjustZoom(delta: Double) {
        val url = activeTab?.url ?: return
        val host = SiteSettingsStore.hostOf(url) ?: return
        val settings = MjrSettings(requireContext())
        val map = SiteZoom.mapFromJson(settings.siteZoomJson)
        setZoomScale(SiteZoom.adjust(SiteZoom.zoomScaleFor(host, map), delta))
    }

    private fun setZoomScale(scale: Double) {
        val url = activeTab?.url ?: return
        val host = SiteSettingsStore.hostOf(url) ?: return
        val settings = MjrSettings(requireContext())
        val map = SiteZoom.mapFromJson(settings.siteZoomJson)
        val clean = SiteZoom.cleanHost(host)
        if (scale == 1.0) map.remove(clean) else map[clean] = scale
        settings.siteZoomJson = SiteZoom.mapToJson(map)
        applyZoomFor(url)
    }

    /** Pindah tab aktif maju/mundur (parity iOS Cmd+Option+Panah → Ctrl+Alt+Panah). */
    private fun switchTabRelative(delta: Int) {
        if (tabs.isEmpty() || activeTab == null) return
        val idx = (tabs.indexOf(activeTab) + delta + tabs.size) % tabs.size
        switchTab(tabs[idx])
    }

    /**
     * Geser tepi back/forward (parity iOS allowsBackForwardNavigationGestures):
     * geser mulai dari tepi kiri/kanan layar, dominan horizontal.
     * Tidak mengganggu scroll halaman: gerakan vertikal / dari tengah layar
     * diteruskan ke WebView seperti biasa.
     */
    private fun setupEdgeSwipe(webView: WebView) {
        val density = resources.displayMetrics.density
        val edgePx = 48f * density
        val detectPx = 24f * density
        val minDxPx = 100f * density
        var downX = 0f
        var downY = 0f
        var swiping = false
        webView.setOnTouchListener { _, event ->
            if (!MjrSettings(requireContext()).gesturesEnabled) return@setOnTouchListener false
            when (event.actionMasked) {
                MotionEvent.ACTION_DOWN -> {
                    downX = event.x; downY = event.y; swiping = false; false
                }
                MotionEvent.ACTION_MOVE -> {
                    if (!swiping) {
                        val dx = event.x - downX
                        val dy = event.y - downY
                        swiping = kotlin.math.abs(dx) > kotlin.math.abs(dy) * 2f
                            && kotlin.math.abs(dx) > detectPx
                            && (downX <= edgePx || downX >= webView.width - edgePx)
                    }
                    swiping
                }
                MotionEvent.ACTION_UP -> {
                    if (!swiping) return@setOnTouchListener false
                    swiping = false
                    val dir = EdgeSwipe.resolve(
                        downX, webView.width.toFloat(),
                        event.x - downX, event.y - downY, edgePx, minDxPx
                    )
                    when (dir) {
                        EdgeSwipe.Direction.Back -> if (webView.canGoBack()) webView.goBack()
                        EdgeSwipe.Direction.Forward -> if (webView.canGoForward()) webView.goForward()
                        null -> { }
                    }
                    dir != null
                }
                MotionEvent.ACTION_CANCEL -> {
                    swiping = false; false
                }
                else -> false
            }
        }
    }

    /**
     * Geser pill alamat untuk pindah tab (Batch C, parity iOS pill swipe):
     * geser kiri = tab berikutnya, geser kanan = tab sebelumnya.
     * Listener TIDAK PERNAH mengonsumsi sentuhan (selalu false) supaya
     * ketik, kursor, dan seleksi teks di address bar tetap jalan seperti
     * semula; geser hanya dibaca saat address bar TIDAK fokus dan tidak
     * ada seleksi aktif. Geser tepi WebView (setupEdgeSwipe) tidak
     * tersentuh — itu listener terpisah di WebView, bukan di pill.
     * Saklar: Tools → Pengaturan → "Geser pill alamat untuk pindah tab"
     * (default nyala, pola gesturesEnabled).
     */
    private fun setupPillSwipe() {
        val addressBar = binding.addressBar
        val density = resources.displayMetrics.density
        val minDxPx = 100f * density
        var downX = 0f
        var downY = 0f
        addressBar.setOnTouchListener { _, event ->
            when (event.actionMasked) {
                MotionEvent.ACTION_DOWN -> {
                    downX = event.x
                    downY = event.y
                }
                MotionEvent.ACTION_UP -> {
                    val dx = event.x - downX
                    val dy = event.y - downY
                    val editing = addressBar.hasFocus() ||
                        addressBar.selectionStart != addressBar.selectionEnd
                    if (!editing && tabs.size > 1 &&
                        MjrSettings(requireContext()).pillSwipeEnabled &&
                        kotlin.math.abs(dx) > minDxPx &&
                        kotlin.math.abs(dx) > kotlin.math.abs(dy) * 2f
                    ) {
                        if (dx < 0) switchTabRelative(1) else switchTabRelative(-1)
                    }
                }
                MotionEvent.ACTION_CANCEL -> {
                    downX = 0f
                    downY = 0f
                }
            }
            // Selalu false: EditText tetap menerima sentuhan seperti biasa.
            false
        }
    }

    /** Salin URL halaman aktif ke clipboard (aksi menu Batch C). */
    private fun copyCurrentUrl() {
        val url = activeTab?.url?.takeIf { it.isNotBlank() } ?: currentUrl
        if (url.isBlank()) {
            Toast.makeText(requireContext(), "Belum ada URL untuk disalin.", Toast.LENGTH_SHORT).show()
            return
        }
        val clipboard = requireContext().getSystemService(Context.CLIPBOARD_SERVICE)
            as android.content.ClipboardManager
        clipboard.setPrimaryClip(android.content.ClipData.newPlainText("URL", url))
        Toast.makeText(requireContext(), "URL disalin.", Toast.LENGTH_SHORT).show()
    }

    /** Tombol kembali sistem = mundur di WebView (standar browser Android). */
    private fun setupBackPressed() {
        val callback = object : OnBackPressedCallback(false) {
            override fun handleOnBackPressed() {
                val wv = activeWebViewOrNull() ?: return
                if (wv.visibility == View.VISIBLE && wv.canGoBack()) wv.goBack()
                else {
                    isEnabled = false
                    requireActivity().onBackPressedDispatcher.onBackPressed()
                }
            }
        }
        requireActivity().onBackPressedDispatcher.addCallback(viewLifecycleOwner, callback)
        backPressedCallback = callback
    }

    /** Tahan tombol back = pilih halaman dari riwayat mundur (ala iOS long-press back). */
    private fun showBackHistory() {
        val list = activeWebView.copyBackForwardList()
        if (list.currentIndex <= 0) {
            Toast.makeText(requireContext(), "Tidak ada riwayat mundur.", Toast.LENGTH_SHORT).show()
            return
        }
        val items = (list.currentIndex - 1 downTo 0).map { list.getItemAtIndex(it) }
        val titles = items.map { it.title?.takeIf { t -> t.isNotBlank() } ?: it.url }.toTypedArray()
        AlertDialog.Builder(requireContext())
            .setTitle("Riwayat mundur")
            .setItems(titles) { _, which -> activeWebView.loadUrl(items[which].url) }
            .show()
    }

    private fun reopenClosedTab() {
        val closed = closedTabs.reopen() ?: return
        newTab(closed.url)
    }

    /** Pengalih tab: daftar tab terbuka (per grup) + tab baru + buka tab yang ditutup. */
    private fun showTabSwitcher() {
        val ctx = requireContext()
        val box = LinearLayout(ctx).apply {
            orientation = LinearLayout.VERTICAL
            setPadding(48, 24, 48, 24)
        }
        var dialog: AlertDialog? = null
        // Batch C: state WebView tab tidak aktif dibuang saat pengalih dibuka
        // (datanya tetap; dibuka lagi = muat ulang segar dari URL).
        dropInactiveTabStates()
        // Batch C: filter cari tab — baris disembunyikan, bukan dibangun ulang.
        val tabRows = mutableListOf<Pair<View, String>>()
        box.addView(android.widget.EditText(ctx).apply {
            hint = "Cari tab…"
            setSingleLine(true)
            addTextChangedListener(object : android.text.TextWatcher {
                override fun beforeTextChanged(s: CharSequence?, start: Int, count: Int, after: Int) {}
                override fun onTextChanged(s: CharSequence?, start: Int, before: Int, count: Int) {}
                override fun afterTextChanged(editable: android.text.Editable?) {
                    val q = editable?.toString()?.trim()?.lowercase() ?: ""
                    for ((row, haystack) in tabRows) {
                        row.visibility = if (q.isEmpty() || haystack.contains(q)) View.VISIBLE else View.GONE
                    }
                }
            })
        })
        fun sectionTitle(text: String) {
            box.addView(TextView(ctx).apply {
                this.text = text
                setTypeface(typeface, android.graphics.Typeface.BOLD)
                setPadding(0, 16, 0, 8)
            })
        }
        fun tabRow(tab: BrowserTab) {
            val row = LinearLayout(ctx).apply {
                orientation = LinearLayout.HORIZONTAL
                isClickable = true
                setBackgroundResource(android.R.drawable.list_selector_background)
                setPadding(16, 12, 16, 12)
            }
            // Batch C: favicon (pola faviconView yang sudah ada) + baris "terakhir dibuka"
            // untuk tab tidak aktif — tanpa snapshot WebView (tidak ada di kode ini).
            row.addView(faviconView(StartPageData.hostOf(tab.url), 28))
            val mid = LinearLayout(ctx).apply {
                orientation = LinearLayout.VERTICAL
                layoutParams = LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f)
            }
            mid.addView(TextView(ctx).apply {
                text = (if (tab.isIncognito) "◉ " else "") + tab.title
                maxLines = 1
                ellipsize = android.text.TextUtils.TruncateAt.END
                setTypeface(typeface, android.graphics.Typeface.BOLD)
            })
            mid.addView(TextView(ctx).apply {
                text = tab.url
                textSize = 13f
                setTextColor(0xFF888888.toInt())
                maxLines = 1
                ellipsize = android.text.TextUtils.TruncateAt.END
            })
            row.addView(mid)
            if (isInactiveTab(tab)) {
                mid.addView(TextView(ctx).apply {
                    text = "Terakhir dibuka ${TabStore.daysAgo(tab.lastUsedAt)} hari lalu"
                    textSize = 13f
                    setTextColor(0xFF888888.toInt())
                    maxLines = 1
                    ellipsize = android.text.TextUtils.TruncateAt.END
                })
                row.addView(Button(ctx).apply {
                    text = "Buka lagi"
                    setOnClickListener { dialog?.dismiss(); switchTab(tab) }
                })
            }
            row.addView(Button(ctx).apply {
                text = "×"
                setOnClickListener { dialog?.dismiss(); closeTab(tab) }
            })
            row.setOnClickListener { dialog?.dismiss(); switchTab(tab) }
            row.setOnLongClickListener { showMoveToGroupDialog(tab); true }
            box.addView(row)
            tabRows.add(row to (tab.title + " " + tab.url).lowercase())
        }
        // v0.6.0: tab dikelompokkan per grup (tanpa grup dulu, lalu tiap grup).
        // Batch C: tab tidak aktif dikeluarkan dari seksi aktif — mereka
        // punya seksi sendiri di bawah (port iOS InactiveTabsView).
        val groups = loadTabGroups()
        val ungrouped = tabs.filter { it.groupId == null && !isInactiveTab(it) }
        val grouped = tabs.filter { it.groupId != null && !isInactiveTab(it) }
        sectionTitle("Tab terbuka (${tabs.size - inactiveTabs().size})")
        for (tab in ungrouped) tabRow(tab)
        for (g in groups) {
            val members = grouped.filter { it.groupId == g.id }
            if (members.isEmpty()) continue
            sectionTitle("● ${g.name} (${members.size})")
            for (tab in members) tabRow(tab)
        }
        // Batch C: seksi tab tidak aktif (21+ hari) + tutup semua.
        val inactive = inactiveTabs()
        if (inactive.isNotEmpty()) {
            sectionTitle("Tab tidak aktif (${inactive.size})")
            box.addView(TextView(ctx).apply {
                text = "Tab yang tidak digunakan selama 21 hari dikumpulkan di sini. Buka lagi untuk mengaktifkannya, atau tutup semuanya untuk bersih-bersih."
                textSize = 13f
                setTextColor(0xFF888888.toInt())
                setPadding(0, 0, 0, 8)
            })
            for (tab in inactive) tabRow(tab)
            box.addView(Button(ctx).apply {
                text = "Tutup semua tab tidak aktif (${inactive.size})"
                setOnClickListener {
                    dialog?.dismiss()
                    for (tab in inactive.toList()) closeTab(tab)
                    persistTabs()
                }
            })
        }
        box.addView(Button(ctx).apply {
            text = "+ Tab baru"
            setOnClickListener { dialog?.dismiss(); newTab() }
        })
        box.addView(Button(ctx).apply {
            text = "◉ Tab incognito baru"
            setOnClickListener { dialog?.dismiss(); newTab(incognito = true) }
        })
        box.addView(Button(ctx).apply {
            text = "Grup baru…"
            setOnClickListener { dialog?.dismiss(); showNewGroupDialog() }
        })
        if (groups.isNotEmpty()) {
            box.addView(Button(ctx).apply {
                text = "Kelola grup…"
                setOnClickListener { dialog?.dismiss(); showManageGroupsDialog() }
            })
        }
        if (closedTabs.count > 0) {
            sectionTitle("Tab yang baru ditutup")
            val last = closedTabs.all.last()
            box.addView(Button(ctx).apply {
                text = "↩ Buka tab yang ditutup: ${last.title}"
                setOnClickListener { dialog?.dismiss(); reopenClosedTab() }
            })
        }
        // Batch C: bungkus ScrollView supaya daftar panjang bisa digulir
        // (sebelumnya isi dialog bisa terpotong di bawah layar).
        val scroll = android.widget.ScrollView(ctx).apply { addView(box) }
        dialog = AlertDialog.Builder(ctx).setView(scroll).create()
        dialog.show()
    }

    // --- Menu berpaging (Batch C, port pola iOS v1.2.68) ---
    //
    // Android TIDAK punya menu overflow sebelumnya: aksi browser hidup
    // sebagai tombol-tombol toolbar satu per satu. Menu ini DITAMBAHKAN
    // lewat tombol "⋯" baru — semua tombol toolbar lama tetap ada dan
    // tetap jalan; menu hanya jalan pintas kedua ke aksi yang sama.
    // Grid 5 kolom x 4 baris (20/halaman), titik halaman, halaman
    // terakhir meminjam dari sebelumnya (MenuPager). Pindah halaman
    // lewat tombol ‹ › (tanpa geser di dalam dialog, supaya ketukan
    // tile tidak tertukar dengan geser halaman).

    /** Daftar aksi menu — SEMUA aksi toolbar + aksi tab/grup yang sudah ada. */
    private fun buildBrowserMenuItems(): List<BrowserMenuItem> {
        val items = mutableListOf(
            BrowserMenuItem("☆", "Favorit") { addBookmark() },
            BrowserMenuItem("📚", "Daftar bacaan") { showReadingListDialog() },
            BrowserMenuItem("🖨", "Cetak") { printPage() },
            BrowserMenuItem("⬇", "Unduh media") { downloadLastMedia() },
            BrowserMenuItem("🔑", "Isi kata sandi") { autofillForCurrentHost() },
            BrowserMenuItem("🔍", "Forensik") { (requireActivity() as MainActivity).showForensics() },
            BrowserMenuItem("📖", "Mode baca") { showReaderMode() },
            BrowserMenuItem("🌐", "Terjemah") { translatePage() },
            BrowserMenuItem("⚙", "Pengaturan situs") { showSiteSettings() },
            BrowserMenuItem("🌐", "Ganti proxy") { ProxyProfileActions.showQuickSwitch(requireContext()) { reloadActiveTab() } },
            BrowserMenuItem("🗑", "Hapus data situs") { deleteCurrentSiteData() },
            BrowserMenuItem("▣", "PiP video web") { enterWebPip() },
            BrowserMenuItem("🔎", "Cari di halaman") { showFindBar() },
            BrowserMenuItem("＋", "Tab baru") { newTab() },
            BrowserMenuItem("◉", "Tab incognito") { newTab(incognito = true) },
            BrowserMenuItem("📁", "Grup baru…") { showNewGroupDialog() },
            BrowserMenuItem("↻", "Muat ulang") { activeWebView.reload() },
            BrowserMenuItem("⟳", "Hard reload") { hardReload() },
            BrowserMenuItem("↩", "Riwayat mundur") { showBackHistory() },
            BrowserMenuItem("↪", "Buka tab ditutup") { reopenClosedTab() },
            BrowserMenuItem("⧉", "Salin URL") { copyCurrentUrl() },
            BrowserMenuItem("←", "Kembali") { if (activeWebView.canGoBack()) activeWebView.goBack() },
            BrowserMenuItem("→", "Maju") { if (activeWebView.canGoForward()) activeWebView.goForward() },
            BrowserMenuItem("⬇", "Ke Unduhan") { (requireActivity() as MainActivity).navigateToDownloads() },
            BrowserMenuItem("🛠", "Ke Tools") { (requireActivity() as MainActivity).navigateToTools() }
        )
        if (loadTabGroups().isNotEmpty()) {
            items.add(13, BrowserMenuItem("🗂", "Kelola grup…") { showManageGroupsDialog() })
        }
        return items
    }

    /** v1.3.50: hapus data site pada profil WebView tab aktif, tidak menggunakan clearAll. */
    private var pipView: WebView? = null
    private val pipVisibility = linkedMapOf<View, Int>()
    private val pipRestore = """(function(){const s=document.getElementById('mjr-native-pip-style');if(s)s.remove();document.querySelectorAll('[data-mjr-native-pip]').forEach(v=>v.removeAttribute('data-mjr-native-pip'));})()"""

    /** Native Activity PiP, displaying the existing WebView video (not a separate player). */
    private fun enterWebPip() {
        val ctx = requireContext()
        val act = activity as? MainActivity ?: return
        if (!act.supportsBrowserPip()) {
            Toast.makeText(ctx, "Picture-in-Picture tidak tersedia pada perangkat ini.", Toast.LENGTH_LONG).show()
            return
        }
        val view = activeWebViewOrNull() ?: return
        val tabId = activeTabId()
        if (activeTab?.isStartPage != false) return
        val script = """
            (function(){
              const videos=[...document.querySelectorAll('video')].filter(v=>v.readyState>=2 && v.videoWidth>0);
              videos.sort((a,b)=>b.videoWidth*b.videoHeight-a.videoWidth*a.videoHeight);
              const v=videos[0]; if(!v)return {status:'no-video'};
              if(v.disablePictureInPicture)return {status:'denied'};
              v.setAttribute('data-mjr-native-pip','1');
              const style=document.createElement('style'); style.id='mjr-native-pip-style';
              style.textContent='html,body{background:#000!important;overflow:hidden!important}body *{visibility:hidden!important}video[data-mjr-native-pip]{visibility:visible!important;position:fixed!important;inset:0!important;width:100vw!important;height:100vh!important;max-width:none!important;max-height:none!important;object-fit:contain!important;z-index:2147483647!important}';
              document.documentElement.appendChild(style);
              return {status:'ok',width:v.videoWidth,height:v.videoHeight};
            })()
        """.trimIndent()
        view.evaluateJavascript(script) { raw ->
            if (activeTabId() != tabId || activeWebViewOrNull() !== view) {
                view.evaluateJavascript(pipRestore, null); return@evaluateJavascript
            }
            val result = runCatching { org.json.JSONObject(raw) }.getOrNull()
            if (result?.optString("status") != "ok") {
                Toast.makeText(ctx, if (result?.optString("status") == "denied") "Situs melarang PiP." else "Video frame utama tidak ditemukan.", Toast.LENGTH_SHORT).show()
                return@evaluateJavascript
            }
            pipView = view
            val width = result.optInt("width", 16).coerceAtLeast(1)
            val height = result.optInt("height", 9).coerceAtLeast(1)
            if (!act.enterBrowserPip(width, height)) setPipChrome(false)
        }
    }

    fun setPipChrome(enabled: Boolean) {
        val root = _binding?.root as? ViewGroup ?: return
        if (enabled) {
            if (pipVisibility.isNotEmpty()) return
            for (i in 0 until root.childCount) {
                val child = root.getChildAt(i)
                if (child === binding.refreshLayout) continue
                pipVisibility[child] = child.visibility; child.visibility = View.GONE
            }
        } else {
            for ((child, visibility) in pipVisibility) child.visibility = visibility
            pipVisibility.clear()
            pipView?.evaluateJavascript(pipRestore, null); pipView = null
        }
    }

    private fun deleteCurrentSiteData() {
        val ctx = requireContext()
        val url = currentUrl
        val tabId = activeTabId()
        val host = runCatching { java.net.URI(url).host }.getOrNull()
        if (!isHttpUrl(url) || host.isNullOrBlank() || activeTab?.isStartPage != false) {
            Toast.makeText(ctx, "Buka halaman web terlebih dahulu.", Toast.LENGTH_SHORT).show()
            return
        }
        if (!androidx.webkit.WebViewFeature.isFeatureSupported(androidx.webkit.WebViewFeature.DELETE_BROWSING_DATA)) {
            Toast.makeText(ctx, "WebView ini belum mendukung hapus data per situs. Perbarui Android System WebView.", Toast.LENGTH_LONG).show()
            return
        }
        AlertDialog.Builder(ctx)
            .setTitle("Hapus data situs ini?")
            .setMessage("Hapus cookie, cache dan penyimpanan situs $host beserta subdomain terkait? Kamu akan keluar dari akun situs tersebut.")
            .setNegativeButton("Batal", null)
            .setPositiveButton("Hapus") { _, _ ->
                // Pastikan situs yang dikonfirmasi masih menjadi halaman aktif.
                if (activeTabId() != tabId || currentUrl != url) return@setPositiveButton
                try {
                    androidx.webkit.WebStorageCompat.deleteBrowsingDataForSite(
                        (if (isPrivateActive()) androidx.webkit.WebViewCompat.getProfile(activeWebView).webStorage
                            else android.webkit.WebStorage.getInstance()), host, Runnable {
                            Toast.makeText(ctx, "Pembersihan data situs selesai.", Toast.LENGTH_SHORT).show()
                            if (activeTabId() == tabId && currentUrl == url) reloadActiveTab()
                        })
                } catch (e: Exception) {
                    Toast.makeText(ctx, "Gagal menghapus data situs: ${e.message}", Toast.LENGTH_LONG).show()
                }
            }
            .show()
    }

    /** Dialog menu grid berpaging. */
    private fun showPagedMenu() {
        val ctx = requireContext()
        val pages = MenuPager.pages(buildBrowserMenuItems())
        if (pages.isEmpty()) return
        var page = 0
        var dialog: AlertDialog? = null
        val box = LinearLayout(ctx).apply {
            orientation = LinearLayout.VERTICAL
            setPadding(24, 24, 24, 24)
        }
        val grid = android.widget.GridLayout(ctx).apply {
            columnCount = MenuPager.COLUMNS
            // Lebar penuh dialog: tile berbobot (width 0 + 1f) butuh ruang
            // berlebih untuk dibagi; WRAP_CONTENT akan menyusutkan kolom.
            layoutParams = LinearLayout.LayoutParams(
                LinearLayout.LayoutParams.MATCH_PARENT,
                LinearLayout.LayoutParams.WRAP_CONTENT
            )
        }
        val dots = TextView(ctx).apply {
            gravity = android.view.Gravity.CENTER
            layoutParams = LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f)
        }
        val prevBtn = Button(ctx).apply { text = "‹" }
        val nextBtn = Button(ctx).apply { text = "›" }
        fun render() {
            grid.removeAllViews()
            grid.rowCount = MenuPager.ROWS
            for (item in pages[page]) {
                val tile = LinearLayout(ctx).apply {
                    orientation = LinearLayout.VERTICAL
                    gravity = android.view.Gravity.CENTER_HORIZONTAL
                    isClickable = true
                    setBackgroundResource(android.R.drawable.list_selector_background)
                    setPadding(8, 16, 8, 16)
                    layoutParams = android.widget.GridLayout.LayoutParams().apply {
                        width = 0
                        columnSpec = android.widget.GridLayout.spec(
                            android.widget.GridLayout.UNDEFINED, 1f
                        )
                    }
                }
                tile.addView(TextView(ctx).apply {
                    text = item.icon
                    textSize = 22f
                    gravity = android.view.Gravity.CENTER
                })
                tile.addView(TextView(ctx).apply {
                    text = item.label
                    textSize = 12f
                    gravity = android.view.Gravity.CENTER
                    maxLines = 2
                    ellipsize = android.text.TextUtils.TruncateAt.END
                })
                tile.setOnClickListener { dialog?.dismiss(); item.action() }
                grid.addView(tile)
            }
            dots.text = MenuPager.dots(page, pages.size)
            prevBtn.isEnabled = page > 0
            nextBtn.isEnabled = page < pages.size - 1
        }
        prevBtn.setOnClickListener { if (page > 0) { page--; render() } }
        nextBtn.setOnClickListener { if (page < pages.size - 1) { page++; render() } }
        render()
        box.addView(grid)
        val navRow = LinearLayout(ctx).apply {
            orientation = LinearLayout.HORIZONTAL
            setPadding(0, 16, 0, 0)
        }
        navRow.addView(prevBtn)
        navRow.addView(dots)
        navRow.addView(nextBtn)
        box.addView(navRow)
        dialog = AlertDialog.Builder(ctx)
            .setTitle("Menu")
            .setView(box)
            .setNegativeButton("Tutup", null)
            .create()
        dialog.show()
    }

    // --- Grup tab (v0.6.0, port iOS) ---

    private fun loadTabGroups(): List<TabGroup> {
        val settings = MjrSettings(requireContext())
        return try {
            val arr = org.json.JSONArray(settings.tabGroupsJson)
            (0 until arr.length()).map { i ->
                val o = arr.getJSONObject(i)
                TabGroup(o.optString("id"), o.optString("name", "Grup"), o.optString("color", "#0078D4"))
            }
        } catch (_: Exception) {
            emptyList()
        }
    }

    private fun saveTabGroups(groups: List<TabGroup>) {
        val arr = org.json.JSONArray()
        for (g in groups) {
            arr.put(org.json.JSONObject().apply {
                put("id", g.id); put("name", g.name); put("color", g.color)
            })
        }
        MjrSettings(requireContext()).tabGroupsJson = arr.toString()
    }

    private fun showMoveToGroupDialog(tab: BrowserTab) {
        val groups = loadTabGroups()
        if (groups.isEmpty()) {
            showNewGroupDialog(tab)
            return
        }
        val names = mutableListOf("Tanpa grup")
        names.addAll(groups.map { it.name })
        AlertDialog.Builder(requireContext())
            .setTitle("Pindah tab ke grup")
            .setItems(names.toTypedArray()) { _, which ->
                tab.groupId = if (which == 0) null else groups[which - 1].id
                persistTabs()
            }
            .show()
    }

    private fun showNewGroupDialog(tab: BrowserTab? = null) {
        val ctx = requireContext()
        val groups = loadTabGroups()
        val input = android.widget.EditText(ctx).apply {
            hint = "Nama grup"
            setText("Grup ${groups.size + 1}")
        }
        AlertDialog.Builder(ctx)
            .setTitle("Grup tab baru")
            .setView(input)
            .setPositiveButton("Buat") { _, _ ->
                val color = TabGroupColors.PALETTE[groups.size % TabGroupColors.PALETTE.size]
                val g = TabGroup(name = input.text.toString().trim().ifEmpty { "Grup" }, color = color)
                saveTabGroups(groups + g)
                if (tab != null) tab.groupId = g.id
            }
            .setNegativeButton("Batal", null)
            .show()
    }

    private fun showManageGroupsDialog() {
        val ctx = requireContext()
        val groups = loadTabGroups().toMutableList()
        val names = groups.map { it.name }.toTypedArray()
        AlertDialog.Builder(ctx)
            .setTitle("Kelola grup — ketuk untuk hapus")
            .setItems(names) { _, which ->
                val removed = groups.removeAt(which)
                saveTabGroups(groups)
                for (t in tabs) if (t.groupId == removed.id) t.groupId = null
                persistTabs()
            }
            .setNegativeButton("Tutup", null)
            .show()
    }

    // --- Mode baca (v0.6.0, port iOS) ---

    private fun showReaderMode() {
        val url = currentUrl
        if (url.isEmpty() || !url.startsWith("http")) {
            binding.addressBar.hint = "Buka dulu halaman web untuk mode baca."
            return
        }
        val ctx = requireContext()
        val script = try {
            ctx.assets.open(ReaderMode.SCRIPT_FILE).bufferedReader().use { it.readText() }
        } catch (_: Exception) {
            binding.addressBar.hint = "Skrip mode baca tidak ditemukan."
            return
        }
        evalAsync(script) { raw ->
            if (!isAdded) return@evalAsync
            // evaluateJavascript membungkus string hasil dalam kutip JSON.
            val json = try {
                org.json.JSONTokener(raw ?: "").nextValue() as? String
            } catch (_: Exception) {
                null
            }
            val article = ReaderMode.parseResult(json)
            if (article == null) {
                binding.addressBar.hint = "Tidak ada artikel yang bisa diekstrak dari halaman ini."
                return@evalAsync
            }
            val scroll = android.widget.ScrollView(ctx)
            val box = LinearLayout(ctx).apply {
                orientation = LinearLayout.VERTICAL
                setPadding(48, 24, 48, 24)
            }
            box.addView(TextView(ctx).apply {
                text = article.title
                textSize = 20f
                setTypeface(typeface, android.graphics.Typeface.BOLD)
            })
            box.addView(TextView(ctx).apply {
                text = "${article.wordCount} kata"
                setTextColor(0xFF888888.toInt())
                setPadding(0, 8, 0, 16)
            })
            box.addView(TextView(ctx).apply {
                text = article.text
                textSize = 15f
            })
            scroll.addView(box)
            AlertDialog.Builder(ctx)
                .setView(scroll)
                .setPositiveButton("Tutup", null)
                .show()
        }
    }

    // --- Terjemah halaman in-place (Batch F v0.7.0, port iOS v1.2.0) ---

    private val translateExecutor = Executors.newSingleThreadExecutor()

    private fun translatePage() {
        val url = currentUrl
        if (url.isEmpty() || !url.startsWith("http")) {
            binding.addressBar.hint = "Buka dulu halaman web untuk diterjemahkan."
            return
        }
        val ctx = requireContext()
        val settings = MjrSettings(ctx)
        val box = LinearLayout(ctx).apply {
            orientation = LinearLayout.VERTICAL
            setPadding(48, 32, 48, 32)
        }
        val info = TextView(ctx).apply {
            text = "Terjemahkan halaman ini (in-place — teks asli tersimpan di halaman, tanpa reload)."
        }
        val spinner = Spinner(ctx)
        val names = PageTranslate.languages.map { "${it.name} (${it.code})" }
        spinner.adapter = ArrayAdapter(ctx, android.R.layout.simple_spinner_dropdown_item, names)
        val currentIdx = PageTranslate.languages
            .indexOfFirst { it.code == settings.translateTargetLang }.coerceAtLeast(0)
        spinner.setSelection(currentIdx)
        val status = TextView(ctx)
        box.addView(info)
        box.addView(spinner)
        box.addView(status)
        val dialog = AlertDialog.Builder(ctx).setView(box)
            .setTitle("Terjemahkan halaman")
            .setPositiveButton("Terjemahkan") { _, _ -> }
            .setNeutralButton("Tampilkan asli") { _, _ -> }
            .setNegativeButton("Tutup", null)
            .create()
        dialog.show()
        dialog.getButton(AlertDialog.BUTTON_POSITIVE).setOnClickListener {
            val lang = PageTranslate.languages[spinner.selectedItemPosition]
            status.text = "Menerjemahkan…"
            translateExecutor.execute {
                val msg = translateActiveTab(lang.code)
                activity?.runOnUiThread { status.text = msg }
            }
        }
        dialog.getButton(AlertDialog.BUTTON_NEUTRAL).setOnClickListener {
            status.text = "Mengembalikan teks asli…"
            translateExecutor.execute {
                val msg = restoreActiveTab()
                activity?.runOnUiThread { status.text = msg }
            }
        }
    }

    /** Terjemahkan tab aktif in-place; kembalikan pesan status untuk dialog. */
    private fun translateActiveTab(target: String): String {
        return try {
            val json = evalPageJs("JSON.stringify(" + PageTranslate.COLLECT_SCRIPT + ")")
            if (json.isEmpty() || json == "[]")
                return "Tidak ada teks yang bisa diterjemahkan di halaman ini."
            // F1: terjemah lewat proxy pengaturan yang sama (dibaca segar).
            val proxySettings = MjrSettings(requireContext()).let {
                ProxySettings(it.proxyEnabled, it.proxyHost, it.proxyPort, it.proxyType)
            }
            val translated = PageTranslate.translateCollectedViaProxy(json, target, proxySettings)
            val applied = evalPageJs(PageTranslate.applyScript(translated)).toIntOrNull() ?: 0
            if (applied <= 0) return "Halaman berubah saat menerjemahkan, coba lagi."
            val lang = PageTranslate.languages.firstOrNull { it.code == target }
            MjrSettings(requireContext()).translateTargetLang = target
            "Diterjemahkan ke ${lang?.name ?: target} ($applied teks)."
        } catch (e: PageTranslate.TranslateException) {
            e.message ?: "Gagal menerjemahkan."
        } catch (e: Exception) {
            "Gagal: ${e.message}"
        }
    }

    /** Kembalikan teks asli tab aktif (tanpa reload). */
    private fun restoreActiveTab(): String {
        return try {
            val r = evalPageJs(PageTranslate.RESTORE_SCRIPT)
            if (r.trim() == "true") "Teks asli ditampilkan kembali."
            else "Halaman berubah saat menerjemahkan, coba lagi."
        } catch (e: Exception) {
            "Gagal: ${e.message}"
        }
    }

    // --- Pengaturan per situs (v0.6.0, port iOS) ---

    private fun loadSiteSettings(): Map<String, SiteSetting> {
        return try {
            val obj = org.json.JSONObject(MjrSettings(requireContext()).siteSettingsJson)
            val out = mutableMapOf<String, SiteSetting>()
            val keys = obj.keys()
            while (keys.hasNext()) {
                val host = keys.next()
                val s = obj.getJSONObject(host)
                out[host] = SiteSetting(
                    userAgent = SiteUserAgent.valueOf(s.optString("ua", "DEFAULT")),
                    customUserAgent = s.optString("customUa", ""),
                    imagesEnabled = s.optBoolean("images", true),
                    javaScriptEnabled = s.optBoolean("js", true)
                )
            }
            out
        } catch (_: Exception) {
            emptyMap()
        }
    }

    private fun saveSiteSettings(map: Map<String, SiteSetting>) {
        val obj = org.json.JSONObject()
        for ((host, s) in map) {
            obj.put(host, org.json.JSONObject().apply {
                put("ua", s.userAgent.name)
                put("customUa", s.customUserAgent)
                put("images", s.imagesEnabled)
                put("js", s.javaScriptEnabled)
            })
        }
        MjrSettings(requireContext()).siteSettingsJson = obj.toString()
    }

    private fun applySiteSettingsFor(url: String) {
        val host = SiteSettingsStore.hostOf(url) ?: return
        val setting = SiteSettingsStore.getForHost(loadSiteSettings(), host)
        val webView = activeWebViewOrNull() ?: return
        val defaultUa = android.webkit.WebSettings.getDefaultUserAgent(requireContext())
        // Port iOS v1.3.48: GitHub selalu mobile, kalahkan mode desktop per situs.
        val ua = if (host == "github.com" || host.endsWith(".github.com")) DEFAULT_MOBILE_UA
            else setting.effectiveUserAgent(defaultUa, DEFAULT_MOBILE_UA, DEFAULT_DESKTOP_UA)
        webView.settings.userAgentString = ua ?: defaultUa
        webView.settings.loadsImagesAutomatically = setting.imagesEnabled
        webView.settings.javaScriptEnabled = setting.javaScriptEnabled
        // Ronde 2 F6c: mode Desktop juga mengubah viewport WebView
        // (lebar + overview); mode lain mengembalikan bawaan WebView.
        // Halaman yang sedang tampil perlu muat ulang agar viewport
        // baru berlaku — dialog pengaturan sudah memuat ulang.
        val viewport = DesktopViewportPolicy.viewportFor(setting.userAgent)
        webView.settings.useWideViewPort = viewport.useWideViewPort
        webView.settings.loadWithOverviewMode = viewport.loadWithOverviewMode
    }

    private fun showSiteSettings() {
        val ctx = requireContext()
        val url = currentUrl
        val host = SiteSettingsStore.hostOf(url)
        if (host.isNullOrBlank()) {
            binding.addressBar.hint = "Buka dulu halaman web untuk mengatur situs ini."
            return
        }
        val map = loadSiteSettings().toMutableMap()
        val setting = SiteSettingsStore.getForHost(map, host)
        val box = LinearLayout(ctx).apply {
            orientation = LinearLayout.VERTICAL
            setPadding(48, 24, 48, 24)
        }
        val uaLabels = arrayOf("Bawaan browser", "Mobile", "Desktop", "Kustom")
        val uaSpinner = android.widget.Spinner(ctx).apply {
            adapter = android.widget.ArrayAdapter(ctx, android.R.layout.simple_spinner_dropdown_item, uaLabels)
            setSelection(when (setting.userAgent) {
                SiteUserAgent.MOBILE -> 1
                SiteUserAgent.DESKTOP -> 2
                SiteUserAgent.CUSTOM -> 3
                else -> 0
            })
        }
        box.addView(uaSpinner)
        val customInput = android.widget.EditText(ctx).apply {
            hint = "User-Agent kustom"
            setText(setting.customUserAgent)
        }
        box.addView(customInput)
        val imgCheck = android.widget.CheckBox(ctx).apply {
            text = "Muat gambar"
            isChecked = setting.imagesEnabled
        }
        box.addView(imgCheck)
        val jsCheck = android.widget.CheckBox(ctx).apply {
            text = "Aktifkan JavaScript"
            isChecked = setting.javaScriptEnabled
        }
        box.addView(jsCheck)
        // v0.7.0: zoom per situs (port iOS adjustZoom) — diterapkan langsung tanpa muat ulang.
        val zoomRow = LinearLayout(ctx).apply {
            orientation = LinearLayout.HORIZONTAL
            setPadding(0, 16, 0, 0)
        }
        val zoomLabel = TextView(ctx).apply { setPadding(16, 0, 16, 0) }
        fun refreshZoomLabel() {
            val scale = SiteZoom.zoomScaleFor(host, SiteZoom.mapFromJson(MjrSettings(requireContext()).siteZoomJson))
            zoomLabel.text = "${(scale * 100).toInt()}%"
        }
        fun setZoom(scale: Double) {
            val s = MjrSettings(requireContext())
            val map = SiteZoom.mapFromJson(s.siteZoomJson)
            val clean = SiteZoom.cleanHost(host)
            if (scale == 1.0) map.remove(clean) else map[clean] = scale
            s.siteZoomJson = SiteZoom.mapToJson(map)
            refreshZoomLabel()
            applyZoomFor(url)
        }
        zoomRow.addView(Button(ctx).apply {
            text = "−"
            setOnClickListener {
                val cur = SiteZoom.zoomScaleFor(host, SiteZoom.mapFromJson(MjrSettings(requireContext()).siteZoomJson))
                setZoom(SiteZoom.adjust(cur, -SiteZoom.STEP))
            }
        })
        zoomRow.addView(zoomLabel)
        zoomRow.addView(Button(ctx).apply {
            text = "+"
            setOnClickListener {
                val cur = SiteZoom.zoomScaleFor(host, SiteZoom.mapFromJson(MjrSettings(requireContext()).siteZoomJson))
                setZoom(SiteZoom.adjust(cur, SiteZoom.STEP))
            }
        })
        zoomRow.addView(Button(ctx).apply {
            text = "Reset 100%"
            setOnClickListener { setZoom(1.0) }
        })
        refreshZoomLabel()
        box.addView(zoomRow)
        AlertDialog.Builder(ctx)
            .setTitle("Pengaturan situs — $host")
            .setView(box)
            .setPositiveButton("Simpan & muat ulang") { _, _ ->
                setting.userAgent = when (uaSpinner.selectedItemPosition) {
                    1 -> SiteUserAgent.MOBILE
                    2 -> SiteUserAgent.DESKTOP
                    3 -> SiteUserAgent.CUSTOM
                    else -> SiteUserAgent.DEFAULT
                }
                setting.customUserAgent = customInput.text.toString().trim()
                setting.imagesEnabled = imgCheck.isChecked
                setting.javaScriptEnabled = jsCheck.isChecked
                map[host] = setting
                saveSiteSettings(map)
                applySiteSettingsFor(url)
                activeWebView.reload()
            }
            .setNeutralButton("Reset") { _, _ ->
                map.remove(host)
                saveSiteSettings(map)
                applySiteSettingsFor(url)
                activeWebView.reload()
            }
            .setNegativeButton("Batal", null)
            .show()
    }

    // --- Cari di halaman (v0.6.0, port iOS) ---

    private fun showFindBar() {
        binding.findBar.visibility = View.VISIBLE
        binding.findInput.requestFocus()
        binding.findInput.selectAll()
    }

    private fun hideFindBar() {
        binding.findBar.visibility = View.GONE
        findText = ""
        activeWebView.clearMatches()
    }

    private fun findNext() {
        if (findText.isEmpty()) return
        activeWebView.findNext(true)
    }

    private fun findPrev() {
        if (findText.isEmpty()) return
        activeWebView.findNext(false)
    }

    /** Muat URL dari luar (mis. hasil pindaian QR). */
    fun loadUrl(url: String) {
        var u = url.trim()
        if (u.isEmpty()) return
        if (!u.startsWith("http://") && !u.startsWith("https://")) u = "https://$u"
        // Ronde 2 F6a: entri navigasi juga lewat kebijakan HTTPS-Only
        // yang sama dengan shouldOverrideUrlLoading.
        try {
            val s = MjrSettings(requireContext())
            u = HttpsOnlyPolicy.upgradeUrl(
                u, s.httpsOnlyEnabled,
                HttpsOnlyPolicy.parseExceptions(s.httpsOnlyExceptionsJson)
            ) ?: u
        } catch (_: Exception) { }
        activeTab?.let { it.isStartPage = false; it.url = u }
        showStartPage(false)
        activeWebViewOrNull()?.loadUrl(u)
    }

    /**
     * Muat ulang tab aktif (Batch B: dipanggil setelah proxy WebView
     * berubah, karena override proxy hanya berlaku untuk koneksi yang
     * dibuka setelah perubahan diterapkan).
     */
    fun reloadActiveTab() {
        activeWebViewOrNull()?.reload()
    }

    // --- Sheet error halaman (port iOS 1.2.84, F2) + proxy live ---

    /**
     * Terapkan pengaturan proxy tersimpan ke WebView secara live
     * (pola iOS `updateUIView` di 1.2.84, yang mengisi
     * `proxyConfigurations` tiap view diperbarui untuk semua tab
     * termasuk incognito). Di Android, `ProxyController` bersifat
     * proses-wide dan WebView-nya SATU untuk semua tab (tab disimpan
     * lewat saveState/restoreState, incognito hanya flag cache di tab
     * yang sama) — jadi satu pemanggilan ini sudah menjangkau semua
     * tab termasuk incognito, tanpa store per tab seperti iOS dan
     * tanpa mengubah perilaku tab lain: tidak ada reload, tidak ada
     * perubahan cacheMode, tidak ada pembersihan cache. Pemanggilan
     * ulang dengan pengaturan yang sama bersifat idempotent; yang
     * berubah hanya berlaku untuk koneksi yang dibuka sesudahnya
     * (batas yang sama seperti Batch B). Dipanggil dari onResume,
     * onHiddenChanged (shell hide/show MainActivity tidak memicu
     * onResume), dan pindah tab — jadi pengaturan yang disimpan lewat
     * Tools → Proxy & DNS, lewat restore backup, atau jalur lain
     * menjangkau tab yang sedang terbuka tanpa membuat ulang WebView.
     * Jalur simpan ToolsFragment sendiri tetap menerapkan + me-reload
     * tab aktif seperti sebelumnya; fungsi ini tidak menggantikannya.
     */
    fun applyProxyLive() {
        if (!isAdded) return
        runCatching { WebViewProxy.apply(requireContext()) }
    }

    override fun onResume() {
        super.onResume()
        applyProxyLive()
    }

    override fun onHiddenChanged(hidden: Boolean) {
        super.onHiddenChanged(hidden)
        if (hidden) dismissPageErrorSheet() else applyProxyLive()
    }

    /** Hanya URL http/https yang boleh memicu sheet error halaman. */
    private fun isHttpUrl(url: String): Boolean {
        val lower = url.trim().lowercase()
        return lower.startsWith("http://") || lower.startsWith("https://")
    }

    /** Tutup sheet error halaman (kalau ada) + hapus kuncinya. */
    private fun dismissPageErrorSheet() {
        pageErrorKey = null
        val sheet = pageErrorSheet
        pageErrorSheet = null
        runCatching { sheet?.dismiss() }
    }

    /**
     * Bottom sheet error halaman (pola iOS `loadErrorSheet` 1.2.84):
     * grabber, ikon peringatan, judul generik, pesan per status/
     * kategori, alamat + kode error, tombol Muat Ulang (lebar penuh),
     * Salin alamat, Tutup. Sheet HANYA overlay: WebView di belakangnya
     * tidak diganti/diblokir — halaman server (termasuk form login
     * 401) tetap di belakang sheet, dan Tutup = lihat halaman asli
     * (state error dihapus supaya sheet tidak muncul lagi untuk muat
     * yang sama; muat berikutnya tetap bisa memunculkannya lagi).
     * Gagal menampilkan sheet (mis. activity sedang selesai) tidak
     * boleh mengganggu halaman: ditangkap diam-diam.
     */
    private fun showPageErrorSheet(url: String, code: Int, message: String, isHttpError: Boolean) {
        if (!isAdded || activity?.isFinishing == true) return
        val key = "$url|${if (isHttpError) "http" else "load"}|$code"
        if (pageErrorKey == key && pageErrorSheet?.isShowing == true) return
        val ctx = try { requireContext() } catch (_: Exception) { return }
        val density = ctx.resources.displayMetrics.density
        fun dp(v: Int): Int = (v * density).toInt()
        dismissPageErrorSheet()
        pageErrorKey = key
        val box = LinearLayout(ctx).apply {
            orientation = LinearLayout.VERTICAL
            setPadding(dp(20), dp(12), dp(20), dp(20))
        }
        // Grabber (ala iOS Capsule 36x5).
        val grabber = View(ctx).apply {
            background = android.graphics.drawable.GradientDrawable().apply {
                shape = android.graphics.drawable.GradientDrawable.RECTANGLE
                setColor(0xFF9E9E9E.toInt())
                cornerRadius = dp(3).toFloat()
            }
            layoutParams = LinearLayout.LayoutParams(dp(36), dp(5)).apply {
                gravity = android.view.Gravity.CENTER_HORIZONTAL
                bottomMargin = dp(14)
            }
        }
        box.addView(grabber)
        box.addView(TextView(ctx).apply {
            text = "⚠"
            textSize = 28f
            gravity = android.view.Gravity.CENTER
            setTextColor(0xFFFF8C00.toInt())
            layoutParams = LinearLayout.LayoutParams(
                LinearLayout.LayoutParams.MATCH_PARENT,
                LinearLayout.LayoutParams.WRAP_CONTENT
            ).apply { bottomMargin = dp(8) }
        })
        box.addView(TextView(ctx).apply {
            text = PageLoadError.BANNER_TITLE
            textSize = 17f
            gravity = android.view.Gravity.CENTER
            setTypeface(typeface, android.graphics.Typeface.BOLD)
            layoutParams = LinearLayout.LayoutParams(
                LinearLayout.LayoutParams.MATCH_PARENT,
                LinearLayout.LayoutParams.WRAP_CONTENT
            ).apply { bottomMargin = dp(8) }
        })
        box.addView(TextView(ctx).apply {
            text = message
            textSize = 15f
            gravity = android.view.Gravity.CENTER
            setTextColor(0xFF757575.toInt())
            layoutParams = LinearLayout.LayoutParams(
                LinearLayout.LayoutParams.MATCH_PARENT,
                LinearLayout.LayoutParams.WRAP_CONTENT
            ).apply { bottomMargin = dp(16) }
        })
        // Alamat yang ditampilkan = host tanpa "www." (pola iOS
        // bareHost); yang disalin = URL penuh.
        val displayAddress = try {
            PageLoadError.bareHost(android.net.Uri.parse(url).host) ?: url
        } catch (_: Exception) {
            url
        }
        fun infoRow(label: String, value: String) {
            val row = LinearLayout(ctx).apply {
                orientation = LinearLayout.HORIZONTAL
                layoutParams = LinearLayout.LayoutParams(
                    LinearLayout.LayoutParams.MATCH_PARENT,
                    LinearLayout.LayoutParams.WRAP_CONTENT
                ).apply { setPadding(0, dp(8), 0, dp(8)) }
            }
            row.addView(TextView(ctx).apply {
                text = label
                setTextColor(0xFF757575.toInt())
            })
            row.addView(View(ctx).apply {
                layoutParams = LinearLayout.LayoutParams(0, 1, 1f)
            })
            row.addView(TextView(ctx).apply {
                text = value
                maxLines = 1
                ellipsize = android.text.TextUtils.TruncateAt.MIDDLE
            })
            box.addView(row)
        }
        infoRow(PageLoadError.ADDRESS_LABEL, displayAddress)
        box.addView(View(ctx).apply {
            setBackgroundColor(0xFFBDBDBD.toInt())
            layoutParams = LinearLayout.LayoutParams(
                LinearLayout.LayoutParams.MATCH_PARENT, dp(1)
            )
        })
        infoRow(PageLoadError.ERROR_CODE_LABEL, code.toString())
        box.addView(Button(ctx).apply {
            text = PageLoadError.RELOAD_LABEL
            layoutParams = LinearLayout.LayoutParams(
                LinearLayout.LayoutParams.MATCH_PARENT,
                LinearLayout.LayoutParams.WRAP_CONTENT
            ).apply { topMargin = dp(16) }
            setOnClickListener {
                dismissPageErrorSheet()
                activeWebViewOrNull()?.reload()
            }
        })
        val buttonRow = LinearLayout(ctx).apply {
            orientation = LinearLayout.HORIZONTAL
            layoutParams = LinearLayout.LayoutParams(
                LinearLayout.LayoutParams.MATCH_PARENT,
                LinearLayout.LayoutParams.WRAP_CONTENT
            ).apply { topMargin = dp(12) }
        }
        buttonRow.addView(Button(ctx).apply {
            text = PageLoadError.COPY_ADDRESS_LABEL
            layoutParams = LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f)
                .apply { marginEnd = dp(6) }
            setOnClickListener {
                val clipboard = ctx.getSystemService(Context.CLIPBOARD_SERVICE)
                    as android.content.ClipboardManager
                clipboard.setPrimaryClip(android.content.ClipData.newPlainText("URL", url))
                Toast.makeText(ctx, "URL disalin.", Toast.LENGTH_SHORT).show()
            }
        })
        buttonRow.addView(Button(ctx).apply {
            text = PageLoadError.DISMISS_LABEL
            layoutParams = LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f)
                .apply { marginStart = dp(6) }
            setOnClickListener { dismissPageErrorSheet() }
        })
        box.addView(buttonRow)
        val scroll = android.widget.ScrollView(ctx).apply { addView(box) }
        val dialog = BottomSheetDialog(ctx)
        dialog.setContentView(scroll)
        dialog.setOnDismissListener {
            if (pageErrorSheet === dialog) pageErrorSheet = null
            pageErrorKey = null
        }
        pageErrorSheet = dialog
        runCatching { dialog.show() }
    }

    /** Evaluasi JS dengan nilai balik (WebView evaluateJavascript).
     * Hasil string dibungkus tanda kutip JSON oleh WebView — dibuka
     * dengan JSONObject.quote-unwrap di pemanggil bila perlu. */
    fun evalAsync(js: String, onResult: (String?) -> Unit) {
        activeWebViewOrNull()?.evaluateJavascript(js, onResult)
    }

    /** Isi otomatis kata sandi untuk host halaman saat ini. */
    private fun autofillForCurrentHost() {
        val url = currentUrl
        val uri = try { android.net.Uri.parse(url) } catch (_: Exception) { null }
        val host = uri?.host ?: ""
        if (host.isEmpty()) {
            binding.addressBar.hint = "Tidak ada halaman yang dibuka."
            return
        }
        // v0.8.7 (audit keamanan): jangan isi kata sandi ke halaman
        // HTTP (pengecualian loopback) — pola sama seperti desktop.
        val scheme = uri?.scheme?.lowercase() ?: ""
        val loopback = host == "localhost" || host == "127.0.0.1" || host == "::1"
        if (scheme != "https" && !(scheme == "http" && loopback)) {
            binding.addressBar.hint = "Kata sandi hanya diisi di halaman HTTPS."
            return
        }
        val entries = PasswordStore.forHost(host)
        if (entries.isEmpty()) {
            binding.addressBar.hint = "Tidak ada kata sandi tersimpan untuk $host."
            return
        }
        activeWebViewOrNull()?.evaluateJavascript(AutofillScript.build(entries[0]), null)
        binding.addressBar.hint = "Kata sandi diisi untuk " + entries[0].site + "."
    }

    private fun navigate() {
        val text = binding.addressBar.text.toString().trim()
        if (text.isEmpty()) return
        val settings = MjrSettings(requireContext())
        var url = SearchEngine.resolveAddressInput(text, settings.searchEngine) ?: return
        // Ronde 2 F6a: entri navigasi dari address bar juga lewat
        // kebijakan HTTPS-Only yang sama.
        url = HttpsOnlyPolicy.upgradeUrl(
            url, settings.httpsOnlyEnabled,
            HttpsOnlyPolicy.parseExceptions(settings.httpsOnlyExceptionsJson)
        ) ?: url
        activeTab?.let { it.isStartPage = false }
        showStartPage(false)
        activeWebView.loadUrl(url)
    }

    // --- Halaman awal / favorit / daftar bacaan / cetak / zoom (v0.7.0, port iOS) ---

    /** Terapkan zoom per situs + perbaikan viewport pinch-zoom (port iOS applyZoom). */
    private fun applyZoomFor(url: String) {
        val host = SiteSettingsStore.hostOf(url) ?: return
        val settings = MjrSettings(requireContext())
        val map = SiteZoom.mapFromJson(settings.siteZoomJson)
        val scale = SiteZoom.zoomScaleFor(host, map)
        activeWebView.evaluateJavascript(SiteZoom.applyZoomScript(scale), null)
        try {
            activeWebView.evaluateJavascript(SiteZoom.pinchZoomScript(requireContext()), null)
        } catch (_: Exception) {
            // pinch-zoom.js tidak ikut ter-copy: zoom tetap jalan.
        }
    }

    private fun loadBookmarks(): MutableList<Bookmark> {
        return try {
            val arr = org.json.JSONArray(MjrSettings(requireContext()).bookmarksJson)
            (0 until arr.length()).map { i ->
                val o = arr.getJSONObject(i)
                Bookmark(o.optString("id"), o.optString("title", ""), o.optString("url", ""))
            }.toMutableList()
        } catch (_: Exception) {
            mutableListOf()
        }
    }

    private fun saveBookmarks(marks: List<Bookmark>) {
        val arr = org.json.JSONArray()
        for (m in marks) {
            arr.put(org.json.JSONObject().apply {
                put("id", m.id); put("title", m.title); put("url", m.url)
            })
        }
        MjrSettings(requireContext()).bookmarksJson = arr.toString()
    }

    private fun addBookmark() {
        val tab = activeTab
        val url = tab?.url
        if (url.isNullOrBlank() || tab.isStartPage) {
            binding.addressBar.hint = "Buka dulu halaman web untuk disimpan ke favorit."
            return
        }
        val marks = loadBookmarks()
        if (marks.any { it.url == url }) {
            binding.addressBar.hint = "Sudah ada di favorit."
            return
        }
        marks.add(Bookmark(UUID.randomUUID().toString(), tab.title, url))
        saveBookmarks(marks)
        binding.addressBar.hint = "Ditambahkan ke favorit."
    }

    private fun showAddBookmarkDialog() {
        val ctx = requireContext()
        val box = LinearLayout(ctx).apply {
            orientation = LinearLayout.VERTICAL
            setPadding(48, 24, 48, 24)
        }
        val titleInput = android.widget.EditText(ctx).apply { hint = "Judul" }
        val urlInput = android.widget.EditText(ctx).apply {
            hint = "URL"
            setText(if (activeTab?.isStartPage == true) "" else (activeTab?.url ?: ""))
        }
        box.addView(titleInput)
        box.addView(urlInput)
        AlertDialog.Builder(ctx)
            .setTitle("Tambah favorit")
            .setView(box)
            .setPositiveButton("Simpan") { _, _ ->
                var url = urlInput.text.toString().trim()
                if (url.isEmpty()) return@setPositiveButton
                if (!url.startsWith("http", ignoreCase = true)) url = "https://$url"
                val marks = loadBookmarks()
                if (marks.any { it.url == url }) return@setPositiveButton
                marks.add(Bookmark(UUID.randomUUID().toString(), titleInput.text.toString().trim().ifEmpty { url }, url))
                saveBookmarks(marks)
                if (activeTab?.isStartPage == true) buildStartPage()
            }
            .setNegativeButton("Batal", null)
            .show()
    }

    private fun printPage() {
        val tab = activeTab
        val url = tab?.url
        if (url.isNullOrBlank() || tab.isStartPage) {
            binding.addressBar.hint = "Buka dulu halaman web untuk mencetak."
            return
        }
        val jobName = (tab.title.ifBlank { "Halaman" }) + " — MJR Browser"
        val printManager = requireContext().getSystemService(android.content.Context.PRINT_SERVICE)
            as android.print.PrintManager
        val adapter = activeWebView.createPrintDocumentAdapter(jobName)
        printManager.print(jobName, adapter, android.print.PrintAttributes.Builder().build())
    }

    /** Muat favicon via layanan Google s2 (port iOS FaviconView); gagal = globe. */
    private fun faviconView(host: String?, sizeDp: Int): View {
        val ctx = requireContext()
        val row = LinearLayout(ctx).apply {
            orientation = LinearLayout.HORIZONTAL
            gravity = android.view.Gravity.CENTER_VERTICAL
        }
        val globe = TextView(ctx).apply { text = "🌐"; textSize = 18f }
        row.addView(globe)
        if (host.isNullOrBlank()) return row
        val img = android.widget.ImageView(ctx).apply {
            layoutParams = LinearLayout.LayoutParams(
                (sizeDp * resources.displayMetrics.density).toInt(),
                (sizeDp * resources.displayMetrics.density).toInt()
            )
        }
        row.addView(img)
        Thread {
            try {
                // F1: favicon lewat proxy pengaturan yang sama, tanpa
                // fallback langsung — gagal (termasuk proxy tak
                // terjangkau) = globe tetap tampil, seperti sebelumnya.
                val favSettings = MjrSettings(ctx)
                val conn = MjrProxy.openConnection(
                    java.net.URL(StartPageData.faviconUrl(host)),
                    MjrProxy.resolve(favSettings.proxyEnabled, favSettings.proxyHost, favSettings.proxyPort, favSettings.proxyType)
                )
                conn.connectTimeout = 8000
                conn.readTimeout = 8000
                val bmp = android.graphics.BitmapFactory.decodeStream(conn.inputStream)
                conn.disconnect()
                if (bmp != null && isAdded) {
                    requireActivity().runOnUiThread { img.setImageBitmap(bmp) }
                }
            } catch (_: Exception) {
                // favicon gagal: globe tetap tampil.
            }
        }.start()
        return row
    }

    private fun sectionTitle(text: String): TextView {
        return TextView(requireContext()).apply {
            this.text = text
            textSize = 17f
            setTypeface(typeface, android.graphics.Typeface.BOLD)
            setPadding(0, 24, 0, 8)
        }
    }

    /** Bangun ulang isi halaman awal dari bookmark + riwayat + daftar bacaan. */
    private fun buildStartPage() {
        val ctx = requireContext()
        val content = binding.startPageContent
        content.removeAllViews()
        val settings = MjrSettings(ctx)
        val history = BrowserHistoryStore.load(ctx)
        val reading = ReadingListStore.load(ctx)

        val searchRow = LinearLayout(ctx).apply {
            orientation = LinearLayout.HORIZONTAL
            setPadding(0, 0, 0, 16)
        }
        val searchInput = android.widget.EditText(ctx).apply {
            hint = "Cari…"
            isSingleLine = true
            maxLines = 1
            layoutParams = LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f)
            setOnEditorActionListener { _, _, _ ->
                startPageSearch(text.toString())
                true
            }
        }
        searchRow.addView(searchInput)
        val engineSpinner = android.widget.Spinner(ctx).apply {
            adapter = android.widget.ArrayAdapter(ctx, android.R.layout.simple_spinner_dropdown_item, SearchEngine.ALL)
            setSelection(maxOf(0, SearchEngine.ALL.indexOf(settings.searchEngine)))
            onItemSelectedListener = object : android.widget.AdapterView.OnItemSelectedListener {
                override fun onItemSelected(parent: android.widget.AdapterView<*>?, view: View?, pos: Int, id: Long) {
                    val s = MjrSettings(ctx)
                    s.searchEngine = SearchEngine.ALL[pos]
                    searchInput.hint = "Cari…"
                }
                override fun onNothingSelected(parent: android.widget.AdapterView<*>?) {}
            }
        }
        searchRow.addView(engineSpinner)
        val voiceBtn = Button(ctx).apply {
            text = "🎙"
            setOnClickListener { onVoiceSearchButton(searchInput) }
        }
        searchRow.addView(voiceBtn)
        content.addView(searchRow)

        val sections = try {
            val arr = org.json.JSONArray(settings.startPageSectionsJson)
            (0 until arr.length()).map { i ->
                val o = arr.getJSONObject(i)
                StartPageSectionConfig(o.optString("id"), o.optBoolean("visible", true))
            }
        } catch (_: Exception) {
            StartPageSections.ORDER.map { StartPageSectionConfig(it, true) }
        }
        if (isPrivateActive()) {
            content.addView(TextView(ctx).apply { text = "Samaran · cookie dan storage terpisah sampai tab samaran terakhir ditutup." })
            return
        }
        val effectiveSections = sections.ifEmpty { StartPageSections.ORDER.map { StartPageSectionConfig(it, true) } }
        for (section in effectiveSections) {
            if (!section.visible) continue
            when (section.id) {
                "favorites" -> buildFavoritesSection(content, settings)
                "privacy" -> buildPrivacySection(content, settings, history)
                "reading" -> buildReadingSection(content, reading)
                "recent" -> buildHistorySection(content, "Terakhir Dikunjungi", StartPageData.recentItems(history)) { StartPageData.relativeDayString(it.date) }
                "frequent" -> {
                    val freq = StartPageData.frequentItems(history)
                    buildHistorySection(content, "Sering Dikunjungi", freq.map { it.first }) { e ->
                        "${freq.firstOrNull { it.first.id == e.id }?.second ?: 0} kunjungan"
                    }
                }
                "recommended" -> buildRecommendedSection(content)
            }
        }
        content.addView(TextView(ctx).apply {
            text = "Seksi halaman awal diatur di tab Tools → Pengaturan."
            setTextColor(0xFF888888.toInt())
            setPadding(0, 24, 0, 0)
        })
    }

    private fun startPageSearch(query: String) {
        val url = SearchEngine.resolveAddressInput(query, MjrSettings(requireContext()).searchEngine) ?: return
        activeTab?.let { it.isStartPage = false }
        showStartPage(false)
        activeWebView.loadUrl(url)
    }

    private fun buildFavoritesSection(content: LinearLayout, settings: MjrSettings) {
        val ctx = requireContext()
        val header = LinearLayout(ctx).apply { orientation = LinearLayout.HORIZONTAL }
        header.addView(sectionTitle("Situs Favorit"))
        header.addView(Button(ctx).apply {
            text = if (editingFavorites) "Selesai" else "Edit"
            setOnClickListener {
                editingFavorites = !editingFavorites
                buildStartPage()
            }
        })
        content.addView(header)
        val marks = loadBookmarks()
        val visible = if (showAllFavorites) marks else marks.take(8)
        val grid = android.widget.GridLayout(ctx).apply {
            columnCount = 4
            rowCount = maxOf(1, (visible.size + 4) / 4)
        }
        for (mark in visible) {
            val host = StartPageData.hostOf(mark.url) ?: ""
            val tile = LinearLayout(ctx).apply {
                orientation = LinearLayout.VERTICAL
                gravity = android.view.Gravity.CENTER_HORIZONTAL
                isClickable = true
                setBackgroundResource(android.R.drawable.list_selector_background)
                setPadding(12, 12, 12, 12)
                addView(faviconView(host, 54))
                addView(TextView(ctx).apply {
                    text = mark.title
                    maxLines = 1
                    ellipsize = android.text.TextUtils.TruncateAt.END
                })
                setOnClickListener { if (!editingFavorites) startPageSearch(mark.url) }
                if (editingFavorites) {
                    setOnLongClickListener {
                        val m = loadBookmarks().toMutableList()
                        m.removeAll { it.id == mark.id }
                        saveBookmarks(m)
                        buildStartPage()
                        true
                    }
                }
            }
            grid.addView(tile)
        }
        val addTile = Button(ctx).apply {
            text = "＋ Tambah"
            setOnClickListener { showAddBookmarkDialog() }
        }
        grid.addView(addTile)
        content.addView(grid)
        if (marks.size > 8) {
            content.addView(Button(ctx).apply {
                text = if (showAllFavorites) "Lebih Sedikit" else "Lihat Semua (${marks.size})"
                setOnClickListener {
                    showAllFavorites = !showAllFavorites
                    buildStartPage()
                }
            })
        }
        if (editingFavorites) {
            content.addView(TextView(ctx).apply {
                text = "Tekan lama favorit untuk menghapusnya."
                setTextColor(0xFF888888.toInt())
            })
        }
    }

    private fun buildPrivacySection(content: LinearLayout, settings: MjrSettings, history: List<BrowserHistoryEntry>) {
        val hosts = StartPageData.distinctHostsLast7Days(history)
        // AdBlock: status dari userscript bawaan adblock.js (cosmetic hiding).
        val on = UserscriptManager(requireContext()).let {
            it.load()
            it.enabledBuiltinFiles().contains("adblock.js")
        }
        val text = if (on) {
            "🛡 AdBlock aktif — iklan disembunyikan di halaman (permintaan iklan tetap dimuat di latar). Dalam tujuh hari terakhir kamu mengunjungi $hosts situs web."
        } else {
            "🛡 Dalam tujuh hari terakhir kamu mengunjungi $hosts situs web. AdBlock nonaktif — nyalakan untuk menyembunyikan iklan."
        }
        content.addView(TextView(requireContext()).apply {
            this.text = text
            setPadding(0, 16, 0, 8)
        })
    }

    private fun buildReadingSection(content: LinearLayout, reading: List<ReadingListItem>) {
        val ctx = requireContext()
        val header = LinearLayout(ctx).apply { orientation = LinearLayout.HORIZONTAL }
        header.addView(sectionTitle("Daftar Bacaan"))
        header.addView(Button(ctx).apply {
            text = "Lihat semua"
            setOnClickListener { showReadingListDialog() }
        })
        content.addView(header)
        if (reading.isEmpty()) {
            content.addView(TextView(ctx).apply {
                text = "Belum ada — simpan halaman lewat tombol 📚 di address bar."
                setTextColor(0xFF888888.toInt())
            })
            return
        }
        for (item in reading.take(4)) content.addView(readingRow(item))
    }

    private fun readingRow(item: ReadingListItem): View {
        val ctx = requireContext()
        val host = StartPageData.hostOf(item.url) ?: item.url
        val row = LinearLayout(ctx).apply {
            orientation = LinearLayout.HORIZONTAL
            isClickable = true
            setBackgroundResource(android.R.drawable.list_selector_background)
            setPadding(16, 12, 16, 12)
            addView(faviconView(host, 28))
            val texts = LinearLayout(ctx).apply {
                orientation = LinearLayout.VERTICAL
                layoutParams = LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f)
                setPadding(16, 0, 0, 0)
                addView(TextView(ctx).apply {
                    text = item.title.ifEmpty { item.url }
                    maxLines = 1
                    ellipsize = android.text.TextUtils.TruncateAt.END
                })
                addView(TextView(ctx).apply {
                    text = host
                    textSize = 13f
                    setTextColor(0xFF888888.toInt())
                })
            }
            addView(texts)
            setOnClickListener {
                ReadingListStore.markRead(ctx, item.id, true)
                startPageSearch(item.url)
            }
        }
        return row
    }

    private fun buildHistorySection(
        content: LinearLayout, title: String,
        items: List<BrowserHistoryEntry>, footnote: (BrowserHistoryEntry) -> String
    ) {
        val ctx = requireContext()
        content.addView(sectionTitle(title))
        if (items.isEmpty()) {
            content.addView(TextView(ctx).apply {
                text = "Belum ada riwayat."
                setTextColor(0xFF888888.toInt())
            })
            return
        }
        for (entry in items) {
            val host = StartPageData.hostOf(entry.url) ?: entry.url
            val row = LinearLayout(ctx).apply {
                orientation = LinearLayout.HORIZONTAL
                isClickable = true
                setBackgroundResource(android.R.drawable.list_selector_background)
                setPadding(16, 12, 16, 12)
                addView(faviconView(host, 44))
                val texts = LinearLayout(ctx).apply {
                    orientation = LinearLayout.VERTICAL
                    layoutParams = LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f)
                    setPadding(16, 0, 0, 0)
                    addView(TextView(ctx).apply {
                        text = entry.title.ifEmpty { host }
                        maxLines = 1
                        ellipsize = android.text.TextUtils.TruncateAt.END
                    })
                    addView(TextView(ctx).apply {
                        text = host
                        textSize = 13f
                        setTextColor(0xFF888888.toInt())
                    })
                    addView(TextView(ctx).apply {
                        text = footnote(entry)
                        textSize = 13f
                        setTextColor(0xFF888888.toInt())
                    })
                }
                addView(texts)
                setOnClickListener { startPageSearch(entry.url) }
            }
            content.addView(row)
        }
    }

    private fun buildRecommendedSection(content: LinearLayout) {
        val ctx = requireContext()
        content.addView(sectionTitle("Rekomendasi"))
        for ((title, host, url) in StartPageData.RECOMMENDED_SITES) {
            val row = LinearLayout(ctx).apply {
                orientation = LinearLayout.HORIZONTAL
                isClickable = true
                setBackgroundResource(android.R.drawable.list_selector_background)
                setPadding(16, 12, 16, 12)
                addView(faviconView(host, 28))
                val texts = LinearLayout(ctx).apply {
                    orientation = LinearLayout.VERTICAL
                    layoutParams = LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f)
                    setPadding(16, 0, 0, 0)
                    addView(TextView(ctx).apply { text = title })
                    addView(TextView(ctx).apply {
                        text = host
                        textSize = 13f
                        setTextColor(0xFF888888.toInt())
                    })
                }
                addView(texts)
                setOnClickListener { startPageSearch(url) }
            }
            content.addView(row)
        }
    }

    // --- Daftar bacaan (dialog penuh, port iOS ReadingListView) ---
    private fun showReadingListDialog() {
        val ctx = requireContext()
        val box = LinearLayout(ctx).apply {
            orientation = LinearLayout.VERTICAL
            setPadding(48, 24, 48, 24)
        }
        var dialog: AlertDialog? = null
        fun refresh() {
            box.removeAllViews()
            val addBtn = Button(ctx).apply {
                text = "＋ Simpan halaman ini"
                setOnClickListener {
                    val url = activeTab?.url
                    if (url.isNullOrBlank() || activeTab?.isStartPage == true) {
                        binding.addressBar.hint = "Buka dulu halaman web untuk disimpan ke daftar bacaan."
                        return@setOnClickListener
                    }
                    if (ReadingListStore.add(ctx, activeTab!!.title, url)) refresh()
                    else binding.addressBar.hint = "Sudah ada di daftar bacaan."
                }
            }
            box.addView(addBtn)
            val items = ReadingListStore.load(ctx).sortedByDescending { it.date }
            if (items.isEmpty()) {
                box.addView(TextView(ctx).apply {
                    text = "Daftar bacaan kosong."
                    setPadding(0, 16, 0, 0)
                })
            }
            for (item in items) {
                val row = LinearLayout(ctx).apply {
                    orientation = LinearLayout.HORIZONTAL
                    setPadding(0, 8, 0, 8)
                }
                val openBtn = Button(ctx).apply {
                    text = (item.title.ifEmpty { item.url }) + if (item.read) " ✓" else ""
                    layoutParams = LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f)
                    setOnClickListener {
                        ReadingListStore.markRead(ctx, item.id, true)
                        dialog?.dismiss()
                        startPageSearch(item.url)
                    }
                }
                row.addView(openBtn)
                row.addView(Button(ctx).apply {
                    text = if (item.read) "Belum dibaca" else "Sudah dibaca"
                    setOnClickListener {
                        ReadingListStore.markRead(ctx, item.id, !item.read)
                        refresh()
                    }
                })
                row.addView(Button(ctx).apply {
                    text = "🗑"
                    setOnClickListener {
                        ReadingListStore.remove(ctx, item.id)
                        refresh()
                    }
                })
                box.addView(row)
            }
            box.addView(Button(ctx).apply {
                text = "Hapus yang sudah dibaca"
                setOnClickListener {
                    ReadingListStore.clearRead(ctx)
                    refresh()
                }
            })
        }
        refresh()
        dialog = AlertDialog.Builder(ctx)
            .setTitle("Daftar Bacaan")
            .setView(box)
            .setPositiveButton("Tutup") { _, _ ->
                if (activeTab?.isStartPage == true) buildStartPage()
            }
            .create()
        dialog.show()
    }

    // --- Cari suara di halaman awal (v0.7.0, SpeechRecognizer sistem) ---
    private fun onVoiceSearchButton(searchInput: android.widget.EditText) {
        if (voiceListening) {
            speechRecognizer?.stopListening()
            voiceListening = false
            return
        }
        pendingVoiceSearch = searchInput
        if (!android.speech.SpeechRecognizer.isRecognitionAvailable(requireContext())) {
            android.widget.Toast.makeText(requireContext(), "Pengenalan suara tidak tersedia di perangkat ini.", android.widget.Toast.LENGTH_SHORT).show()
            return
        }
        if (androidx.core.content.ContextCompat.checkSelfPermission(
                requireContext(), android.Manifest.permission.RECORD_AUDIO
            ) != android.content.pm.PackageManager.PERMISSION_GRANTED
        ) {
            requestMicPermission.launch(android.Manifest.permission.RECORD_AUDIO)
            return
        }
        startVoiceSearch(searchInput)
    }

    private fun startVoiceSearch(searchInput: android.widget.EditText) {
        val ctx = requireContext()
        speechRecognizer?.destroy()
        speechRecognizer = android.speech.SpeechRecognizer.createSpeechRecognizer(ctx)
        speechRecognizer?.setRecognitionListener(object : android.speech.RecognitionListener {
            override fun onReadyForSpeech(params: Bundle?) {
                voiceListening = true
                android.widget.Toast.makeText(ctx, "Mendengarkan… ketuk 🎙 lagi untuk berhenti.", android.widget.Toast.LENGTH_SHORT).show()
            }
            override fun onResults(results: Bundle?) {
                val heard = results?.getStringArrayList(android.speech.SpeechRecognizer.RESULTS_RECOGNITION)?.firstOrNull()
                voiceListening = false
                if (!heard.isNullOrBlank()) {
                    searchInput.setText(heard)
                    startPageSearch(heard)
                }
            }
            override fun onError(error: Int) {
                voiceListening = false
                if (error != android.speech.SpeechRecognizer.ERROR_NO_MATCH) {
                    android.widget.Toast.makeText(ctx, "Cari suara gagal (kode $error).", android.widget.Toast.LENGTH_SHORT).show()
                }
            }
            override fun onBeginningOfSpeech() {}
            override fun onRmsChanged(rmsdB: Float) {}
            override fun onBufferReceived(buffer: ByteArray?) {}
            override fun onEndOfSpeech() { voiceListening = false }
            override fun onPartialResults(partialResults: Bundle?) {}
            override fun onEvent(eventType: Int, params: Bundle?) {}
        })
        val intent = android.content.Intent(android.speech.RecognizerIntent.ACTION_RECOGNIZE_SPEECH).apply {
            putExtra(android.speech.RecognizerIntent.EXTRA_LANGUAGE_MODEL,
                android.speech.RecognizerIntent.LANGUAGE_MODEL_FREE_FORM)
            putExtra(android.speech.RecognizerIntent.EXTRA_LANGUAGE, "id-ID")
            putExtra(android.speech.RecognizerIntent.EXTRA_MAX_RESULTS, 1)
        }
        speechRecognizer?.startListening(intent)
    }

    /** Unduh media terakhir yang terdeteksi bridge (slice 2). */
    private fun downloadLastMedia() {
        val json = lastMediaJson ?: run {
            binding.addressBar.hint = "Belum ada media terdeteksi di halaman ini."
            return
        }
        try {
            val obj = org.json.JSONObject(json)
            val url = obj.optString("url", "")
            val type = obj.optString("type", "video")
            if (url.isEmpty()) {
                binding.addressBar.hint = "Media terdeteksi tapi tanpa URL."
                return
            }
            val manager = (requireActivity() as MainActivity).downloadManager
            manager.enqueue(
                title = titleFromUrl(url),
                url = url,
                ext = extFromUrl(url),
                platformLabel = if (type == "video") "Video" else "Link"
            )
            binding.addressBar.hint = "Ditambahkan ke antrean."
            (requireActivity() as MainActivity).navigateToDownloads()
        } catch (_: Exception) {
            binding.addressBar.hint = "Media terakhir tidak bisa dibaca."
        }
    }

    private fun titleFromUrl(url: String): String {
        return try {
            val uri = android.net.Uri.parse(url)
            val last = uri.lastPathSegment?.substringBefore('?') ?: uri.host ?: "video"
            DownloadManager.sanitizeName(last.ifEmpty { "video" })
        } catch (_: Exception) {
            "video"
        }
    }

    private fun extFromUrl(url: String): String {
        return try {
            val path = android.net.Uri.parse(url).path ?: ""
            val dot = path.lastIndexOf('.')
            if (dot < 0) return ""
            val ext = path.substring(dot + 1)
            if (ext.length !in 1..5 || !ext.all { it.isLetterOrDigit() }) "" else ext.lowercase()
        } catch (_: Exception) {
            ""
        }
    }

    override fun onDestroyView() {
        dismissPageErrorSheet()
        setPipChrome(false)
        destroyPrivateProfile()
        _binding?.webView?.let { (it.parent as? ViewGroup)?.removeView(it); it.stopLoading(); it.destroy() }
        tabs.clear(); activeTab = null
        _binding = null
        super.onDestroyView()
    }
}
