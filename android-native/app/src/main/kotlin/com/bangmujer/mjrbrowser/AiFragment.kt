package com.bangmujer.mjrbrowser

import android.app.AlertDialog
import android.net.Uri
import android.os.Bundle
import android.view.LayoutInflater
import android.view.View
import android.view.ViewGroup
import android.widget.AdapterView
import android.widget.ArrayAdapter
import android.widget.EditText
import android.widget.LinearLayout
import android.widget.TextView
import android.widget.Spinner
import android.widget.Toast
import androidx.activity.result.contract.ActivityResultContracts
import androidx.fragment.app.Fragment
import com.bangmujer.mjrbrowser.databinding.FragmentAiBinding
import java.io.File
import java.util.concurrent.Executors

/**
 * Tab AI (slice 5): chat OpenAI-compatible (kunci sendiri) + sesi
 * tersimpan + lampiran 1 foto/file. Port AiTab Dart.
 * Jawaban asisten tampil sebagai teks biasa (tanpa markdown).
 */
class AiFragment : Fragment() {
    private var _binding: FragmentAiBinding? = null
    private val binding get() = _binding!!
    private val executor = Executors.newSingleThreadExecutor()

    private lateinit var settings: MjrSettings
    private var sessions: MutableList<AiSession> = mutableListOf()
    private var current: AiSession? = null
    private lateinit var projects: AiProjects
    private var projectFilter: String? = null // null = all; "" = unassigned
    private fun filteredSessions() = sessions.filter {
        projectFilter == null || (projects.projectFor(it.id) ?: "") == projectFilter
    }
    private var attachment: AiAttachment? = null
    /** Teks lampiran video/ZIP (v0.6.0): transkrip video / isi teks ZIP, dikirim bersama pesan. */
    private var attachmentText: String? = null
    private var busy = false
    private var speechRecognizer: android.speech.SpeechRecognizer? = null
    private var listening = false

    private val requestMicPermission = registerForActivityResult(
        androidx.activity.result.contract.ActivityResultContracts.RequestPermission()
    ) { granted ->
        if (granted) startListening() else Toast.makeText(
            requireContext(), "Izin mikrofon dibutuhkan untuk input suara.", Toast.LENGTH_SHORT
        ).show()
    }

    private val pickFile = registerForActivityResult(ActivityResultContracts.GetContent()) { uri: Uri? ->
        if (uri == null) return@registerForActivityResult
        try {
            val file = copyToTemp(uri)
            val ext = file.extension.lowercase()
            // v0.6.0: lampiran video (frame kunci + transkrip) / ZIP (teks dari entri).
            when {
                ext in setOf("mp4", "mov", "webm", "mkv", "m4v") -> {
                    attachment = null
                    attachmentText = null
                    binding.attachmentName.text = "📎 ${file.name} — memproses video…"
                    binding.attachmentRow.visibility = View.VISIBLE
                    executor.execute {
                        val whisper = WhisperClient(requireContext())
                        val prepared = AttachmentProcessor.prepareVideo(requireContext(), file.path, whisper)
                        attachment = prepared.images.firstOrNull()
                        attachmentText = prepared.textContent
                        activity?.runOnUiThread {
                            binding.attachmentName.text = "📎 ${file.name} (${prepared.images.size} frame" +
                                if (prepared.textContent != null) " + transkrip)" else ")"
                            if (attachment == null && attachmentText == null) {
                                Toast.makeText(requireContext(), "Video tidak bisa diproses.", Toast.LENGTH_SHORT).show()
                                binding.attachmentRow.visibility = View.GONE
                            }
                        }
                    }
                }
                ext == "zip" -> {
                    attachment = null
                    attachmentText = null
                    binding.attachmentName.text = "📎 ${file.name} — mengekstrak ZIP…"
                    binding.attachmentRow.visibility = View.VISIBLE
                    executor.execute {
                        val prepared = AttachmentProcessor.prepareZip(file.path)
                        attachmentText = prepared.textContent
                        activity?.runOnUiThread {
                            binding.attachmentName.text = "📎 ${file.name} (teks ZIP)"
                        }
                    }
                }
                else -> {
                    attachment = AiAttachment.prepare(file)
                    attachmentText = null
                    binding.attachmentName.text = "📎 " + attachment!!.name
                    binding.attachmentRow.visibility = View.VISIBLE
                }
            }
        } catch (e: Exception) {
            Toast.makeText(requireContext(), "Gagal membaca lampiran: " + e.message, Toast.LENGTH_SHORT).show()
        }
    }

