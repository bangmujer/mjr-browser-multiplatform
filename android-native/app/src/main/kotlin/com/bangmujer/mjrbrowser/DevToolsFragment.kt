package com.bangmujer.mjrbrowser

import android.content.ClipData
import android.content.ClipboardManager
import android.content.Context
import android.graphics.Typeface
import android.os.Bundle
import android.view.LayoutInflater
import android.view.View
import android.view.ViewGroup
import android.widget.Button
import android.widget.LinearLayout
import android.widget.ScrollView
import android.widget.TextView
import android.widget.Toast
import androidx.fragment.app.Fragment
import com.bangmujer.mjrbrowser.databinding.FragmentDevtoolsBinding
import com.google.android.material.bottomsheet.BottomSheetDialog
import org.json.JSONObject
import java.util.concurrent.Executors

/**
 * DevTools penuh (Batch C, port iOS DevToolsView): Console + REPL,
 * Elements (tap-to-inspect), Network (daftar + detail + resource),
 * Storage (dump + hapus). Data dari devtools-bridge.js lewat channel
 * MjrDevTools → DevToolsStore (per tab aktif). Baris console bisa
 * diketuk untuk sheet detail (Item F4, port iOS v1.2.85).
 *
 * Eval JS harus dari thread latar (BrowserFragment.evalPageJs mengembalikan
 * "" kalau dipanggil di thread UI) — semua eval di sini lewat executor.
 */
class DevToolsFragment : Fragment() {
    private var _binding: FragmentDevtoolsBinding? = null
    private val binding get() = _binding!!
    private val executor = Executors.newSingleThreadExecutor()

    override fun onCreateView(inflater: LayoutInflater, container: ViewGroup?, savedInstanceState: Bundle?): View {
        _binding = FragmentDevtoolsBinding.inflate(inflater, container, false)
        DevToolsStore.onChanged = { tabId ->
            activity?.runOnUiThread {
                val browser = (activity as? MainActivity)?.browserFragment()
                if (browser != null && browser.activeTabId() == tabId) refresh()
            }
        }
        binding.replRunButton.setOnClickListener { runRepl() }
        binding.clearConsoleButton.setOnClickListener {
            val browser = (activity as? MainActivity)?.browserFragment() ?: return@setOnClickListener
            DevToolsStore.clearTab(browser.activeTabId())
            refresh()
        }
        binding.inspectStartButton.setOnClickListener {
            evalInActiveTab("devtools-inspect-start.js") { _ ->
                requireActivity().runOnUiThread { binding.replOutput.setText("Mode inspect aktif — klik elemen di halaman.") }
            }
        }
        binding.inspectStopButton.setOnClickListener {
            evalInActiveTab("devtools-inspect-stop.js") { _ ->
                requireActivity().runOnUiThread { binding.replOutput.setText("Inspect berhenti.") }
            }
        }
        binding.loadResourcesButton.setOnClickListener {
            evalInActiveTab("devtools-resources.js") { json ->
                val browser = (activity as? MainActivity)?.browserFragment() ?: return@evalInActiveTab
                DevToolsStore.setResources(browser.activeTabId(), DevToolsStore.parseResources(json))
            }
        }
        binding.loadStorageButton.setOnClickListener {
            evalInActiveTab("devtools-storage.js") { json ->
                val browser = (activity as? MainActivity)?.browserFragment() ?: return@evalInActiveTab
                DevToolsStore.setStorage(browser.activeTabId(), DevToolsStore.parseStorage(json))
            }
        }
        binding.clearStorageButton.setOnClickListener {
            evalScript("try{localStorage.clear();sessionStorage.clear();}catch(e){} 'dihapus';") { _ ->
                val browser = (activity as? MainActivity)?.browserFragment() ?: return@evalScript
                DevToolsStore.setStorage(browser.activeTabId(), DevStorageDump("", emptyMap(), emptyMap()))
            }
        }
        binding.loadPageInfoButton.setOnClickListener {
            evalInActiveTab("devtools-pageinfo.js") { json ->
                val browser = (activity as? MainActivity)?.browserFragment() ?: return@evalInActiveTab
                DevToolsStore.setPageInfo(browser.activeTabId(), json)
            }
        }
        refresh()
        return binding.root
    }

