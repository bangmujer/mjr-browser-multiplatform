package com.bangmujer.mjrbrowser

import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test

/**
 * Tes tahap E2 (Batch F3): perbaikan koma terkendala AVG, parser baris
 * teks ML Kit, dan caption Token AI. Semua murni (tanpa jaringan,
 * tanpa API Android) — mengikuti pola V083ETest.
 */
class V085MeterE2Test {

    private fun reading(texts: List<String>, avg: Double? = null, avgString: String? = null): MeterReading =
        MeterReading(
            phases = texts.map { MeterFormat.parseDisplayString(it) ?: 0.0 },
            phaseStrings = texts,
            avg = avg,
            avgString = avgString,
            status = MeterAvgStatus.UNVERIFIED
        )

    // --- Perbaikan koma terkendala AVG (port commaRepair iOS 1.2.81) ---

    @Test
    fun commaRepairFixesShiftedCommasOnAllRows() {
        // Koma hilang di ketiga baris: 8852/8850/8851, AVG 88,51.
        val repaired = MeterFormat.commaRepair(
            listOf("8852", "8850", "8851"), 88.51, "88,51"
        )
        assertEquals(listOf("88,52", "88,50", "88,51"), repaired?.texts)
        assertEquals(listOf(88.52, 88.50, 88.51), repaired?.values)
        // Urutan digit dipertahankan persis — tidak satu digit pun diubah.
        val inputDigits = listOf("8852", "8850", "8851")
        val repairedDigits = repaired?.texts?.map { it.filter { ch -> ch.isDigit() } }
        assertEquals(inputDigits, repairedDigits)
    }

    @Test
    fun commaRepairFixesOnlyTheRowWhoseCommaMoved() {
        val repaired = MeterFormat.commaRepair(
            listOf("88,52", "8850", "88,51"), 88.51, "88,51"
        )
        assertEquals(listOf("88,52", "88,50", "88,51"), repaired?.texts)
    }

    @Test
    fun commaRepairUnifiesDotSeparatorToComma() {
        val repaired = MeterFormat.commaRepair(
            listOf("88.52", "8850", "88.51"), 88.51, "88,51"
        )
        assertEquals(listOf("88,52", "88,50", "88,51"), repaired?.texts)
    }

    @Test
    fun commaRepairReturnsNullWhenNoCombinationMatchesAvg() {
        // Rata-rata 88,51 tidak bisa dipaksa cocok dengan AVG 90,00
        // lewat geser koma saja.
        assertNull(
            MeterFormat.commaRepair(listOf("88,52", "88,50", "88,51"), 90.0, "90,00")
        )
    }

    @Test
    fun commaRepairBoundaryAmbiguityFallsToManual() {
        // Selisih rata-rata persis sama dengan toleransi perbaikan
        // (0,01) harus ditolak — kasus ambigu jatuh ke koreksi manual.
        assertNull(
            MeterFormat.commaRepair(listOf("8851", "8850", "8852"), 88.52, "88,52")
        )
    }

    @Test
    fun commaRepairReturnsNullWhenRowHasNoDigits() {
        assertNull(
            MeterFormat.commaRepair(listOf("--", "88,50", "88,51"), 88.51, "88,51")
        )
        assertNull(
            MeterFormat.commaRepair(listOf("88,52", "88,50"), 88.51, "88,51")
        )
    }

    @Test
    fun withCommaRepairAppliesRepairThenFormatRules() {
        val repaired = MeterFormat.withCommaRepair(
            reading(listOf("8852", "8850", "8851"), avg = 88.51, avgString = "88,51"),
            isVoltage = false
        )
        assertEquals(listOf("88,52", "88,50", "88,51"), repaired.phaseStrings)
        assertEquals(listOf(88.52, 88.50, 88.51), repaired.phases)
    }

    @Test
    fun withCommaRepairWithoutAvgEqualsNormalized() {
        val raw = reading(listOf("031,9", "029,3", "028,6"))
        assertEquals(
            MeterFormat.normalized(raw, isVoltage = false),
            MeterFormat.withCommaRepair(raw, isVoltage = false)
        )
    }

    @Test
    fun separatorGuardStringWithoutSeparatorIsNeverTruncated() {
        // Guard pemisah (tahap E1, dipertahankan E2): "1056" tanpa
        // pemisah tidak dipotong menjadi "105" oleh normalized.
        val n = MeterFormat.normalized(
            reading(listOf("1056", "67,62", "88,52")), isVoltage = false
        )
        assertEquals("1056", n.phaseStrings[0])
        // Dan perbaikan koma tidak mengubah digitnya diam-diam kalau
        // AVG tidak cocok: tetap null, bukan tebakan.
        assertNull(MeterFormat.commaRepair(listOf("1056", "67,62", "88,52"), 90.0, "90,00"))
    }