    private fun copyToTemp(uri: Uri): File {
        val ctx = requireContext()
        val name = uri.lastPathSegment?.substringAfterLast('/') ?: "lampiran"
        val file = File(ctx.cacheDir, name)
        ctx.contentResolver.openInputStream(uri)?.use { input ->
            file.outputStream().use { output -> input.copyTo(output) }
        }
        return file
    }

    override fun onCreateView(
        inflater: LayoutInflater, container: ViewGroup?, savedInstanceState: Bundle?
    ): View {
        _binding = FragmentAiBinding.inflate(inflater, container, false)
        settings = MjrSettings(requireContext())
        sessions = AiSessionStore.load(requireContext())
        projects = AiProjects(requireContext())
        current = sessions.firstOrNull() ?: newSession(add = true)
        refreshSessionSpinner()
        renderMessages()

        binding.sessionSpinner.onItemSelectedListener = object : AdapterView.OnItemSelectedListener {
            override fun onItemSelected(parent: AdapterView<*>, view: View?, pos: Int, id: Long) {
                val visible = filteredSessions()
                if (pos < 0 || pos >= visible.size) return
                current = visible[pos]
                renderMessages()
            }
            override fun onNothingSelected(parent: AdapterView<*>) {}
        }
        binding.newSessionButton.setOnClickListener {
            current = newSession(add = true)
            refreshSessionSpinner()
            renderMessages()
            persist()
        }
        binding.deleteSessionButton.setOnClickListener {
            val s = current ?: return@setOnClickListener
            sessions.removeAll { it.id == s.id }
            projects.move(s.id, null)
            current = filteredSessions().firstOrNull()
            refreshSessionSpinner()
            renderMessages()
            executor.execute { AiSessionStore.save(requireContext(), sessions) }
        }
        binding.aiSettingsButton.setOnClickListener { showSettings() }
        binding.aiModelButton.setOnClickListener { showSettings() }
        binding.aiProjectsButton.setOnClickListener { showProjects() }
        binding.aiImageButton.setOnClickListener { showImageDialog() }
        binding.attachButton.setOnClickListener { pickFile.launch("*/*") }
        binding.clearAttachmentButton.setOnClickListener {
            attachment = null
            attachmentText = null
            binding.attachmentRow.visibility = View.GONE
        }
        // v0.6.0: mode agen + input suara.
        binding.agentModeCheck.isChecked = settings.aiAgentEnabled
        binding.agentModeCheck.setOnCheckedChangeListener { _, checked ->
            settings.aiAgentEnabled = checked
            Toast.makeText(requireContext(),
                if (checked) "Mode agen aktif — tiap alat AI minta izin dulu." else "Mode agen mati.",
                Toast.LENGTH_SHORT).show()
        }
        binding.micButton.setOnClickListener { onMicButton() }
        binding.sendButton.setOnClickListener { send() }
        binding.aiInput.setOnEditorActionListener { _, _, _ -> send(); true }
        return binding.root
    }

    private fun newSession(add: Boolean): AiSession {
        val s = AiSession(
            id = java.util.UUID.randomUUID().toString(),
            title = "Percakapan baru"
        )
        if (add) {
            sessions.add(0, s)
            projectFilter?.takeIf { it.isNotEmpty() }?.let { projects.move(s.id, it) }
        }
        return s
    }

    private fun refreshSessionSpinner() {
        val adapter = ArrayAdapter(
            requireContext(), android.R.layout.simple_spinner_item,
            filteredSessions().map { it.title })
        adapter.setDropDownViewResource(android.R.layout.simple_spinner_dropdown_item)
        binding.sessionSpinner.adapter = adapter
        binding.sessionSpinner.setSelection(if (current == null) -1 else filteredSessions().indexOf(current))
    }

