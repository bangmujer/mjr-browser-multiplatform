package com.bangmujer.mjrbrowser

import android.graphics.Bitmap
import android.graphics.BitmapFactory
import android.util.Base64
import org.json.JSONArray
import org.json.JSONObject
import java.io.ByteArrayOutputStream
import java.util.Locale

/**
 * Tahap E1 — BACA METER DI ANDROID, TAHAP JUJUR (bukan port RowNet).
 *
 * Keadaan yang sebenarnya:
 * - iOS membaca display dengan RowNet v9 (CRNN CoreML) + Vision
 *   second opinion + cek AVG. Android TIDAK punya model itu, dan
 *   file model CoreML TIDAK BOLEH disalin ke repo ini.
 * - Tidak ada dependensi ML Kit Text Recognition di build.gradle.kts,
 *   dan tidak ada TFLite/ONNX. Menambahkannya tanpa bisa mengompilasi
 *   di sini (tidak ada JDK/Android SDK di VM ini) berisiko mematahkan
 *   build — jadi tahap ini TIDAK menambah dependensi apa pun.
 * - Karena itu `MeterOcrEngine.AVAILABLE` = false dan `read()` selalu
 *   mengembalikan null. Alur di MeterOcrFlow tetap jalan lewat
 *   konfirmasi manual (pengguna mengetik 3 angka, aturan format +
 *   cek AVG diterapkan) atau fallback AI lewat ketukan pengguna.
 * - JANGAN pernah mengklaim akurasi CRNN/RowNet untuk build Android
 *   ini. Tahap berikutnya (E2) adalah menambah ML Kit Text Recognition
 *   atau model on-device yang benar-benar dikonversi + divalidasi,
 *   lalu membuktikannya di perangkat — bukan tahap ini.
 *
 * Aturan foto asli (dipertahankan dari iOS):
 * - Foto bukti TIDAK PERNAH diubah. Preprocessing/pengecilan hanya
 *   pada SALINAN di memori (MeterPhoto). Alur upload halaman tidak
 *   disentuh sama sekali — bridge ini hanya membaca data URL yang
 *   dikirim script halaman, tidak menulis file apa pun.
 * - Layar 3 baris (mis. Acrel, tanpa baris AVG): dibaca tepat 3 baris
 *   yang ada; cek AVG DILEWATI (bukan gagal). Masalah geometri parser
 *   iOS yang memaksa 4 pita pada layar 3 baris TIDAK diklaim selesai
 *   di sini — Android memang tidak memakai parser pita itu.
 */

/** Mesin pembaca on-device — STUB tahap E1, sengaja belum tersedia. */
object MeterOcrEngine {
    /** False selama belum ada mesin OCR on-device yang nyata di build ini. */
    const val AVAILABLE: Boolean = false

    /**
     * Selalu null di tahap E1. Signature dipertahankan untuk tahap E2:
     * implementasi nyata nanti mengembalikan MeterReading (3 fasa +
     * AVG opsional) atau null kalau tidak ada angka yang terbaca.
     * `imageBytes` adalah byte foto ASLI (tidak diubah di sini).
     */
    fun read(imageBytes: ByteArray, isVoltage: Boolean): MeterReading? {
        @Suppress("UNUSED_PARAMETER")
        val unused = isVoltage
        @Suppress("UNUSED_VARIABLE")
        val bytes = imageBytes
        return null
    }
}

/** Foto bukti: decode + salinan di memori saja, tidak pernah menulis file. */
object MeterPhoto {

