package com.bangmujer.mjrbrowser

import android.graphics.Bitmap
import com.google.mlkit.vision.common.InputImage
import com.google.mlkit.vision.text.TextRecognition
import com.google.mlkit.vision.text.latin.TextRecognizerOptions

/**
 * Pembaca teks on-device tahap E2 — ML Kit Text Recognition (model
 * Latin yang dibundel, `com.google.mlkit:text-recognition:16.0.1`,
 * pola dependensi yang sama dengan barcode ML Kit yang sudah ada).
 *
 * JUJUR — belum divalidasi di perangkat, jangan klaim OCR jalan:
 * - Dependensi ditambah di tahap ini dan pembaca ini DIWIRE ke layar
 *   konfirmasi sebagai pengisi awal kolom (hanya kalau kolom masih
 *   kosong), TAPI belum ada satu pun foto display nyata yang dibuktikan
 *   terbaca benar di perangkat. Layar konfirmasi + cek AVG tetap menjadi
 *   penjaga: angka yang salah urutan/salah baca harus dikoreksi manual
 *   sebelum "Isi ke form".
 * - Ini BUKAN RowNet/CRNN iOS: tidak ada model 7-segmen, tidak ada
 *   bobot CoreML yang disalin, tidak ada klaim akurasi. ML Kit membaca
 *   teks Latin umum; digit 7-segmen, ghosting, dan koma yang bergeser
 *   ditangani sebatas parser baris ([MeterTextLines]) + perbaikan koma
 *   terkendala AVG ([MeterFormat.commaRepair]).
 * - Tidak ada geometri pita: urutan baris mengikuti urutan ML Kit.
 *   Layar 3 baris (Acrel) dibaca sebagai 3 baris pertama; cek AVG
 *   dilewati kalau tidak ada baris ke-4. Geometri Acrel BERUTANG.
 * - Foto asli tidak pernah diubah: yang dibaca adalah bitmap salinan
 *   pratinjau di memori (sisi <= 800px) dari byte foto yang diterima
 *   bridge; byte aslinya tidak disentuh dan tidak ditulis ke file.
 * - Callback [onResult] berjalan di thread utama (perilaku default
 *   Task ML Kit). Null berarti tidak ada 3 baris angka yang bisa
 *   dipakai — pemanggil membiarkan kolom kosong untuk ketikan manual.
 *
 * `MeterOcrEngine` (stub sinkron tahap E1) sengaja TIDAK diubah:
 * jalur ini asinkron dan hidup berdampingan dengannya, supaya tidak
 * ada signature lama yang berubah dan tidak ada test lama yang patah.
 */
object MeterMlKitReader {

    /**
     * Baca bitmap salinan di memori. Hasil sudah melewati perbaikan
     * koma terkendala AVG (kalau AVG terbaca) + aturan format
     * [MeterFormat.normalized]; AVG tetap hanya untuk cek, tidak
     * pernah menjadi nilai isi (hanya 3 phaseStrings yang dipakai).
     */
    fun read(bitmap: Bitmap, isVoltage: Boolean, onResult: (MeterReading?) -> Unit) {
        try {
            val recognizer = TextRecognition.getClient(TextRecognizerOptions.DEFAULT_OPTIONS)
            val image = InputImage.fromBitmap(bitmap, 0)
            recognizer.process(image)
                .addOnSuccessListener { visionText ->
                    try {
                        val lines = visionText.textBlocks.flatMap { block ->
                            block.lines.map { it.text }
                        }
                        val raw = MeterTextLines.toReading(lines)
                        val reading = raw?.let { MeterFormat.withCommaRepair(it, isVoltage) }
                        onResult(reading)
                    } catch (_: Exception) {
                        onResult(null)
                    } finally {
                        try {
                            recognizer.close()
                        } catch (_: Exception) {
                        }
                    }
                }
                .addOnFailureListener {
                    try {
                        recognizer.close()
                    } catch (_: Exception) {
                    }
                    onResult(null)
                }
        } catch (_: Exception) {
            onResult(null)
        }
    }
}