    override fun onDestroyView() {
        super.onDestroyView()
        DevToolsStore.onChanged = null
        _binding = null
        executor.shutdown()
    }

    private fun browser(): BrowserFragment? = (activity as? MainActivity)?.browserFragment()

    /** Eval file JS on-demand dari assets di tab aktif (thread latar). */
    private fun evalInActiveTab(assetFile: String, onResult: (String) -> Unit) {
        executor.execute {
            val script = try {
                requireContext().assets.open(assetFile).bufferedReader().use { it.readText() }
            } catch (_: Exception) {
                ""
            }
            if (script.isEmpty()) return@execute
            val result = browser()?.evalPageJs(script) ?: ""
            onResult(result)
        }
    }

    /** Eval skrip mentah di tab aktif (thread latar). */
    private fun evalScript(script: String, onResult: (String) -> Unit) {
        executor.execute {
            val result = browser()?.evalPageJs(script) ?: ""
            onResult(result)
        }
    }

    private fun runRepl() {
        val code = binding.replInput.text.toString()
        if (code.isBlank()) return
        val wrapped = "(function(){ try { var r = eval(" + JSONObject.quote(code) + "); " +
            "if (r === undefined) return 'undefined'; if (typeof r === 'function') return '[function ' + (r.name||'') + ']'; " +
            "try { return JSON.stringify(r); } catch(e) { return String(r); } } catch(e) { return 'Error: ' + e.message; } })()"
        evalScript(wrapped) { result ->
            requireActivity().runOnUiThread {
                binding.replOutput.setText(if (result.length > 8000) result.take(8000) + "\n…(dipotong)" else result)
            }
        }
    }

    private fun refresh() {
        val browser = browser() ?: return
        val tabId = browser.activeTabId()
        val store = DevToolsStore
        val timeFmt = java.text.SimpleDateFormat("HH:mm:ss", java.util.Locale.getDefault())
        val entries = DevToolsLog.recent(tabId)
        binding.consoleView.setText(
            entries.joinToString("\n") { e ->
                val time = timeFmt.format(java.util.Date(e.timeMs))
                "[$time] [${e.level}] ${e.text}"
            })
        // Item F4: baris console yang bisa diketuk → sheet detail.
        // Teks barisnya sama persis dengan baris di consoleView di atas.
        binding.consoleList.removeAllViews()
        for (e in entries) {
            val row = Button(requireContext())
            val time = timeFmt.format(java.util.Date(e.timeMs))
            row.text = "[$time] [${e.level}] ${e.text}"
            row.textAlignment = View.TEXT_ALIGNMENT_TEXT_START
            row.setOnClickListener { showConsoleDetail(e) }
            binding.consoleList.addView(row)
        }
        val el = store.inspected(tabId)
        binding.inspectInfo.text = if (el == null) {
            "Belum ada elemen yang dipilih."
        } else {
            "<${el.tag}> id=\"${el.id}\" class=\"${el.classes}\"\n${el.rect}\nTeks: ${el.text}\n" +
                "Style: ${el.style.entries.joinToString(", ") { "${it.key}: ${it.value}" }}\nHTML: ${el.html}"
        }
        binding.networkList.removeAllViews()
        for (n in store.network(tabId)) {
            val row = Button(requireContext())
            row.text = "${n.method} ${n.status} ${n.url} (${n.durationMs} ms)"
            row.textAlignment = View.TEXT_ALIGNMENT_TEXT_START
            row.setOnClickListener { showNetDetail(n) }
            binding.networkList.addView(row)
        }
        binding.resourceList.removeAllViews()
        for (r in store.resources(tabId)) {
            val row = TextView(requireContext())
            row.text = "${r.type} ${r.name} (${r.duration} ms, ${r.size} B)"
            binding.resourceList.addView(row)
        }
        val dump = store.storage(tabId)
        binding.storageView.setText(if (dump == null) {
            "Belum dimuat — klik \"Muat storage\"."
        } else {
            "Cookie: ${dump.cookie}\n\nlocalStorage:\n" +
                dump.local.entries.joinToString("\n") { "${it.key} = ${it.value}" } +
                "\n\nsessionStorage:\n" + dump.session.entries.joinToString("\n") { "${it.key} = ${it.value}" }
        })
        binding.pageInfoText.text = store.pageInfo(tabId)?.let { "Info halaman: $it" } ?: ""
    }