    /**
     * Decode data URL gambar ("data:image/...;base64,...") menjadi byte.
     * Mengembalikan null untuk bentuk lain. Byte hasil adalah byte
     * foto apa adanya — pemanggil tidak boleh menimpa/mengubahnya.
     */
    fun decodeDataUrl(dataUrl: String?): ByteArray? {
        if (dataUrl == null) return null
        val prefix = "data:image/"
        if (!dataUrl.startsWith(prefix)) return null
        val comma = dataUrl.indexOf(',')
        if (comma < 0) return null
        val header = dataUrl.substring(0, comma)
        if (!header.contains(";base64")) return null
        val encoded = dataUrl.substring(comma + 1)
        return try {
            Base64.decode(encoded, Base64.DEFAULT)
        } catch (_: Exception) {
            // Fallback murni-JVM (unit test memakai stub android.jar):
            // di perangkat nyata cabang android di atas yang jalan.
            try {
                java.util.Base64.getDecoder().decode(encoded)
            } catch (_: Exception) {
                null
            }
        }
    }

    /**
     * Salinan di memori untuk fallback AI: decode byte asli, perkecil
     * ke sisi terpanjang <= 1200px, encode ulang JPEG q85, kembalikan
     * base64-nya. Byte ASLI tidak disentuh.
     *
     * JUJUR: ini BUKAN crop display — deteksi persegi display belum
     * ada di Android, jadi yang dikirim adalah foto utuh yang
     * diperkecil, seperti lampiran gambar AiClient (<=1600px).
     * Hanya dipanggil setelah pengguna mengetuk tombol AI.
     */
    fun prepareForAi(originalBytes: ByteArray): String? {
        return try {
            val bmp = BitmapFactory.decodeByteArray(originalBytes, 0, originalBytes.size)
                ?: return null
            val maxSide = maxOf(bmp.width, bmp.height)
            val scaled = if (maxSide > 1200) {
                val scale = 1200.0 / maxSide
                Bitmap.createScaledBitmap(
                    bmp, (bmp.width * scale).toInt(), (bmp.height * scale).toInt(), true
                )
            } else bmp
            val out = ByteArrayOutputStream()
            scaled.compress(Bitmap.CompressFormat.JPEG, 85, out)
            // Kedua bitmap adalah salinan decode di memori; byte asli
            // (di tangan pemanggil) tidak berubah.
            if (scaled !== bmp) {
                scaled.recycle()
                bmp.recycle()
            }
            Base64.encodeToString(out.toByteArray(), Base64.NO_WRAP)
        } catch (_: Exception) {
            null
        }
    }

    /** Pratinjau kecil di memori untuk layar konfirmasi (sisi <= 800px). */
    fun previewBitmap(originalBytes: ByteArray): Bitmap? {
        return try {
            val bounds = BitmapFactory.Options().apply { inJustDecodeBounds = true }
            BitmapFactory.decodeByteArray(originalBytes, 0, originalBytes.size, bounds)
            if (bounds.outWidth <= 0 || bounds.outHeight <= 0) return null
            var sample = 1
            while (maxOf(bounds.outWidth, bounds.outHeight) / sample > 800) sample *= 2
            val opts = BitmapFactory.Options().apply { inSampleSize = sample }
            BitmapFactory.decodeByteArray(originalBytes, 0, originalBytes.size, opts)
        } catch (_: Exception) {
            null
        }
    }
}

/** Payload dari auto-normal.js (window.MjrMeterOCR.postMessage). */
data class MeterRequest(
    val itemId: String,
    val cardIndex: Int,
    /** "photo" (foto Site Photo sudah ada) atau "capture" (minta kamera). */
    val type: String,
    val title: String,
    /** Data URL foto, hanya untuk type=photo; null untuk capture. */
    val imageDataUrl: String?
)

object MeterRequestParser {
    /** Parse JSON string dari bridge. Null kalau bentuknya tidak dikenal. */
    fun parse(json: String): MeterRequest? {
        return try {
            val o = JSONObject(json)
            val type = o.optString("type", "")
            if (type != "photo" && type != "capture") return null
            MeterRequest(
                itemId = o.optString("itemId", ""),
                cardIndex = o.optInt("cardIndex", -1),
                type = type,
                title = o.optString("title", ""),
                imageDataUrl = if (o.has("image")) o.optString("image").takeIf { it.isNotEmpty() } else null
            )
        } catch (_: Exception) {
            null
        }
    }
}

