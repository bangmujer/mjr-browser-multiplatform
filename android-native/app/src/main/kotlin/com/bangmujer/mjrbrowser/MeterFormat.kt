package com.bangmujer.mjrbrowser

import java.util.Locale
import kotlin.math.abs
import kotlin.math.pow

/**
 * Aturan format baca meter — port PURE (tanpa API Android) dari
 * `MeterReading` di MeterOCR.swift iOS, supaya bisa diuji di JVM.
 *
 * Tahap E1: HANYA aturan format + cek AVG di sini. Tidak ada mesin
 * OCR di file ini, tidak ada model, tidak ada angka akurasi.
 * Pembacaan on-device (RowNet/CoreML di iOS) TIDAK di-port — lihat
 * MeterOcr.kt. Nilai yang diisi ke form SELALU lewat layar konfirmasi
 * (MeterOcrFlow) dan SELALU hanya 3 nilai fasa; AVG tidak pernah diisi.
 *
 * Perilaku yang dipertahankan persis dari iOS:
 * - Tegangan: hanya 3 digit pertama tiap baris; AVG dihapus
 *   (baris ke-4 kartu tegangan adalah Hz, bukan AVG).
 * - Arus: nol depan dibuang ("031,9" -> "31,9"; "0,5" tetap "0,5"),
 *   titik diterima sebagai pemisah desimal, lalu disamakan ke koma.
 * - Arus yang bagian integer-nya >= 3 digit ("954,6") hanya 3 digit
 *   depan yang DITAMPILKAN/DIISI, tanpa koma/desimal — TAPI nilai
 *   presisi penuhnya tetap dipakai untuk cek AVG. String tanpa
 *   pemisah ("1056", koma hilang di bacaan) TIDAK dipotong, supaya
 *   dikoreksi manual, bukan diam-diam jadi angka yang tampak meyakinkan.
 * - Cek AVG memakai toleransi resolusi tampil (avgTolerance), seperti
 *   correctedPhases iOS; jalur AI iOS memakai toleransi tetap 0,02
 *   (avgMatchesStrict di sini).
 */
enum class MeterAvgStatus {
    MATCHED,
    UNVERIFIED
}

data class MeterReading(
    val phases: List<Double>,
    val phaseStrings: List<String>,
    val avg: Double?,
    val avgString: String?,
    val status: MeterAvgStatus
)

object MeterFormat {

    /** Angka dari string tampilan (koma atau titik diterima). */
    fun parseDisplayString(s: String): Double? {
        val t = s.trim().replace(",", ".")
        if (t.isEmpty()) return null
        return t.toDoubleOrNull()?.takeIf { it.isFinite() }
    }

    /** Judul kartu tegangan? (Cina/Indonesia/Inggris). */
    fun isVoltageTitle(title: String): Boolean {
        val t = title.lowercase(Locale.US)
        return t.contains("电压") || t.contains("tegangan") || t.contains("voltage")
    }

    /** Jumlah desimal pada string tampilan ("88,52" -> 2, "229" -> 0). */
    fun decimalsOf(text: String): Int {
        val sep = text.indexOfFirst { it == ',' || it == '.' }
        if (sep < 0) return 0
        return text.length - sep - 1
    }

    /**
     * Toleransi cek AVG, mengikuti resolusi tampil meter: 2 desimal
     * -> 0,02; 3 desimal (kA) -> 0,002; 1 desimal -> 0,2.
     * Dibatasi 0,002...0,2. Port avgTolerance iOS.
     */
    fun avgTolerance(phaseTexts: List<String>): Double {
        val d = phaseTexts.maxOfOrNull { decimalsOf(it) } ?: 2
        return minOf(0.2, maxOf(0.002, 0.02 * 10.0.pow((2 - d).toDouble())))
    }

    /** Format tampil meter: dua desimal, pemisah koma (88,52). Port displayString iOS (tanpa argumen decimals). */
    fun displayString(value: Double): String =
        String.format(Locale.US, "%.2f", value).replace(".", ",")

    /** Format tampil dengan jumlah desimal tertentu ("1,093"). Port displayString(_:decimals:) iOS. */
    fun displayString(value: Double, decimals: Int): String =
        String.format(Locale.US, "%.${maxOf(0, decimals)}f", value).replace(".", ",")

    /**
     * "031,9" -> "31,9"; "031.9" -> "31,9"; "0,5" tetap "0,5".
     * Port stripLeadingZero iOS.
     */
    fun stripLeadingZero(text: String): String {
        val t = text.replace(".", ",")
        val sep = t.indexOf(',')
        if (sep < 0) {
            val digits = t.filter { it.isDigit() }
            val stripped = digits.dropWhile { it == '0' }
            return if (stripped.isEmpty()) "0" else stripped
        }
        val intPart = t.substring(0, sep)
        val fracPart = t.substring(sep + 1)
        val strippedInt = intPart.dropWhile { it == '0' }
        val head = if (strippedInt.isEmpty()) "0" else strippedInt
        return "$head,$fracPart"
    }

