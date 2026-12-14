package com.bangmujer.mjrbrowser

import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test

/** Tes Batch E Tahap E1: aturan format meter (port MeterReading iOS) + parsing payload/AI. */
class V083ETest {

    private fun reading(texts: List<String>, avg: Double? = null): MeterReading =
        MeterReading(
            phases = texts.map { MeterFormat.parseDisplayString(it) ?: 0.0 },
            phaseStrings = texts,
            avg = avg,
            avgString = null,
            status = MeterAvgStatus.UNVERIFIED
        )

    // --- Tegangan: hanya 3 digit pertama ---

    @Test
    fun voltageKeepsFirstThreeDigitsOnly() {
        val n = MeterFormat.normalized(reading(listOf("229,6", "229,2", "229,9")), isVoltage = true)
        assertEquals(listOf("229", "229", "229"), n.phaseStrings)
        assertEquals(listOf(229.0, 229.0, 229.0), n.phases)
        assertNull(n.avg)
        assertNull(n.avgString)
    }

    @Test
    fun voltageToleratesMisplacedCommaAndExtraChars() {
        // "22,9x" -> digit "229"; "39,79" -> digit "3979" -> "397".
        val n = MeterFormat.normalized(reading(listOf("22,9x", "39,79", "380,6")), isVoltage = true)
        assertEquals(listOf("229", "397", "380"), n.phaseStrings)
    }

    @Test
    fun voltageWithFewerThanThreeDigitsReturnsReadingUnchanged() {
        // "22" hanya 2 digit total → tidak bisa jadi tegangan 3 digit,
        // reading dikembalikan apa adanya. (Catatan v0.8.7: contoh lama
        // "22,9" punya 3 digit total dan memang ternormalisasi jadi
        // "229" — sama seperti "22,9x" di tes di atas dan port iOS di
        // Mjr.Core MeterFormat.Normalized; tesnya yang keliru.)
        val r = reading(listOf("22", "229,2", "229,9"), avg = 100.0)
        val n = MeterFormat.normalized(r, isVoltage = true)
        assertEquals(r, n)
    }

    // --- Arus: nol depan + titik + pemotongan tampil ---

    @Test
    fun currentStripsLeadingZeroAndUnifiesSeparator() {
        val n = MeterFormat.normalized(reading(listOf("031,9", "029,3", "028,6")), isVoltage = false)
        assertEquals(listOf("31,9", "29,3", "28,6"), n.phaseStrings)
        // "0,5" tetap "0,5" — nol tunggal bukan nol depan yang dibuang.
        val zero = MeterFormat.normalized(reading(listOf("0,5", "1,2", "2,3")), isVoltage = false)
        assertEquals(listOf("0,5", "1,2", "2,3"), zero.phaseStrings)
    }

    @Test
    fun currentAcceptsDotAsDecimalSeparator() {
        val n = MeterFormat.normalized(reading(listOf("031.9", "67.62", "1.057")), isVoltage = false)
        assertEquals(listOf("31,9", "67,62", "1,057"), n.phaseStrings)
    }

    @Test
    fun currentTruncatesDisplayOnlyForThreeDigitIntegerPart() {
        val n = MeterFormat.normalized(reading(listOf("954,6", "67,62", "1,057")), isVoltage = false)
        // Tampil/isi: "954" tanpa koma/desimal.
        assertEquals(listOf("954", "67,62", "1,057"), n.phaseStrings)
        // Nilai presisi penuh TETAP untuk cek AVG — tidak pernah dipotong.
        assertEquals(954.6, n.phases[0], 0.0001)
    }

    @Test
    fun currentWithoutSeparatorIsNeverTruncated() {
        // Koma hilang di bacaan ("1056") ditampilkan apa adanya supaya
        // dikoreksi manual, bukan dipotong diam-diam jadi "105".
        val n = MeterFormat.normalized(reading(listOf("1056", "67,62", "88,52")), isVoltage = false)
        assertEquals("1056", n.phaseStrings[0])
    }

    // --- Cek AVG: presisi penuh, toleransi resolusi tampil ---

    @Test
    fun avgCheckUsesFullPrecisionNotTruncatedDisplay() {
        // Fasa 954,6 / 954,6 / 954,6 -> rata-rata 954,6 = AVG.
        // Kalau cek memakai string tampil "954", rata-ratanya 954 dan
        // cek akan salah. Di sini harus cocok.
        val raw = listOf("954,6", "954,6", "954,6")
        val n = MeterFormat.normalized(reading(raw, avg = 954.6), isVoltage = false)
        assertTrue(MeterFormat.avgMatches(n.phases, 954.6, raw))
        assertTrue(MeterFormat.avgMatchesStrict(n.phases, 954.6))
    }

    @Test
    fun avgToleranceFollowsDisplayResolution() {
        // Contoh harness iOS: 288/278/285, AVG 283,7 (1 desimal -> toleransi 0,2).
        assertEquals(0.2, MeterFormat.avgTolerance(listOf("288,0", "278,0", "285,0")), 0.0001)
        assertTrue(
            MeterFormat.avgMatches(
                listOf(288.0, 278.0, 285.0), 283.7, listOf("288,0", "278,0", "285,0")
            )
        )
        // Jalur strict iOS (0,02) menolak selisih 0,033 yang sama.
        assertFalse(MeterFormat.avgMatchesStrict(listOf(288.0, 278.0, 285.0), 283.7))
        // 2 desimal -> 0,02; 3 desimal (kA) -> 0,002.
        assertEquals(0.02, MeterFormat.avgTolerance(listOf("88,52", "88,52", "88,52")), 0.0001)
        assertEquals(0.002, MeterFormat.avgTolerance(listOf("1,057", "1,057", "1,057")), 0.0001)
    }