    private fun showProjects() {
        val ctx = requireContext()
        fun refresh() {
            if (current == null || filteredSessions().none { it.id == current?.id }) current = filteredSessions().firstOrNull()
            refreshSessionSpinner()
            renderMessages()
        }
        fun nameDialog(title: String, initial: String = "", action: (String) -> Unit) {
            val input = EditText(ctx).apply { setText(initial); hint = "Nama proyek" }
            AlertDialog.Builder(ctx).setTitle(title).setView(input)
                .setPositiveButton("Simpan") { _, _ ->
                    val name = input.text.toString().trim()
                    if (name.isNotBlank()) {
                        runCatching { action(name) }.onFailure {
                            Toast.makeText(ctx, "Gagal menyimpan proyek.", Toast.LENGTH_LONG).show()
                        }
                    }
                }.setNegativeButton("Batal", null).show()
        }
        val items = listOf("Semua sesi", "Tanpa proyek") + projects.projects.map { it.name } +
            listOf("+ Proyek baru", "Kelola proyek", "Pindahkan sesi aktif")
        AlertDialog.Builder(ctx).setTitle("Proyek AI").setItems(items.toTypedArray()) { _, which ->
            when {
                which == 0 -> { projectFilter = null; refresh() }
                which == 1 -> { projectFilter = ""; refresh() }
                which < 2 + projects.projects.size -> {
                    projectFilter = projects.projects[which - 2].id; refresh()
                }
                which == 2 + projects.projects.size -> nameDialog("Proyek baru") {
                    projectFilter = projects.create(it).id; refresh()
                }
                which == 3 + projects.projects.size -> {
                    val list = projects.projects.toList()
                    AlertDialog.Builder(ctx).setTitle("Kelola proyek").setItems(list.map { it.name }.toTypedArray()) { _, i ->
                        val p = list[i]
                        AlertDialog.Builder(ctx).setTitle(p.name).setItems(arrayOf("Ubah nama", "Hapus proyek (chat tetap ada)")) { _, j ->
                            if (j == 0) nameDialog("Ubah nama", p.name) { projects.rename(p.id, it); refresh() }
                            else AlertDialog.Builder(ctx).setTitle("Hapus proyek?").setMessage("Sesi chat tetap tersimpan.")
                                .setPositiveButton("Hapus") { _, _ ->
                                    projects.delete(p.id); if (projectFilter == p.id) projectFilter = null; refresh()
                                }.setNegativeButton("Batal", null).show()
                        }.show()
                    }.setNegativeButton("Tutup", null).show()
                }
                else -> {
                    val session = current ?: return@setItems
                    val list = projects.projects.toList()
                    AlertDialog.Builder(ctx).setTitle("Pindahkan sesi").setItems((listOf("Tanpa proyek") + list.map { it.name }).toTypedArray()) { _, i ->
                        projects.move(session.id, if (i == 0) null else list[i - 1].id); refresh()
                    }.setNegativeButton("Batal", null).show()
                }
            }
        }.setNegativeButton("Tutup", null).show()
    }

    private fun showImageDialog() {
        val ctx = requireContext()
        val provider = AiProvider.fromDisplayName(settings.aiProvider)
        if (!provider.isOpenAiShape || !AiClient(ctx).configured) {
            Toast.makeText(ctx, "Pilih provider OpenAI-compatible dan isi API key dulu.", Toast.LENGTH_LONG).show()
            return
        }
        val panel = LinearLayout(ctx).apply { orientation = LinearLayout.VERTICAL; setPadding(32, 16, 32, 16) }
        val prompt = EditText(ctx).apply { hint = "Deskripsikan gambar"; minLines = 2 }
        val model = EditText(ctx).apply { setText(AiImageClient.defaultModel); hint = "Model gambar" }
        val sizes = Spinner(ctx).apply { adapter = ArrayAdapter(ctx, android.R.layout.simple_spinner_dropdown_item, AiImageClient.sizes) }
        val preview = android.widget.ImageView(ctx).apply { adjustViewBounds = true; maxHeight = 480 }
        val status = TextView(ctx)
        panel.addView(prompt); panel.addView(model); panel.addView(sizes); panel.addView(status); panel.addView(preview)
        val dialog = AlertDialog.Builder(ctx).setTitle("Buat gambar · ${provider.displayName}")
            .setView(android.widget.ScrollView(ctx).apply { addView(panel) })
            .setPositiveButton("Buat & simpan", null).setNegativeButton("Tutup", null).create()
        dialog.setOnShowListener {
            val button = dialog.getButton(AlertDialog.BUTTON_POSITIVE)
            button.setOnClickListener {
                val text = prompt.text.toString().trim(); val modelId = model.text.toString().trim()
                if (text.isBlank() || modelId.isBlank()) { status.text = "Isi prompt dan model."; return@setOnClickListener }
                val size = AiImageClient.sizes[sizes.selectedItemPosition]
                val appContext = ctx.applicationContext
                val folder = (activity as? MainActivity)?.downloadManager?.downloadDir ?: return@setOnClickListener
                button.isEnabled = false; status.text = "Membuat gambar…"
                executor.execute {
                    val result = runCatching {
                        val bytes = AiImageClient.generate(appContext, text, modelId, size)
                        val bounds = android.graphics.BitmapFactory.Options().apply { inJustDecodeBounds = true }
                        android.graphics.BitmapFactory.decodeByteArray(bytes, 0, bytes.size, bounds)
                        require(bounds.outWidth in 1..4096 && bounds.outHeight in 1..4096) { "Ukuran gambar tidak didukung." }
                        val bitmap = android.graphics.BitmapFactory.decodeByteArray(bytes, 0, bytes.size)
                            ?: error("Respons bukan gambar yang dapat dibaca.")
                        val path = java.io.File(folder, "AI-${java.util.UUID.randomUUID()}.png")
                        path.outputStream().use { check(bitmap.compress(android.graphics.Bitmap.CompressFormat.PNG, 100, it)) }
                        path to bitmap
                    }
                    activity?.runOnUiThread {
                        if (dialog.isShowing) {
                            result.onSuccess { (file, bitmap) -> preview.setImageBitmap(bitmap); status.text = "Tersimpan: ${file.name}" }
                                .onFailure { status.text = "Gagal: ${it.message}" }
                            button.isEnabled = true
                        }
                    }
                }
            }
        }
        dialog.show()
    }