    /**
     * Sheet detail console (Item F4, padanan Android untuk sheet iOS
     * ConsoleDetailView): pesan lengkap + sumber file:baris:kolom +
     * stack, hanya yang benar-benar dilaporkan bridge — sisanya tertulis
     * "Tidak tersedia" di dalam teks detail (lihat ConsoleDetail).
     * Teks bisa diseleksi/dicopy; tombol Salin menyalin seluruh detail.
     */
    private fun showConsoleDetail(e: DevToolsLog.Entry) {
        val ctx = requireContext()
        val detail = ConsoleDetail.formatDetail(e)
        val density = ctx.resources.displayMetrics.density
        val pad = (16 * density).toInt()
        val dialog = BottomSheetDialog(ctx)
        val column = LinearLayout(ctx).apply {
            orientation = LinearLayout.VERTICAL
            setPadding(pad, pad, pad, pad)
        }
        val title = TextView(ctx).apply {
            text = "Detail console"
            textSize = 18f
            setTypeface(typeface, Typeface.BOLD)
        }
        val body = TextView(ctx).apply {
            text = detail
            typeface = Typeface.MONOSPACE
            setTextIsSelectable(true)
            setPadding(0, (8 * density).toInt(), 0, (8 * density).toInt())
        }
        val buttons = LinearLayout(ctx).apply { orientation = LinearLayout.HORIZONTAL }
        val copyButton = Button(ctx).apply {
            text = "Salin detail"
            setOnClickListener {
                try {
                    val cm = ctx.getSystemService(Context.CLIPBOARD_SERVICE) as ClipboardManager
                    cm.setPrimaryClip(ClipData.newPlainText("detail console", detail))
                    Toast.makeText(ctx, "Detail disalin", Toast.LENGTH_SHORT).show()
                } catch (_: Exception) {
                    // Clipboard tidak tersedia — detail tetap bisa diseleksi.
                }
            }
        }
        val closeButton = Button(ctx).apply {
            text = "Tutup"
            setOnClickListener { dialog.dismiss() }
        }
        buttons.addView(copyButton)
        buttons.addView(closeButton)
        column.addView(title)
        column.addView(body)
        column.addView(buttons)
        val scroll = ScrollView(ctx).apply { addView(column) }
        dialog.setContentView(scroll)
        dialog.show()
    }

    private fun showNetDetail(n: DevNetworkEntry) {
        val sb = StringBuilder()
        sb.appendLine("${n.method} ${n.url}")
        sb.appendLine("Status: ${n.status} • ${n.durationMs} ms • ${n.mimeType}")
        sb.appendLine("Request headers:")
        for ((k, v) in n.requestHeaders) sb.appendLine("  $k: $v")
        if (n.requestBody.isNotEmpty()) sb.appendLine("Request body:\n" + n.requestBody.take(4000))
        sb.appendLine("Response headers:")
        for ((k, v) in n.responseHeaders) sb.appendLine("  $k: $v")
        if (n.responseBody.isNotEmpty()) sb.appendLine("Response body:\n" + n.responseBody.take(8000))
        binding.networkDetail.setText(sb.toString())
    }
}