    @Test
    fun avgCheckWithoutAvgIsSkippedNotFailed() {
        // Layar 3 baris (Acrel): tidak ada AVG -> avgMatches false,
        // pemanggil harus memperlakukannya sebagai "dilewati".
        assertFalse(MeterFormat.avgMatches(listOf(31.9, 29.3, 28.6), null, listOf("31,9", "29,3", "28,6")))
        val v = MeterFormat.validate(listOf(31.9, 29.3, 28.6), null)
        assertEquals(MeterAvgStatus.UNVERIFIED, v.status)
        assertNull(v.avgString)
    }

    @Test
    fun voltageTitleDetection() {
        assertTrue(MeterFormat.isVoltageTitle("Tegangan Panel Incoming 电压"))
        assertTrue(MeterFormat.isVoltageTitle("Voltage check"))
        assertFalse(MeterFormat.isVoltageTitle("Arus Panel Incoming 电流"))
    }

    // --- Payload bridge + skrip isi ---

    @Test
    fun meterRequestParsesPhotoAndCapture() {
        val photo = MeterRequestParser.parse(
            """{"itemId":"abc","cardIndex":2,"type":"photo","title":"Arus","image":"data:image/jpeg;base64,AAAA"}"""
        )
        assertEquals("abc", photo?.itemId)
        assertEquals(2, photo?.cardIndex)
        assertEquals("photo", photo?.type)
        assertTrue(photo?.imageDataUrl?.startsWith("data:image/") == true)

        val capture = MeterRequestParser.parse(
            """{"itemId":"abc","cardIndex":2,"type":"capture","title":"Arus"}"""
        )
        assertEquals("capture", capture?.type)
        assertNull(capture?.imageDataUrl)

        assertNull(MeterRequestParser.parse("""{"type":"lain"}"""))
        assertNull(MeterRequestParser.parse("bukan json"))
    }

    @Test
    fun fillScriptSendsExactlyThreeValuesAndNoAvg() {
        val req = MeterRequest("abc", 2, "photo", "Arus", null)
        val script = MeterFillScript.buildFillScript(req, listOf("954", "67,62", "1,057"))
        assertTrue(script.contains("__mjrMeterFill"))
        assertTrue(script.contains("\"abc\""))
        assertTrue(script.contains("954"))
        // AVG tidak pernah ikut dalam skrip isi.
        assertFalse(script.contains("AVG"))
        val done = MeterFillScript.buildDoneScript(req)
        assertTrue(done.contains("__mjrMeterDone"))
    }

    @Test
    fun inspectionHostGate() {
        assertTrue(MeterOcrFlow.isInspectionUrl("http://10.128.4.218:5000/inspection/abc"))
        assertFalse(MeterOcrFlow.isInspectionUrl("https://example.com/"))
        assertFalse(MeterOcrFlow.isInspectionUrl("http://10.128.4.219/"))
    }

    // --- Jawaban AI ---

    @Test
    fun aiRowsParseFourRowsNumbersAndStrings() {
        val rows = MeterAiResponse.parseRows(
            "```json\n{\"rows\": [88.52, \"88,50\", 88.51, 88.51]}\n```"
        )
        assertEquals(listOf(88.52, 88.50, 88.51, 88.51), rows)
    }

    @Test
    fun aiRowsAcceptThreeRowsWithoutAvgForAcrel() {
        val rows = MeterAiResponse.parseRows("{\"rows\": [31.9, 29.3, 28.6]}")
        assertEquals(listOf(31.9, 29.3, 28.6), rows)
    }

    @Test
    fun aiRowsRejectMalformedAndWrongCount() {
        assertNull(MeterAiResponse.parseRows("tidak ada json"))
        assertNull(MeterAiResponse.parseRows("{\"rows\": [1.0, 2.0]}"))
        assertNull(MeterAiResponse.parseRows("{\"rows\": [1.0, 2.0, 3.0, 4.0, 5.0]}"))
    }

    @Test
    fun aiNumberFormattingTrimsTrailingZeros() {
        assertEquals("229,6", MeterAiResponse.formatAiNumber(229.6))
        assertEquals("88,52", MeterAiResponse.formatAiNumber(88.52))
        assertEquals("229", MeterAiResponse.formatAiNumber(229.0))
    }

    // --- Foto: decode data URL saja, tidak ada file ---

    @Test
    fun photoDecodeAcceptsOnlyImageDataUrls() {
        val bytes = MeterPhoto.decodeDataUrl("data:image/jpeg;base64,QUJD")
        assertEquals("ABC", String(bytes ?: ByteArray(0), Charsets.UTF_8))
        assertNull(MeterPhoto.decodeDataUrl("https://example.com/foto.jpg"))
        assertNull(MeterPhoto.decodeDataUrl("data:text/plain;base64,QUJD"))
        assertNull(MeterPhoto.decodeDataUrl(null))
    }

    @Test
    fun ocrEngineIsHonestlyUnavailableInStageE1() {
        assertFalse(MeterOcrEngine.AVAILABLE)
        assertNull(MeterOcrEngine.read(ByteArray(0), isVoltage = false))
    }
}