    private fun renderMessages() {
        if (_binding == null || !isAdded) return
        val container = binding.messagesContainer
        container.removeAllViews()
        val provider = AiProvider.fromDisplayName(settings.aiProvider)
        val model = settings.aiModelFor(provider).ifBlank { "Model bawaan" }
        binding.aiModelButton.text = "${provider.displayName} · $model"
        val messages = current?.messages ?: emptyList()
        if (messages.isEmpty()) {
            val ctx = requireContext()
            val density = resources.displayMetrics.density
            fun dp(n: Int) = (n * density).toInt()
            val title = TextView(ctx).apply {
                text = "Halo, mau dibantu apa?"
                textSize = 30f
                setTypeface(null, android.graphics.Typeface.BOLD)
                setPadding(0, dp(24), 0, dp(8))
            }
            container.addView(title)
            container.addView(TextView(ctx).apply {
                text = if (AiClient(ctx).configured) "Tanya apa saja, atau mulai dari saran ini."
                    else "Isi kunci API dan pilih model di Pengaturan."
                setPadding(0, 0, 0, dp(12))
            })
            val prompts = listOf("Cara unduh file?", "Cek file saya", "Unduh dari medsos", "Optimasi kecepatan")
            for (prompt in prompts) {
                container.addView(android.widget.Button(ctx).apply {
                    text = "$prompt  ›"
                    isAllCaps = false
                    gravity = android.view.Gravity.CENTER_VERTICAL or android.view.Gravity.START
                    setOnClickListener {
                        binding.aiInput.setText(prompt)
                        binding.aiInput.requestFocus()
                        binding.aiInput.setSelection(prompt.length)
                    }
                })
            }
            return
        }
        for (m in messages) {
            val layout = LinearLayout(requireContext())
            layout.orientation = LinearLayout.VERTICAL
            layout.setPadding(24, 16, 24, 16)
            val title = TextView(requireContext())
            title.text = if (m.role == "user") "Anda" else "AI"
            title.setTypeface(null, android.graphics.Typeface.BOLD)
            layout.addView(title)
            if (m.attachmentName != null) {
                val att = TextView(requireContext())
                att.text = "📎 " + m.attachmentName
                att.setTextColor(0xFF888888.toInt())
                layout.addView(att)
            }
            val body = TextView(requireContext())
            if (m.role == "user") {
                body.text = m.content
            } else {
                // v0.6.0: jawaban AI dirender sebagai Markdown.
                body.text = android.text.Html.fromHtml(
                    MarkdownParser.toHtml(MarkdownParser.parse(m.content)),
                    android.text.Html.FROM_HTML_MODE_COMPACT
                )
                body.movementMethod = android.text.method.LinkMovementMethod.getInstance()
            }
            layout.addView(body)
            if (m.role != "user" && (m.promptTokens != null || m.completionTokens != null || m.thinkingTokens != null)) {
                val tok = TextView(requireContext())
                tok.text = "Token: ${m.promptTokens?.toString() ?: "?"} in / ${m.completionTokens?.toString() ?: "?"} out" +
                    (if (m.thinkingTokens != null) " / ${m.thinkingTokens} berpikir" else "")
                tok.setTextColor(0xFF888888.toInt())
                tok.textSize = 12f
                layout.addView(tok)
            }
            container.addView(layout)
        }
        if (busy) {
            val t = TextView(requireContext())
            t.text = "AI sedang mengetik…"
            t.setTextColor(0xFF888888.toInt())
            container.addView(t)
        }
    }