    // --- Parser baris teks (MeterTextLines, untuk ML Kit) ---

    @Test
    fun numberTokenTakesLongestDigitRunInWord() {
        assertEquals("88,52", MeterTextLines.firstNumberToken("88,52A"))
        assertEquals("88", MeterTextLines.firstNumberToken("88,"))
        assertNull(MeterTextLines.firstNumberToken("A"))
        // Dua pemisah dalam satu run = tidak valid (aturan iOS).
        assertNull(MeterTextLines.firstNumberToken("88.52.1"))
    }

    @Test
    fun lineNumberFindsFirstNumberInLine() {
        assertEquals("88,51", MeterTextLines.lineNumber("AVG 88,51"))
        assertEquals("88,52", MeterTextLines.lineNumber("Fasa A: 88,52 V"))
        assertNull(MeterTextLines.lineNumber("Display meter"))
    }

    @Test
    fun parseRowsTakesFirstThreeNumbersPlusOptionalAvg() {
        val four = MeterTextLines.parseRows(listOf("88,52", "88,50", "88,51", "88,51"))
        assertEquals(listOf("88,52", "88,50", "88,51"), four?.phaseStrings)
        assertEquals("88,51", four?.avgString)

        // Layar 3 baris (Acrel): AVG tidak ada, bukan gagal.
        val three = MeterTextLines.parseRows(listOf("031,9", "029,3", "028,6"))
        assertEquals(listOf("031,9", "029,3", "028,6"), three?.phaseStrings)
        assertNull(three?.avgString)

        // Baris tanpa angka dilewati; kurang dari 3 angka = null.
        val skipped = MeterTextLines.parseRows(listOf("Display", "88,52", "88,50", "88,51"))
        assertEquals(3, skipped?.phaseStrings?.size)
        assertNull(MeterTextLines.parseRows(listOf("88,52", "88,50")))
    }

    @Test
    fun textLinesToReadingIsRawAndUnverified() {
        val r = MeterTextLines.toReading(listOf("88,52", "88,50", "88,51", "88,51"))
        assertEquals(listOf(88.52, 88.50, 88.51), r?.phases)
        assertEquals(88.51, r?.avg)
        assertEquals("88,51", r?.avgString)
        assertEquals(MeterAvgStatus.UNVERIFIED, r?.status)
        // Tanpa AVG (3 baris), cek AVG dilewati pemanggil, bukan gagal.
        val acrel = MeterTextLines.toReading(listOf("31,9", "29,3", "28,6"))
        assertNull(acrel?.avg)
        assertFalse(
            MeterFormat.avgMatches(acrel!!.phases, null, listOf("31,9", "29,3", "28,6"))
        )
    }

    // --- Caption Token AI (hanya yang dilaporkan provider) ---

    @Test
    fun tokenCaptionShowsTotalInOutAndThinking() {
        assertEquals(
            "Token AI: 120 token (↑ 100 · ↓ 20) · berpikir 15",
            MeterTokenCaption.caption(100, 20, 15)
        )
        assertEquals(
            "Token AI: 120 token (↑ 100 · ↓ 20)",
            MeterTokenCaption.caption(100, 20, null)
        )
        // Token berpikir 0 = tidak dilaporkan.
        assertEquals(
            "Token AI: 120 token (↑ 100 · ↓ 20)",
            MeterTokenCaption.caption(100, 20, 0)
        )
    }

    @Test
    fun tokenCaptionNeverGuessesMissingSides() {
        assertEquals("Token AI: ↑ ? · ↓ 20", MeterTokenCaption.caption(null, 20, null))
        assertEquals("Token AI: ↑ 100 · ↓ ?", MeterTokenCaption.caption(100, null, null))
        assertEquals(
            "Token AI: ↑ ? · ↓ ? · berpikir 7",
            MeterTokenCaption.caption(null, null, 7)
        )
    }

    @Test
    fun tokenCaptionHiddenWhenNothingReported() {
        assertNull(MeterTokenCaption.caption(null, null, null))
        assertNull(MeterTokenCaption.caption(0, 0, null))
        assertNull(MeterTokenCaption.caption(0, 0, 0))
    }

    @Test
    fun ocrEngineSyncStubIsUnchangedInE2() {
        // Jalur ML Kit E2 asinkron dan berdampingan; stub sinkron E1
        // dipertahankan apa adanya (tidak ada signature yang berubah).
        assertFalse(MeterOcrEngine.AVAILABLE)
        assertNull(MeterOcrEngine.read(ByteArray(0), isVoltage = false))
    }
}