    /**
     * Terapkan aturan tampil per jenis kartu (port normalized iOS).
     * Dipanggil setelah mesin/pengguna memberi angka, sebelum layar
     * konfirmasi. Mengembalikan bacaan ASLI tanpa perubahan kalau
     * bentuknya tidak memenuhi syarat aturan (mis. digit tegangan
     * kurang dari 3), supaya tidak ada angka yang ditebak.
     *
     * Penting: untuk arus, `phases` hasil adalah nilai PRESISI PENUH
     * (sebelum pemotongan tampil) — cek AVG harus memakai nilai ini,
     * bukan string yang sudah dipotong. Hanya `phaseStrings` yang
     * dipotong untuk tampil/isi.
     */
    fun normalized(reading: MeterReading, isVoltage: Boolean): MeterReading {
        if (isVoltage) {
            val strings = mutableListOf<String>()
            val values = mutableListOf<Double>()
            for (text in reading.phaseStrings) {
                val digits = text.filter { it.isDigit() }
                val head = digits.take(3)
                if (head.length != 3) return reading
                val v = head.toDoubleOrNull() ?: return reading
                strings.add(head)
                values.add(v)
            }
            if (values.size != 3) return reading
            return reading.copy(
                phases = values,
                phaseStrings = strings,
                avg = null,
                avgString = null,
                status = MeterAvgStatus.UNVERIFIED
            )
        }
        val strings = mutableListOf<String>()
        val values = mutableListOf<Double>()
        for (text in reading.phaseStrings) {
            val t = stripLeadingZero(text)
            val v = parseDisplayString(t) ?: return reading
            strings.add(t)
            values.add(v)
        }
        if (values.size != 3) return reading
        // Desimal AVG dihitung dari string presisi penuh, sebelum
        // pemotongan tampil di bawah — cek AVG sudah terjadi atas
        // nilai penuh sebelum normalisasi (komentar iOS, dipertahankan).
        val d = strings.maxOfOrNull { decimalsOf(it) } ?: 2
        val displayStrings = strings.map { text ->
            // Pemotongan 3 digit hanya kalau pemisah desimal memang ada:
            // string tanpa pemisah ("1056") ditampilkan apa adanya supaya
            // dikoreksi manual, bukan dipotong diam-diam.
            if (!text.contains(",")) return@map text
            val intPart = text.substringBefore(",")
            val digits = intPart.filter { it.isDigit() }
            if (digits.length >= 3) digits.take(3) else text
        }
        return reading.copy(
            phases = values,
            phaseStrings = displayStrings,
            avgString = reading.avg?.let { displayString(it, d) }
        )
    }

    /**
     * Cek AVG atas nilai PRESISI PENUH dengan toleransi resolusi tampil.
     * Tanpa AVG (layar 3 baris, mis. Acrel) hasilnya false — pemanggil
     * harus memperlakukannya sebagai "cek dilewati", BUKAN "tidak cocok".
     */
    fun avgMatches(phases: List<Double>, avg: Double?, phaseTexts: List<String>): Boolean {
        if (phases.size != 3 || avg == null) return false
        val mean = phases.sum() / 3.0
        return abs(mean - avg) <= avgTolerance(phaseTexts)
    }

    /** Cek AVG jalur AI iOS (validate): toleransi tetap 0,02. */
    fun avgMatchesStrict(phases: List<Double>, avg: Double?): Boolean {
        if (phases.size != 3 || avg == null) return false
        val mean = phases.sum() / 3.0
        return abs(mean - avg) <= 0.02
    }

    /**
     * Validasi AVG untuk nilai yang sudah pasti (jalur AI) — port
     * MeterReading.validate iOS: string tampil 2 desimal, status
     * MATCHED hanya kalau cocok dalam 0,02; tanpa AVG -> UNVERIFIED.
     */
    fun validate(phases: List<Double>, avg: Double?): MeterReading {
        val strings = phases.map { displayString(it) }
        if (phases.size != 3 || avg == null) {
            return MeterReading(phases, strings, null, null, MeterAvgStatus.UNVERIFIED)
        }
        val ok = avgMatchesStrict(phases, avg)
        return MeterReading(
            phases, strings, avg, displayString(avg),
            if (ok) MeterAvgStatus.MATCHED else MeterAvgStatus.UNVERIFIED
        )
    }

    /**
     * Hasil perbaikan koma: nilai + teks dengan urutan digit yang sama
     * persis seperti bacaan asal (tidak satu digit pun diubah).
     */
    data class CommaRepairResult(
        val values: List<Double>,
        val texts: List<String>
    )