    private fun send() {
        val text = binding.aiInput.text.toString().trim()
        if ((text.isEmpty() && attachment == null && attachmentText == null) || busy) return
        val client = AiClient(requireContext())
        if (!client.configured) {
            showSettings()
            Toast.makeText(requireContext(), "Isi kunci API ${AiProvider.fromDisplayName(settings.aiProvider).displayName} dulu (tab AI → Pengaturan).", Toast.LENGTH_SHORT).show()
            return
        }
        val session = current ?: newSession(add = true)
        current = session
        val att = attachment
        val attText = attachmentText
        val fullText = if (attText != null) {
            if (text.isNotEmpty()) "$text\n\n$attText" else attText
        } else text
        val userMsg = AiMessage(
            role = "user",
            content = if (fullText.isNotEmpty()) fullText else "Lampiran: " + (att?.name ?: ""),
            attachmentName = att?.name,
            attachmentMime = att?.mime,
            attachmentB64 = att?.b64
        )
        session.messages.add(userMsg)
        if (session.messages.size == 1 && text.isNotEmpty()) {
            session.title = if (text.length > 40) text.substring(0, 40) + "…" else text
        }
        binding.aiInput.setText("")
        attachment = null
        attachmentText = null
        binding.attachmentRow.visibility = View.GONE
        busy = true
        renderMessages()
        refreshSessionSpinner()
        executor.execute {
            try {
                val replyText: String
                var promptTokens: Int? = null
                var completionTokens: Int? = null
                var thinkingTokens: Int? = null
                if (settings.aiAgentEnabled) {
                    // v0.6.0: mode agen — alat dipanggil model, tiap alat minta izin.
                    val agent = AiAgent(client, buildAiTools(), ::confirmToolCall)
                    replyText = agent.run(fullText.ifEmpty { "Lampiran: " + (att?.name ?: "") }, session.messages.dropLast(1))
                } else {
                    val result = client.chat(
                        session.messages,
                        attachment = if (att != null && userMsg.attachmentB64 == null) att else null)
                    replyText = result.text
                    promptTokens = result.promptTokens
                    completionTokens = result.completionTokens
                    thinkingTokens = result.thinkingTokens
                }
                session.messages.add(AiMessage(
                    role = "assistant",
                    content = if (replyText.isEmpty()) "(AI tidak mengembalikan teks.)" else replyText,
                    promptTokens = promptTokens,
                    completionTokens = completionTokens,
                    thinkingTokens = thinkingTokens
                ))
            } catch (e: Exception) {
                session.messages.add(AiMessage(role = "assistant", content = "Gagal: " + e.message))
            }
            busy = false
            persist()
            activity?.runOnUiThread { renderMessages() }
        }
    }

    /** Alat mode agen (v0.7.0 Batch B): 26 alat, port iOS AgentTool.all. */
    private fun buildAiTools(): List<AiTool> = AiToolsFactory.build(AndroidAiToolContext())