/** Skrip isi/batal untuk __mjrMeterFill / __mjrMeterDone (auto-normal.js). */
object MeterFillScript {

    /** Panggil __mjrMeterFill(itemId, cardIndex, [3 string]) — HANYA 3 nilai fasa, AVG tidak pernah ikut. */
    fun buildFillScript(request: MeterRequest, values: List<String>): String {
        require(values.size == 3) { "Isi meter harus tepat 3 nilai fasa." }
        val arr = JSONArray()
        for (v in values) arr.put(v)
        return "if(window.__mjrMeterFill){window.__mjrMeterFill(" +
            JSONObject.quote(request.itemId) + "," + request.cardIndex + "," + arr.toString() + ");}"
    }

    /** Panggil __mjrMeterDone(itemId, cardIndex) — tombol aktif lagi, simpanan file asli dilepas JS. */
    fun buildDoneScript(request: MeterRequest): String {
        return "if(window.__mjrMeterDone){window.__mjrMeterDone(" +
            JSONObject.quote(request.itemId) + "," + request.cardIndex + ");}"
    }
}

/** Jawaban JSON fallback AI ("rows": [fasa1, fasa2, fasa3, avg?]). */
object MeterAiResponse {

    /**
     * Prompt yang dikirim ke AI (diadaptasi dari prompt iOS, tanpa
     * asumsi 4 baris — layar 3 baris tanpa AVG diterima).
     */
    const val PROMPT: String =
        "Baca display meter listrik di foto ini. Display menunjukkan 3 nilai fasa (baris 1-3) " +
            "dan kadang 1 nilai AVG (baris 4). Kembalikan HANYA JSON ini, tanpa teks lain: " +
            "{\"rows\": [nilai1, nilai2, nilai3, nilaiAVG]}. " +
            "Angka desimal pakai titik (contoh 88.52). Jangan sertakan satuan. " +
            "Kalau tidak ada baris AVG, kembalikan hanya 3 nilai. " +
            "Kalau ada baris yang tidak terbaca, isi null untuk baris itu."

    const val SYSTEM_PROMPT: String =
        "Kamu pembaca display meter. Jawab HANYA dengan JSON yang diminta, tanpa penjelasan."

    /**
     * Ambil objek JSON pertama dari jawaban (toleran pagar kode markdown),
     * terima angka maupun string angka. Mengembalikan 3 nilai (tanpa AVG)
     * atau 4 nilai (dengan AVG); null kalau bentuknya tidak bisa dipakai.
     * Baris null di tengah daftar fasa membuat hasil tidak bisa dipakai
     * (pemanggil yang memutuskan) — di sini null dipertahankan apa adanya.
     */
    fun parseRows(text: String): List<Double?>? {
        val start = text.indexOf('{')
        val end = text.lastIndexOf('}')
        if (start < 0 || end <= start) return null
        return try {
            val obj = JSONObject(text.substring(start, end + 1))
            val rows = obj.optJSONArray("rows") ?: return null
            if (rows.length() != 3 && rows.length() != 4) return null
            val out = mutableListOf<Double?>()
            for (i in 0 until rows.length()) {
                out.add(numberOrNull(rows.opt(i)))
            }
            out
        } catch (_: Exception) {
            null
        }
    }

    private fun numberOrNull(v: Any?): Double? {
        if (v == null || v === JSONObject.NULL) return null
        if (v is Number) {
            val d = v.toDouble()
            return if (d.isFinite()) d else null
        }
        if (v is String) return MeterFormat.parseDisplayString(v)
        return null
    }

    /** Format angka hasil AI untuk kolom edit (koma, tanpa nol ekor: 229,6 / 88,52 / 229). */
    fun formatAiNumber(value: Double): String {
        val s = String.format(Locale.US, "%.3f", value).trimEnd('0').trimEnd('.')
        return s.replace(".", ",")
    }
}