    /**
     * Perbaikan letak koma terkendala AVG — port MURNI dari
     * `commaRepair` iOS (MeterOCR.swift, v1.2.81). Untuk tiap baris,
     * coba semua penempatan satu pemisah desimal dengan urutan digit
     * dipertahankan (termasuk tanpa pemisah), lalu pilih kombinasi
     * gabungan yang rata-ratanya cocok dengan AVG dalam toleransi
     * pembulatan tampil meter. Di antara kombinasi yang cocok, pilih
     * yang gerakannya paling kecil dari bacaan apa adanya, lalu yang
     * selisih rata-ratanya paling kecil. Null kalau tidak ada kombinasi
     * yang cocok — digit yang hilang/rusak tidak bisa diperbaiki dari
     * sini dan tetap tampil apa adanya untuk koreksi manual.
     *
     * Toleransi perbaikan: setengah satuan terakhir AVG ditambah
     * setengah satuan terakhir fasa, dibatasi toleransi cek AVG;
     * batas yang persis sama ditolak (epsilon 1e-9), supaya kasus
     * ambigu jatuh ke koreksi manual, bukan cocok kebetulan.
     *
     * BUKAN koreksi digit: fungsi ini tidak pernah menukar/menebak
     * digit (tidak ada peta kerancuan 8/9/6 di sini, tidak seperti
     * `correctedPhases` iOS). Guard pemisah tetap berlaku di
     * [normalized]: string tanpa pemisah tidak pernah dipotong di sana.
     */
    fun commaRepair(phaseTexts: List<String>, avg: Double, avgText: String): CommaRepairResult? {
        if (phaseTexts.size != 3) return null
        data class Candidate(val text: String, val value: Double, val move: Int)
        val perRow = mutableListOf<List<Candidate>>()
        for (text in phaseTexts) {
            val digits = text.filter { it.isDigit() }
            if (digits.isEmpty()) return null
            val sepIndex = text.indexOfFirst { it == ',' || it == '.' }
            val origin = if (sepIndex >= 0) {
                text.substring(0, sepIndex).count { it.isDigit() }
            } else {
                digits.length
            }
            val candidates = mutableListOf<Candidate>()
            for (k in 0..digits.length) {
                val s = if (k < digits.length) {
                    digits.substring(0, k) + "," + digits.substring(k)
                } else {
                    digits
                }
                val value = s.replace(",", ".").toDoubleOrNull() ?: continue
                if (!value.isFinite()) continue
                candidates.add(Candidate(s, value, kotlin.math.abs(k - origin)))
            }
            if (candidates.isEmpty()) return null
            perRow.add(candidates)
        }
        val dAvg = decimalsOf(avgText)
        val cap = avgTolerance(phaseTexts)
        var bestValues: List<Double>? = null
        var bestTexts: List<String>? = null
        var bestMove = Int.MAX_VALUE
        var bestDiff = Double.MAX_VALUE
        for (a in perRow[0]) {
            for (b in perRow[1]) {
                for (c in perRow[2]) {
                    val texts = listOf(a.text, b.text, c.text)
                    val values = listOf(a.value, b.value, c.value)
                    val mean = values.sum() / 3.0
                    val diff = kotlin.math.abs(mean - avg)
                    val dPhase = texts.maxOfOrNull { decimalsOf(it) } ?: 2
                    val repairTol = minOf(
                        cap,
                        0.5 * 10.0.pow(-dAvg.toDouble()) + 0.5 * 10.0.pow(-dPhase.toDouble())
                    )
                    if (diff + 1e-9 >= repairTol) continue
                    val move = a.move + b.move + c.move
                    if (move > bestMove) continue
                    if (move == bestMove && diff >= bestDiff) continue
                    bestValues = values
                    bestTexts = texts
                    bestMove = move
                    bestDiff = diff
                }
            }
        }
        val values = bestValues ?: return null
        val texts = bestTexts ?: return null
        return CommaRepairResult(values, texts)
    }

    /**
     * Terapkan perbaikan koma (kalau AVG dilaporkan) lalu aturan
     * format [normalized]. Tanpa AVG, hasilnya sama dengan
     * [normalized] saja — cek AVG dilewati, bukan gagal.
     */
    fun withCommaRepair(reading: MeterReading, isVoltage: Boolean): MeterReading {
        val avg = reading.avg
        val avgText = reading.avgString
        if (avg == null || avgText == null) return normalized(reading, isVoltage)
        val repaired = commaRepair(reading.phaseStrings, avg, avgText)
            ?: return normalized(reading, isVoltage)
        val repairedReading = reading.copy(
            phases = repaired.values,
            phaseStrings = repaired.texts
        )
        return normalized(repairedReading, isVoltage)
    }

    /**
     * String yang DIISI ke form: phaseStrings hasil normalized.
     * Selalu tepat 3 string, atau list kosong kalau bacaan tidak lengkap
     * (pemanggil tidak boleh mengisi apa pun dalam kasus itu).
     */
    fun fillStrings(reading: MeterReading, isVoltage: Boolean): List<String> {
        val n = normalized(reading, isVoltage)
        return if (n.phaseStrings.size == 3) n.phaseStrings else emptyList()
    }
}