    /**
     * Konteks 26 alat agen untuk Android (v0.7.0 Batch B): tab + WebView
     * dari BrowserFragment, unduhan dari DownloadManager, cookie dari
     * CookieManager WebView (hanya nama — nilai tidak pernah dibaca).
     * API Tester belum ada (Batch C) — alat API melaporkan belum tersedia.
     */
    private inner class AndroidAiToolContext : IAiToolContext {
        private val activity get() = requireActivity() as MainActivity
        private val manager get() = activity.downloadManager
        private val settings get() = MjrSettings(requireContext())
        private fun browser() = activity.browserFragment()

        /** Proxy untuk fetch_url (F1): dibaca segar dari MjrSettings tiap akses. */
        override val proxySettings: ProxySettings?
            get() = ProxySettings(settings.proxyEnabled, settings.proxyHost, settings.proxyPort, settings.proxyType)

        override val documentsDir get() = requireContext().filesDir
        override val downloadsDir get() = manager.downloadDir
        override val version: String
            get() = try {
                requireContext().packageManager
                    .getPackageInfo(requireContext().packageName, 0).versionName ?: "0.8.1"
            } catch (_: Exception) {
                "0.8.1"
            }

        override val downloads: List<AiDownloadInfo>
            get() = manager.jobs.map {
                AiDownloadInfo(it.id, it.title, it.status.name, it.progress, it.received, it.size, it.url)
            }

        override val tabs: List<AiTabInfo>
            get() = browser()?.tabInfos() ?: emptyList()

        override val bookmarks: List<AiBookmarkInfo>
            get() = try {
                val arr = org.json.JSONArray(settings.bookmarksJson)
                (0 until arr.length()).mapNotNull { i ->
                    val o = arr.optJSONObject(i) ?: return@mapNotNull null
                    AiBookmarkInfo(o.optString("Title", ""), o.optString("Url", ""))
                }.filter { it.url.isNotEmpty() }
            } catch (_: Exception) {
                emptyList()
            }

        override val browserHistory: List<AiHistoryInfo>
            get() = try {
                BrowserHistoryStore.load(requireContext()).map { AiHistoryInfo(it.title, it.url) }
            } catch (_: Exception) {
                emptyList()
            }

        override val apiTester: IApiTester?
            get() = ApiTesterToolAdapter(ApiTesterStore(requireContext().filesDir))

        override fun manageDownload(job: AiDownloadInfo, action: String): String {
            val target = manager.jobs.firstOrNull { it.id == job.id }
                ?: return "Download tidak ditemukan: ${job.title}."
            return when (action) {
                "start", "retry" -> { manager.resume(target); "${job.title}: Queued." }
                "pause" -> { manager.pause(target); "Dijeda: ${job.title}" }
                "remove" -> { manager.removeFromList(target); "Download ${job.title} dihapus dari daftar (file-nya tetap ada)." }
                else -> "Aksi tidak dikenal: $action."
            }
        }

        override fun addDownload(url: String, fileName: String?): String {
            return try {
                val result = LinkResolver.resolveLink(url, settings.teraboxNdus, settings.cobaltInstance,
                    ProxySettings(settings.proxyEnabled, settings.proxyHost, settings.proxyPort, settings.proxyType))
                val c = result.candidates.firstOrNull()
                    ?: return "Tidak ada media yang bisa diunduh dari link itu."
                val job = manager.enqueue(fileName ?: c.title, c.url, c.ext, c.size, result.platform.label, c.quality)
                "Diantre: ${job.title} (${result.platform.label})"
            } catch (e: Exception) {
                "Gagal resolve link: ${e.message}"
            }
        }

        override fun openUrl(url: String): String {
            val res = browser()?.openUrlInNewTab(url) ?: "Tab browser tidak tersedia."
            if (res.startsWith("Dibuka")) activity.runOnUiThread { activity.navigateToBrowser() }
            return res
        }

        override fun closeTab(tabId: String): String =
            browser()?.closeTabById(tabId) ?: "Tab browser tidak tersedia."

        override fun switchTab(tabId: String): String {
            val res = browser()?.switchToTab(tabId) ?: "Tab browser tidak tersedia."
            if (res.startsWith("Pindah")) activity.runOnUiThread { activity.navigateToBrowser() }
            return res
        }

        override fun appInfo(): String {
            val jobs = manager.jobs
            val counts = DownloadStatus.values().associateWith { s -> jobs.count { it.status == s } }
            val files = downloadsDir.listFiles()?.count { it.isFile } ?: 0
            return "MJR Browser v$version. Download: ${jobs.size} total " +
                "(aktif ${counts[DownloadStatus.DOWNLOADING] ?: 0}, antre ${counts[DownloadStatus.QUEUED] ?: 0}, " +
                "selesai ${counts[DownloadStatus.COMPLETED] ?: 0}, gagal ${counts[DownloadStatus.FAILED] ?: 0}). " +
                "File di folder unduhan: $files. Tab browser terbuka: ${tabs.size}."
        }

        override fun evalPage(script: String): String =
            browser()?.evalPageJs(script) ?: ""

        override fun consoleLogs(): String {
            val scope = browser()?.activeTabId() ?: ""
            val entries = DevToolsLog.recent(scope)
            if (entries.isEmpty()) return "Belum ada log console di tab ini (log direkam sejak halaman dimuat)."
            return entries.joinToString("\n") { "[${it.level}] ${it.text}" }
        }

        override fun networkRequests(limit: Int): String {
            val events = ForensicStore.netEvents.takeLast(limit)
            if (events.isEmpty()) return "Belum ada request jaringan yang terekam di tab ini."
            return events.joinToString("\n") { e ->
                val err = e.detail.optString("error", "")
                e.summary + " " + e.url + if (err.isNotEmpty()) " • error: $err" else ""
            }
        }

        override fun getCookies(): String {
            if (browser()?.isPrivateActive() == true) return "Cookie tab samaran tidak diekspor."
            val url = browser()?.currentUrl ?: ""
            if (url.isEmpty()) return "Tab aktif belum memuat halaman."
            val raw = try {
                android.webkit.CookieManager.getInstance().getCookie(url)
            } catch (_: Exception) {
                null
            } ?: return "Tidak ada cookie di tab aktif."
            val names = raw.split(';').mapNotNull { part ->
                val name = part.substringBefore('=').trim()
                if (name.isNotEmpty()) name else null
            }.distinct()
            if (names.isEmpty()) return "Tidak ada cookie di tab aktif."
            val host = try { java.net.URI(url).host ?: url } catch (_: Exception) { url }
            return names.joinToString("\n") { "$it — $host/ (masa berlaku tidak tersedia di WebView)" } +
                "\n(Nilai cookie tidak pernah dikirim ke model.)"
        }
    }

