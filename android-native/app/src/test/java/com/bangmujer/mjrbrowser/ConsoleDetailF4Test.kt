package com.bangmujer.mjrbrowser

import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test

/** Tes Item F4: detail console ala iOS v1.2.85 — parsing pesan bridge + pembentukan teks detail. */
class ConsoleDetailF4Test {

    private fun entry(
        level: String = "error",
        text: String = "boom",
        source: String = "",
        line: Int = 0,
        column: Int = 0,
        stack: String = ""
    ) = DevToolsLog.Entry(1_700_000_000_000L, level, text, source, line, column, stack)

    // --- Parsing: DevToolsStore.recordFromJson ---

    @Test
    fun recordFromJsonErrorKeepsSourceLineColumnStack() {
        val tab = "f4-full"
        DevToolsStore.recordFromJson(
            tab,
            """{"kind":"console","level":"error","text":"boom @ https://x.test/a.js:12","source":"https://x.test/a.js","line":12,"column":34,"stack":"Error: boom\n    at f (https://x.test/a.js:12:34)"}"""
        )
        val e = DevToolsLog.recent(tab).single()
        assertEquals("error", e.level)
        assertEquals("boom @ https://x.test/a.js:12", e.text)
        assertEquals("https://x.test/a.js", e.source)
        assertEquals(12, e.line)
        assertEquals(34, e.column)
        assertTrue(e.stack.startsWith("Error: boom"))
        DevToolsStore.clearTab(tab)
    }

    @Test
    fun recordFromJsonUnhandledRejectionKeepsStackWithoutSource() {
        val tab = "f4-rejection"
        DevToolsStore.recordFromJson(
            tab,
            """{"kind":"console","level":"error","text":"Unhandled rejection: oops","stack":"Error: oops\n    at g (https://x.test/b.js:3:1)"}"""
        )
        val e = DevToolsLog.recent(tab).single()
        assertEquals("", e.source)
        assertEquals(0, e.line)
        assertEquals(0, e.column)
        assertTrue(e.stack.startsWith("Error: oops"))
        DevToolsStore.clearTab(tab)
    }

    @Test
    fun recordFromJsonOldConsoleJsonHasEmptyDetail() {
        // JSON lama (sebelum F4) tanpa source/line/column/stack: perilaku lama dipertahankan.
        val tab = "f4-old"
        DevToolsStore.recordFromJson(tab, """{"kind":"console","level":"log","text":"halo"}""")
        val e = DevToolsLog.recent(tab).single()
        assertEquals("log", e.level)
        assertEquals("halo", e.text)
        assertEquals("", e.source)
        assertEquals(0, e.line)
        assertEquals(0, e.column)
        assertEquals("", e.stack)
        DevToolsStore.clearTab(tab)
    }

    @Test
    fun recordFromJsonMalformedJsonIsIgnoredWithoutThrowing() {
        val tab = "f4-bad"
        DevToolsStore.recordFromJson(tab, "{bukan json")
        assertEquals(0, DevToolsLog.recent(tab).size)
        DevToolsStore.clearTab(tab)
    }

    // --- DevToolsLog.recordDetail vs record lama ---

    @Test
    fun recordDetailRoundTripAndOldRecordKeepsEmptyDetail() {
        val tab = "f4-log"
        DevToolsLog.record(tab, "log", "lama")
        DevToolsLog.recordDetail(tab, "error", "baru", "https://x.test/a.js", 7, 8, "Error: baru")
        val entries = DevToolsLog.recent(tab)
        assertEquals(2, entries.size)
        assertEquals("", entries[0].source)
        assertEquals("", entries[0].stack)
        assertEquals("https://x.test/a.js", entries[1].source)
        assertEquals(7, entries[1].line)
        assertEquals(8, entries[1].column)
        assertEquals("Error: baru", entries[1].stack)
        DevToolsLog.clear(tab)
    }

    @Test
    fun recordDetailKeepsFiftyCap() {
        val tab = "f4-cap"
        repeat(60) { DevToolsLog.recordDetail(tab, "log", "x$it", "", 0, 0, "") }
        assertEquals(50, DevToolsLog.recent(tab).size)
        DevToolsLog.clear(tab)
    }

