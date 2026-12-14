package com.bangmujer.mjrbrowser

import android.content.Context
import android.os.Handler
import android.os.Looper
import android.view.View
import android.webkit.WebView
import android.widget.Button
import android.widget.EditText
import android.widget.ImageView
import android.widget.LinearLayout
import android.widget.TextView
import android.widget.Toast
import androidx.appcompat.app.AlertDialog
import java.util.concurrent.Executors

/**
 * Alur baca meter Android, Tahap E1 (Batch E).
 *
 * Rangkaian yang NYATA di tahap ini:
 * 1. auto-normal.js (hanya di host inspeksi 10.128.4.218) menampilkan
 *    tombol "Baca meter" kalau `window.MjrMeterOCR` ada. Bridge itu
 *    dipasang/dilepas per halaman oleh [syncBridgeForUrl] — di situs
 *    lain bridge TIDAK ADA dan perilaku halaman tidak berubah.
 * 2. Ketukan tombol mengirim payload JSON (type photo/capture) lewat
 *    `MjrMeterOCR.postMessage` (pola yang sama dengan MjrLog/MjrMedia).
 *    Pesan bridge datang dari thread JS WebView, jadi diteruskan ke
 *    thread utama sebelum dialog ditampilkan.
 * 3. Layar konfirmasi menampilkan 3 kolom fasa + AVG. Pengguna
 *    memeriksa/mengedit, lalu "Isi ke form" — BARU saat itu
 *    `__mjrMeterFill` dievaluasi dengan tepat 3 string hasil aturan
 *    format (MeterFormat). AVG TIDAK PERNAH dikirim ke form: skrip
 *    JS-nya hanya menerima 3 nilai, dan AVG di dialog ini hanya
 *    dipakai untuk cek (atau dilewati kalau tidak ada).
 * 4. Batal / tutup dialog -> `__mjrMeterDone`, tombol "Baca meter"
 *    aktif lagi (dan JS melepas simpanan file asli Gallery Unlock).
 *
 * Yang BELUM ada di tahap ini (jangan diklaim ada):
 * - OCR on-device: MeterOcrEngine.AVAILABLE = false. Kolom fasa
 *   dimulai kosong; pengguna mengetiknya dari display.
 * - Kamera: type=capture membuka dialog yang sama dengan kolom kosong
 *   + catatan. Tidak ada CameraX/pemindai baru di tahap ini.
 * - Fallback AI HANYA lewat ketukan tombol "Baca pakai AI" di dialog,
 *   memakai AiClient Batch A (provider + kunci yang sudah diatur
 *   pengguna di tab AI). Yang dikirim hanya salinan foto di memori
 *   yang diperkecil (MeterPhoto.prepareForAi) — bukan foto asli
 *   utuh, bukan secret apa pun. Tanpa ketukan itu, tidak ada
 *   jaringan yang terjadi dari alur ini.
 *
 * Tambahan tahap E2 (Batch F3, aditif — perilaku E1 di atas dipertahankan):
 * - ML Kit Text Recognition dicoba sebagai pengisi awal kolom (hanya
 *   kalau kolom masih kosong), belum divalidasi di perangkat; baris
 *   Token AI tampil setelah fallback AI hanya kalau provider
 *   melaporkannya; tombol perbaikan koma menawarkan perbaikan letak
 *   koma terkendala AVG tanpa mengubah digit; type=capture mendapat
 *   tombol kamera CameraX (izin harus sudah diberikan lewat jalur
 *   yang sudah ada). RowNet/TFLite dan geometri pita Acrel tetap
 *   BERUTANG — tidak diklaim di sini.
 */