    /** Konfirmasi per panggilan alat (v0.6.0): dialog di UI thread, thread pekerja menunggu jawaban. */
    private fun confirmToolCall(call: AiToolCall): Boolean {
        val latch = java.util.concurrent.CountDownLatch(1)
        var approved = false
        activity?.runOnUiThread {
            AlertDialog.Builder(requireContext())
                .setTitle("AI meminta izin memakai alat")
                .setMessage("Alat: ${call.name}\nArgumen: ${call.args.entries.joinToString(", ") { "${it.key}=${it.value}" }}")
                .setPositiveButton("Izinkan") { _, _ -> approved = true; latch.countDown() }
                .setNegativeButton("Tolak") { _, _ -> latch.countDown() }
                .setOnCancelListener { latch.countDown() }
                .show()
        }
        latch.await()
        return approved
    }

    // --- Input suara (v0.6.0): SpeechRecognizer sistem (STT Android) ---

    private fun onMicButton() {
        if (listening) {
            stopListening()
            return
        }
        if (!android.speech.SpeechRecognizer.isRecognitionAvailable(requireContext())) {
            Toast.makeText(requireContext(), "Pengenalan suara tidak tersedia di perangkat ini.", Toast.LENGTH_SHORT).show()
            return
        }
        if (androidx.core.content.ContextCompat.checkSelfPermission(
                requireContext(), android.Manifest.permission.RECORD_AUDIO
            ) != android.content.pm.PackageManager.PERMISSION_GRANTED
        ) {
            requestMicPermission.launch(android.Manifest.permission.RECORD_AUDIO)
            return
        }
        startListening()
    }