    // --- ConsoleDetail: sourceLine / hasStack / sanitized ---

    @Test
    fun sourceLineFormatsFileLineColumn() {
        assertEquals("https://x.test/a.js:12:34", ConsoleDetail.sourceLine(entry(source = "https://x.test/a.js", line = 12, column = 34)))
        assertEquals("https://x.test/a.js:12", ConsoleDetail.sourceLine(entry(source = "https://x.test/a.js", line = 12)))
        assertEquals("https://x.test/a.js", ConsoleDetail.sourceLine(entry(source = "https://x.test/a.js")))
        assertEquals("", ConsoleDetail.sourceLine(entry()))
        // Kolom tanpa baris tidak ditampilkan (logika iOS).
        assertEquals("https://x.test/a.js", ConsoleDetail.sourceLine(entry(source = "https://x.test/a.js", column = 9)))
    }

    @Test
    fun hasStackOnlyWhenStackDiffersFromText() {
        assertTrue(ConsoleDetail.hasStack(entry(stack = "Error: boom\n    at f")))
        assertFalse(ConsoleDetail.hasStack(entry(stack = "")))
        assertFalse(ConsoleDetail.hasStack(entry(text = "Error: boom", stack = "Error: boom")))
        assertTrue(ConsoleDetail.stackEqualsText(entry(text = "Error: boom", stack = "Error: boom")))
    }

    @Test
    fun isSanitizedErrorOnlyForScriptErrorWithoutDetail() {
        assertTrue(ConsoleDetail.isSanitizedError(entry(text = "Script error.")))
        assertTrue(ConsoleDetail.isSanitizedError(entry(text = "Script error")))
        assertFalse(ConsoleDetail.isSanitizedError(entry(text = "boom")))
        assertFalse(ConsoleDetail.isSanitizedError(entry(level = "log", text = "Script error.")))
        assertFalse(ConsoleDetail.isSanitizedError(entry(text = "Script error.", source = "https://x.test/a.js")))
        assertFalse(ConsoleDetail.isSanitizedError(entry(text = "Script error.", stack = "Error")))
    }

    // --- ConsoleDetail.formatDetail: tidak ada data yang diinventarisasi ---

    @Test
    fun formatDetailFullErrorShowsEverythingReported() {
        val detail = ConsoleDetail.formatDetail(
            entry(
                text = "boom @ https://x.test/a.js:12",
                source = "https://x.test/a.js",
                line = 12,
                column = 34,
                stack = "Error: boom\n    at f (https://x.test/a.js:12:34)"
            )
        )
        assertTrue(detail.contains("boom @ https://x.test/a.js:12"))
        assertTrue(detail.contains("Sumber: https://x.test/a.js:12:34"))
        assertTrue(detail.contains("at f (https://x.test/a.js:12:34)"))
        assertFalse(detail.contains(ConsoleDetail.UNAVAILABLE))
    }

    @Test
    fun formatDetailPlainLogMarksMissingDataUnavailable() {
        val detail = ConsoleDetail.formatDetail(entry(level = "log", text = "halo dunia"))
        assertTrue(detail.contains("halo dunia"))
        assertTrue(detail.contains("Sumber: ${ConsoleDetail.UNAVAILABLE}"))
        assertTrue(detail.contains("Stack: ${ConsoleDetail.UNAVAILABLE}"))
        assertFalse(detail.contains("lintas origin"))
    }

    @Test
    fun formatDetailSanitizedErrorExplainsCrossOrigin() {
        val detail = ConsoleDetail.formatDetail(entry(text = "Script error."))
        assertTrue(detail.contains("Script error."))
        assertTrue(detail.contains("Sumber: ${ConsoleDetail.UNAVAILABLE}"))
        assertTrue(detail.contains("lintas origin"))
    }

    @Test
    fun formatDetailStackEqualsTextDoesNotClaimStackUnavailable() {
        val detail = ConsoleDetail.formatDetail(entry(text = "Error: boom", stack = "Error: boom"))
        assertTrue(detail.contains("Error: boom"))
        assertTrue(detail.contains("sama dengan isi pesan"))
        assertFalse(detail.contains("Stack: ${ConsoleDetail.UNAVAILABLE}"))
    }
}
