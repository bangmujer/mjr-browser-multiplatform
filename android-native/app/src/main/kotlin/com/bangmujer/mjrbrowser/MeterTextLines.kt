package com.bangmujer.mjrbrowser

/**
 * Parser MURNI (tanpa API Android) dari baris teks hasil OCR menjadi
 * baris angka meter — dipakai pembaca ML Kit tahap E2.
 *
 * JUJUR, batas yang harus dibaca sebelum mempercayai hasilnya:
 * - Urutan baris = urutan baris yang dikembalikan ML Kit (blok -> baris),
 *   BUKAN pengelompokan geometri berdasarkan posisi Y seperti parser
 *   pita iOS. Layar yang barisnya tidak berurutan atas-bawah dalam
 *   urutan ML Kit akan terbaca salah urutan, dan itu tidak terdeteksi
 *   di sini.
 * - Tidak ada penanganan geometri pita 3-baris (Acrel): 3 baris angka
 *   pertama dianggap A/B/C, baris ke-4 (kalau ada) dianggap AVG, dan
 *   kalau hanya 3 baris, AVG dianggap tidak ada sehingga cek AVG
 *   dilewati pemanggil (bukan gagal). Geometri Acrel tetap BERUTANG.
 * - Token angka mengikuti aturan iOS `parseNumberToken`: run digit
 *   terpanjang dalam satu kata, paling banyak satu pemisah desimal,
 *   diawali dan diakhiri digit ("88,52A" -> "88,52"; "A" -> tidak ada).
 * - Hasil di sini MENTAH (belum aturan format): pemanggil menerapkan
 *   [MeterFormat.normalized] / perbaikan koma sebelum menampilkannya,
 *   dan layar konfirmasi tetap wajib memeriksa sebelum mengisi form.
 */
object MeterTextLines {

    /** Baris angka mentah: 3 fasa + AVG opsional (teks token apa adanya). */
    data class ParsedRows(
        val phaseStrings: List<String>,
        val avgString: String?
    )

    /**
     * Run digit terpanjang dalam satu kata, atau null kalau tidak ada
     * run yang valid. Pemisah menggantung di ujung dibuang ("88," -> "88").
     */
    fun firstNumberToken(word: String): String? {
        var best: String? = null
        var current = StringBuilder()
        fun flush() {
            if (current.isNotEmpty()) {
                // v0.8.7: buang pemisah ekor ("88," → "88") SEBELUM cek
                // valid — sebelumnya run berakhiran pemisah selalu
                // ditolak isValidRun dan pemotongan di bawah tidak
                // pernah tercapai untuk kasus itu.
                var run = current.toString()
                while (run.isNotEmpty() && (run.last() == '.' || run.last() == ',')) {
                    run = run.dropLast(1)
                }
                if (isValidRun(run) && (best == null || run.length > best!!.length)) {
                    best = run
                }
            }
            current = StringBuilder()
        }
        for (ch in word) {
            if (ch.isDigit() || ch == '.' || ch == ',') {
                current.append(ch)
            } else {
                flush()
            }
        }
        flush()
        var run = best ?: return null
        while (run.isNotEmpty() && (run.last() == '.' || run.last() == ',')) {
            run = run.dropLast(1)
        }
        return if (isValidRun(run)) run else null
    }

    private fun isValidRun(s: String): Boolean {
        if (s.isEmpty() || !s.any { it.isDigit() }) return false
        if (s.count { it == '.' || it == ',' } > 1) return false
        val first = s.first()
        val last = s.last()
        return first.isDigit() && last.isDigit()
    }

    /** Angka pertama dalam satu baris teks (kata demi kata, kiri ke kanan). */
    fun lineNumber(line: String): String? {
        for (word in line.split(Regex("\\s+"))) {
            val token = firstNumberToken(word)
            if (token != null) return token
        }
        return null
    }

    /**
     * Baris angka dari daftar baris teks, sesuai urutan daftar. Null
     * kalau baris angka yang ditemukan kurang dari 3.
     */
    fun parseRows(lines: List<String>): ParsedRows? {
        val numbers = lines.mapNotNull { lineNumber(it) }
        if (numbers.size < 3) return null
        return ParsedRows(
            phaseStrings = numbers.take(3),
            avgString = numbers.getOrNull(3)
        )
    }

    /**
     * Bacaan mentah dari baris teks (status selalu UNVERIFIED — cek AVG
     * dan aturan format menjadi urusan pemanggil). Null kalau baris
     * angka kurang dari 3 atau ada fasa yang bukan angka.
     */
    fun toReading(lines: List<String>): MeterReading? {
        val rows = parseRows(lines) ?: return null
        val phases = rows.phaseStrings.map { MeterFormat.parseDisplayString(it) ?: return null }
        val avg = rows.avgString?.let { MeterFormat.parseDisplayString(it) }
        return MeterReading(
            phases = phases,
            phaseStrings = rows.phaseStrings,
            avg = avg,
            avgString = rows.avgString,
            status = MeterAvgStatus.UNVERIFIED
        )
    }
}