    private fun startListening() {
        val ctx = requireContext()
        speechRecognizer?.destroy()
        speechRecognizer = android.speech.SpeechRecognizer.createSpeechRecognizer(ctx)
        speechRecognizer?.setRecognitionListener(object : android.speech.RecognitionListener {
            override fun onReadyForSpeech(params: Bundle?) {
                listening = true
                Toast.makeText(ctx, "Mendengarkan… ketuk 🎙 lagi untuk berhenti.", Toast.LENGTH_SHORT).show()
            }
            override fun onResults(results: Bundle?) {
                val heard = results?.getStringArrayList(android.speech.SpeechRecognizer.RESULTS_RECOGNITION)?.firstOrNull()
                if (!heard.isNullOrBlank()) {
                    val cur = binding.aiInput.text.toString()
                    binding.aiInput.setText(if (cur.isBlank()) heard else "$cur $heard")
                    binding.aiInput.setSelection(binding.aiInput.text.length)
                }
                listening = false
            }
            override fun onError(error: Int) {
                listening = false
                if (error != android.speech.SpeechRecognizer.ERROR_NO_MATCH) {
                    Toast.makeText(ctx, "Input suara gagal (kode $error).", Toast.LENGTH_SHORT).show()
                }
            }
            override fun onBeginningOfSpeech() {}
            override fun onRmsChanged(rmsdB: Float) {}
            override fun onBufferReceived(buffer: ByteArray?) {}
            override fun onEndOfSpeech() { listening = false }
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

    private fun stopListening() {
        speechRecognizer?.stopListening()
        listening = false
    }

    override fun onDestroyView() {
        speechRecognizer?.destroy()
        speechRecognizer = null
        super.onDestroyView()
        _binding = null
    }

    private fun persist() {
        val s = current ?: return
        s.updatedAt = System.currentTimeMillis()
        if (sessions.none { it.id == s.id }) sessions.add(0, s)
        sessions.sortByDescending { it.updatedAt }
        executor.execute { AiSessionStore.save(requireContext(), sessions) }
    }

    private fun showSettings() {
        val ctx = requireContext()
        val providers = AiProvider.values().toList()
        val layout = LinearLayout(ctx)
        layout.orientation = LinearLayout.VERTICAL
        layout.setPadding(48, 32, 48, 16)
        val providerLabel = TextView(ctx).apply { text = "Provider:" }
        val providerSpinner = android.widget.Spinner(ctx).apply {
            adapter = ArrayAdapter(ctx, android.R.layout.simple_spinner_item, providers.map { it.displayName })
                .also { it.setDropDownViewResource(android.R.layout.simple_spinner_dropdown_item) }
            setSelection(providers.indexOf(AiProvider.fromDisplayName(settings.aiProvider)).coerceAtLeast(0))
        }
        val note = TextView(ctx).apply { textSize = 12f; setTextColor(0xFF888888.toInt()) }
        val baseLabel = TextView(ctx).apply { text = "Base URL (OpenAI-compatible):" }
        val baseInput = EditText(ctx)
        val keyLabel = TextView(ctx).apply { text = "Kunci API:" }
        val keyInput = EditText(ctx).apply {
            inputType = android.text.InputType.TYPE_CLASS_TEXT or android.text.InputType.TYPE_TEXT_VARIATION_PASSWORD
        }
        val modelLabel = TextView(ctx).apply { text = "Model:" }
        val modelInput = EditText(ctx)
        fun selectedProvider(): AiProvider = providers[providerSpinner.selectedItemPosition]
        fun loadFields(provider: AiProvider) {
            baseInput.setText(
                when (provider) {
                    AiProvider.GEMINI -> "https://generativelanguage.googleapis.com/v1beta (generateContent)"
                    AiProvider.CLAUDE -> "https://api.anthropic.com/v1/messages"
                    else -> settings.aiBaseUrlFor(provider)
                }
            )
            baseInput.isEnabled = provider == AiProvider.CUSTOM
            keyInput.setText(SecretStore.get(provider.secretKey) ?: "")
            modelInput.setText(settings.aiModelFor(provider))
            note.text = when (provider) {
                AiProvider.META_API -> "Endpoint tetap api.meta.ai/v1, kunci sendiri. Ember 1.1 gratis di Model API sampai 15 Des 2026 23:59 PT, sesudahnya berbayar per token."
                AiProvider.GEMINI -> "API publik Google (generateContent). Kunci sendiri dari Google AI Studio."
                AiProvider.CLAUDE -> "API publik Anthropic (Messages API, max 2048 token). Kunci sendiri."
                AiProvider.BALITECH -> "Gateway tetap balitechsolution.com/v3 (OpenAI-compatible). Kunci sendiri."
                AiProvider.CHATGPT -> "API publik OpenAI (chat/completions). Kunci sendiri."
                AiProvider.CUSTOM -> "Endpoint OpenAI-compatible buatan Anda (proxy/gateway sendiri)."
            }
        }
        loadFields(selectedProvider())
        providerSpinner.onItemSelectedListener = object : AdapterView.OnItemSelectedListener {
            override fun onItemSelected(parent: AdapterView<*>?, view: View?, position: Int, id: Long) {
                loadFields(providers[position])
            }
            override fun onNothingSelected(parent: AdapterView<*>?) {}
        }
        layout.addView(providerLabel); layout.addView(providerSpinner)
        layout.addView(note)
        layout.addView(baseLabel); layout.addView(baseInput)
        layout.addView(keyLabel); layout.addView(keyInput)
        layout.addView(modelLabel); layout.addView(modelInput)
        val dialog = AlertDialog.Builder(ctx)
            .setTitle("Pengaturan AI")
            .setView(layout)
            .setPositiveButton("Simpan") { _, _ ->
                val provider = selectedProvider()
                settings.aiProvider = provider.displayName
                if (provider == AiProvider.CUSTOM) settings.aiBaseUrl = baseInput.text.toString().trim()
                settings.setAiModelFor(provider, modelInput.text.toString().trim())
                val key = keyInput.text.toString().trim()
                if (key.isNotEmpty()) SecretStore.set(provider.secretKey, key) else SecretStore.delete(provider.secretKey)
                Toast.makeText(ctx, "Pengaturan AI disimpan (${provider.displayName}).", Toast.LENGTH_SHORT).show()
                renderMessages()
            }
            .setNeutralButton("Muat daftar model") { _, _ ->
                val provider = selectedProvider()
                settings.aiProvider = provider.displayName
                if (provider == AiProvider.CUSTOM) settings.aiBaseUrl = baseInput.text.toString().trim()
                val key = keyInput.text.toString().trim()
                if (key.isNotEmpty()) SecretStore.set(provider.secretKey, key)
                executor.execute {
                    val models = AiClient(ctx).listModels()
                    val catalog = provider.catalog.map { it.id }
                    val choices = if (models.isNotEmpty()) models else catalog
                    activity?.runOnUiThread {
                        if (choices.isEmpty()) {
                            Toast.makeText(ctx, "Tidak bisa memuat daftar model — isi model manual.", Toast.LENGTH_SHORT).show()
                        } else {
                            AlertDialog.Builder(ctx)
                                .setTitle("Pilih model (${provider.displayName})")
                                .setItems(choices.toTypedArray()) { _, which ->
                                    modelInput.setText(choices[which])
                                    settings.setAiModelFor(provider, choices[which])
                                    renderMessages()
                                    Toast.makeText(ctx, "Model: " + choices[which], Toast.LENGTH_SHORT).show()
                                }
                                .show()
                        }
                    }
                }
            }
            .setNegativeButton("Batal", null)
            .create()
        dialog.show()
    }
}