class MeterOcrFlow(
    context: Context,
    // Nonce bridge per WebView (v0.8.7) — diteruskan ke attachMeter
    // supaya pesan meter sah terbawa nonce prelude injeksi.
    private val bridgeNonce: String,
    private val onFill: (MeterRequest, List<String>) -> Unit,
    private val onDone: (MeterRequest) -> Unit
) {
    private val appContext: Context = context.applicationContext
    // Context Activity untuk dialog/Toast (AlertDialog tidak bisa tampil
    // dari applicationContext — token window-nya null). Alur ini hidup
    // selama view BrowserFragment, sama seperti dialog lain di fragment.
    private val uiContext: Context = context
    private val mainHandler = Handler(Looper.getMainLooper())
    private val aiExecutor = Executors.newSingleThreadExecutor()
    private var bridgeAttached = false

    companion object {
        const val INSPECTION_HOST: String = "10.128.4.218"

        /**
         * Benar hanya untuk form inspeksi LAN — konteks Auto Normal saja.
         * Sengaja memakai java.net.URI (murni JVM, tanpa API Android)
         * supaya bisa diuji unit test JVM seperti aturan format.
         */
        fun isInspectionUrl(url: String): Boolean {
            return try {
                java.net.URI(url).host == INSPECTION_HOST
            } catch (_: Exception) {
                false
            }
        }
    }

    /**
     * Pasang bridge hanya di halaman inspeksi; lepas di halaman lain.
     * Dipanggil dari onPageStarted (lepas saat pindah) + onPageFinished
     * (pasang sebelum skrip bersama diinjeksikan) di BrowserFragment.
     * Idempotent: tidak memasang dua kali untuk WebView yang sama.
     */
    fun syncBridgeForUrl(webView: WebView, url: String) {
        if (isInspectionUrl(url)) {
            if (!bridgeAttached) {
                MjrJsBridge.attachMeter(webView, bridgeNonce) { json -> onBridgeMessage(json) }
                bridgeAttached = true
            }
        } else if (bridgeAttached) {
            MjrJsBridge.detachMeter(webView)
            bridgeAttached = false
        }
    }

    /** Terima pesan bridge (thread apa pun) -> konfirmasi di thread utama. */
    fun onBridgeMessage(json: String) {
        val request = MeterRequestParser.parse(json) ?: return
        if (Looper.getMainLooper().thread == Thread.currentThread()) {
            showConfirmation(request)
        } else {
            mainHandler.post { showConfirmation(request) }
        }
    }

    private fun showConfirmation(request: MeterRequest, overridePhotoBytes: ByteArray? = null) {
        val isVoltage = MeterFormat.isVoltageTitle(request.title)
        // Foto hanya di memori: decode data URL, tidak pernah ditulis ke file.
        // overridePhotoBytes = byte hasil capture kamera (tahap E2), juga di memori saja.
        val photoBytes: ByteArray? = overridePhotoBytes
            ?: if (request.type == "photo") MeterPhoto.decodeDataUrl(request.imageDataUrl) else null
        // Pratinjau di memori (sisi <= 800px): dipakai gambar dialog + ML Kit.
        val previewBitmap = if (photoBytes != null) MeterPhoto.previewBitmap(photoBytes) else null

        val ctx = uiContext
        val box = LinearLayout(ctx).apply {
            orientation = LinearLayout.VERTICAL
            setPadding(48, 24, 48, 0)
        }
        val note = TextView(ctx).apply {
            text = if (request.type == "photo") {
                "Tahap E2: ML Kit Text Recognition dicoba pada salinan foto di memori " +
                    "(belum divalidasi di perangkat — periksa angkanya). Foto diterima di memori " +
                    "saja, tidak disimpan. Ketik 3 angka dari display, atau ketuk " +
                    "\"Baca pakai AI\" di bawah (hanya salinan foto yang diperkecil yang dikirim, atas ketukanmu)."
            } else {
                "Ketik 3 angka dari display di bawah, atau ambil foto display dengan " +
                    "tombol kamera (butuh izin kamera yang sudah diberikan). " +
                    "Pilih dulu foto Site Photo di kartu ini lalu ketuk \"Baca meter\" lagi juga bisa."
            }
            setPadding(0, 0, 0, 16)
        }
        box.addView(note)

        // Dibuka ulang dengan foto hasil capture tanpa mengirim __mjrMeterDone
        // ke JS (tombol "Baca meter" harus tetap nonaktif sampai dialog baru selesai).
        var suppressDoneCapture = false
        val cameraButton = Button(ctx).apply {
            text = "Ambil foto dengan kamera (CameraX)"
            visibility = if (request.type == "capture") View.VISIBLE else View.GONE
        }
        box.addView(cameraButton)

        if (photoBytes != null) {
            val preview = previewBitmap
            if (preview != null) {
                box.addView(ImageView(ctx).apply {
                    setImageBitmap(preview)
                    adjustViewBounds = true
                    setPadding(0, 0, 0, 16)
                })
            }
        }

        val mlKitNote = TextView(ctx).apply {
            visibility = View.GONE
            setPadding(0, 0, 0, 16)
        }
        box.addView(mlKitNote)

        fun labelledEdit(label: String, hint: String): EditText {
            box.addView(TextView(ctx).apply { text = label })
            val edit = EditText(ctx).apply {
                this.hint = hint
                inputType = android.text.InputType.TYPE_CLASS_NUMBER or
                    android.text.InputType.TYPE_NUMBER_FLAG_DECIMAL
            }
            box.addView(edit)
            return edit
        }

        val phaseA = labelledEdit("Fasa A", "mis. 88,52")
        val phaseB = labelledEdit("Fasa B", "mis. 88,52")
        val phaseC = labelledEdit("Fasa C", "mis. 88,52")
        // AVG opsional, HANYA untuk cek — tidak pernah diisi ke form.
        val avgEdit = labelledEdit(
            "AVG (opsional — hanya dicek, TIDAK diisi ke form)",
            "kosongkan kalau layar tidak menampilkan AVG"
        )
        val status = TextView(ctx).apply { setPadding(0, 16, 0, 8) }
        box.addView(status)

        // Baris Token AI (tahap E2, port iOS): hanya tampil setelah
        // fallback AI, dan hanya kalau provider melaporkan token.
        val tokenView = TextView(ctx).apply {
            visibility = View.GONE
            setPadding(0, 0, 0, 8)
        }
        box.addView(tokenView)

        // Tombol perbaikan koma (tahap E2): hanya tampil kalau perbaikan
        // letak koma terkendala AVG berhasil; mengetuknya mengisi kolom
        // dengan teks hasil perbaikan (digit tidak diubah).
        var pendingRepair: List<String>? = null
        val repairButton = Button(ctx).apply {
            text = "Pakai perbaikan koma (cocok dengan AVG)"
            visibility = View.GONE
        }
        box.addView(repairButton)

        fun refreshStatus() {
            pendingRepair = null
            repairButton.visibility = View.GONE
            val raw = listOf(
                phaseA.text.toString(), phaseB.text.toString(), phaseC.text.toString()
            )
            val phases = raw.map { MeterFormat.parseDisplayString(it) }
            if (phases.any { it == null }) {
                status.text = "Isi ketiga kolom fasa dengan angka dulu."
                return
            }
            val avgText = avgEdit.text.toString().trim()
            if (avgText.isEmpty()) {
                status.text = "AVG kosong — cek AVG dilewati (layar 3 baris / belum ada pembacaan). " +
                    "Periksa angkanya, lalu isi ke form."
                return
            }
            val avg = MeterFormat.parseDisplayString(avgText)
            if (avg == null) {
                status.text = "AVG bukan angka — cek AVG dilewati."
                return
            }
            // Cek atas nilai PRESISI PENUH, sebelum pemotongan tampil.
            val reading = MeterReading(
                phases = phases.filterNotNull(),
                phaseStrings = raw,
                avg = avg,
                avgString = null,
                status = MeterAvgStatus.UNVERIFIED
            )
            val normalized = MeterFormat.normalized(reading, isVoltage)
            val mean = normalized.phases.sum() / 3.0
            status.text = if (MeterFormat.avgMatches(normalized.phases, avg, raw)) {
                "Cocok dengan AVG ✓ (rata-rata ${MeterFormat.displayString(mean)} = AVG ${MeterFormat.displayString(avg)})."
            } else {
                // Saran perbaikan koma terkendala AVG (tahap E2): hanya
                // saran di layar; tidak ada angka yang diubah diam-diam.
                val repaired = MeterFormat.commaRepair(raw, avg, avgEdit.text.toString().trim())
                if (repaired != null && repaired.texts != raw) {
                    pendingRepair = repaired.texts
                    repairButton.visibility = View.VISIBLE
                    "Rata-rata ${MeterFormat.displayString(mean)} ≠ AVG ${MeterFormat.displayString(avg)} — " +
                        "perbaikan koma cocok dengan AVG ⚠: ${repaired.texts.joinToString(", ")}. " +
                        "Ketuk tombol di bawah untuk memakai perbaikan itu, atau periksa lagi angkanya."
                } else {
                    "Rata-rata ${MeterFormat.displayString(mean)} ≠ AVG ${MeterFormat.displayString(avg)} — periksa lagi angkanya sebelum mengisi."
                }
            }
        }

        val watcher = object : android.text.TextWatcher {
            override fun beforeTextChanged(s: CharSequence?, start: Int, count: Int, after: Int) {}
            override fun onTextChanged(s: CharSequence?, start: Int, before: Int, count: Int) {}
            override fun afterTextChanged(editable: android.text.Editable?) { refreshStatus() }
        }
        phaseA.addTextChangedListener(watcher)
        phaseB.addTextChangedListener(watcher)
        phaseC.addTextChangedListener(watcher)
        avgEdit.addTextChangedListener(watcher)
        refreshStatus()

        repairButton.setOnClickListener {
            val repaired = pendingRepair ?: return@setOnClickListener
            phaseA.setText(repaired[0])
            phaseB.setText(repaired[1])
            phaseC.setText(repaired[2])
            refreshStatus()
        }

        var settled = false
        fun notifyDone() {
            if (!settled) {
                settled = true
                if (!suppressDoneCapture) onDone(request)
            }
        }

        val aiButton = Button(ctx).apply {
            text = "Baca pakai AI (hanya salinan foto diperkecil)"
            visibility = if (photoBytes != null) View.VISIBLE else View.GONE
        }
        box.addView(aiButton)

        val dialog = AlertDialog.Builder(ctx)
            .setTitle("Periksa angka meter${if (isVoltage) " (tegangan)" else ""}")
            .setView(box)
            .setPositiveButton("Isi ke form") { _, _ -> }
            .setNegativeButton("Batal") { _, _ -> notifyDone() }
            .setOnDismissListener { notifyDone() }
            .create()

        aiButton.setOnClickListener {
            if (photoBytes == null) return@setOnClickListener
            aiButton.isEnabled = false
            tokenView.visibility = View.GONE
            status.text = "Meminta AI membaca foto… (provider + kunci dari tab AI.)"
            aiExecutor.execute {
                try {
                    val b64 = MeterPhoto.prepareForAi(photoBytes)
                        ?: throw IllegalStateException("Foto tidak bisa disiapkan untuk AI.")
                    val client = AiClient(appContext)
                    val result = client.chat(
                        history = listOf(
                            AiMessage(role = "user", content = MeterAiResponse.PROMPT)
                        ),
                        attachment = AiAttachment(
                            name = "display.jpg", mime = "image/jpeg", b64 = b64
                        ),
                        systemPrompt = MeterAiResponse.SYSTEM_PROMPT
                    )
                    val rows = MeterAiResponse.parseRows(result.text)
                        ?: throw IllegalStateException(
                            "AI tidak mengembalikan baris angka. Periksa fotonya atau edit manual."
                        )
                    val phases = listOf(rows[0], rows[1], rows[2])
                    if (phases.any { it == null }) {
                        throw IllegalStateException("Ada baris fasa yang tidak terbaca AI. Edit manual nilainya.")
                    }
                    val avg = if (rows.size == 4) rows[3] else null
                    mainHandler.post {
                        phaseA.setText(MeterAiResponse.formatAiNumber(phases[0]!!))
                        phaseB.setText(MeterAiResponse.formatAiNumber(phases[1]!!))
                        phaseC.setText(MeterAiResponse.formatAiNumber(phases[2]!!))
                        if (avg != null) avgEdit.setText(MeterAiResponse.formatAiNumber(avg))
                        // Baris Token AI: hanya angka yang dilaporkan
                        // provider (tidak pernah ditebak); sembunyi kalau
                        // provider tidak melaporkannya.
                        val caption = MeterTokenCaption.caption(
                            result.promptTokens,
                            result.completionTokens,
                            result.thinkingTokens
                        )
                        if (caption != null) {
                            tokenView.text = caption
                            tokenView.visibility = View.VISIBLE
                        } else {
                            tokenView.visibility = View.GONE
                        }
                        aiButton.isEnabled = true
                        refreshStatus()
                    }
                } catch (e: Exception) {
                    // Pesan error tidak pernah memuat kunci/secret — hanya
                    // pesan AiClient (kode + 200 karakter awal respons).
                    val msg = (e.message ?: "Gagal membaca pakai AI.").take(200)
                    mainHandler.post {
                        aiButton.isEnabled = true
                        status.text = msg
                    }
                }
            }
        }

        try {
            dialog.show()
        } catch (_: Exception) {
            // Jendela tidak tersedia (mis. fragment sudah pergi):
            // kembalikan tombol JS supaya tidak macet nonaktif.
            notifyDone()
            return
        }

        // Kamera (tahap E2): hanya untuk type=capture; hasil capture
        // membuka konfirmasi ulang dengan foto itu, tanpa __mjrMeterDone.
        cameraButton.setOnClickListener {
            if (!MeterCameraCapture.canAttempt(ctx)) {
                Toast.makeText(
                    ctx,
                    "Izin kamera belum diberikan — izinkan kamera (mis. lewat Pindai QR), lalu coba lagi.",
                    Toast.LENGTH_LONG
                ).show()
                return@setOnClickListener
            }
            MeterCameraCapture.show(
                ctx,
                onPhoto = { bytes ->
                    suppressDoneCapture = true
                    try {
                        dialog.dismiss()
                    } catch (_: Exception) {
                    }
                    showConfirmation(request.copy(type = "photo"), bytes)
                },
                onUnavailable = {
                    // Tetap di dialog manual yang sudah ada.
                }
            )
        }

        // ML Kit (tahap E2, belum divalidasi di perangkat): coba isi
        // awal kolom dari salinan pratinjau di memori; hanya kalau
        // kolom masih kosong dan dialog masih tampil.
        if (previewBitmap != null) {
            MeterMlKitReader.read(previewBitmap, isVoltage) { reading ->
                if (!dialog.isShowing) return@read
                if (reading == null) return@read
                if (phaseA.text.isNotEmpty() || phaseB.text.isNotEmpty() || phaseC.text.isNotEmpty()) {
                    return@read
                }
                val strings = reading.phaseStrings
                if (strings.size != 3) return@read
                phaseA.setText(strings[0])
                phaseB.setText(strings[1])
                phaseC.setText(strings[2])
                if (reading.avgString != null && avgEdit.text.isEmpty()) {
                    avgEdit.setText(reading.avgString)
                }
                mlKitNote.text = "Dibaca ML Kit (teks Latin umum, belum divalidasi di perangkat) — " +
                    "periksa angkanya sebelum mengisi ke form."
                mlKitNote.visibility = View.VISIBLE
                refreshStatus()
            }
        }
        dialog.getButton(AlertDialog.BUTTON_POSITIVE).setOnClickListener {
            val raw = listOf(
                phaseA.text.toString(), phaseB.text.toString(), phaseC.text.toString()
            )
            val phases = raw.map { MeterFormat.parseDisplayString(it) }
            if (phases.any { it == null }) {
                Toast.makeText(ctx, "Isi ketiga kolom fasa dengan angka.", Toast.LENGTH_SHORT).show()
                return@setOnClickListener
            }
            val avg = MeterFormat.parseDisplayString(avgEdit.text.toString())
            val reading = MeterReading(
                phases = phases.filterNotNull(),
                phaseStrings = raw,
                avg = avg,
                avgString = null,
                status = MeterAvgStatus.UNVERIFIED
            )
            val values = MeterFormat.fillStrings(reading, isVoltage)
            if (values.size != 3) {
                Toast.makeText(ctx, "Angka tidak bisa diformat — periksa lagi.", Toast.LENGTH_SHORT).show()
                return@setOnClickListener
            }
            settled = true
            dialog.dismiss()
            onFill(request, values)
        }
    }
}
