package com.bangmujer.mjrbrowser

import java.text.SimpleDateFormat
import java.util.Date
import java.util.Locale

/**
 * Pembentukan teks sheet detail console (port iOS v1.2.85
 * ConsoleDetailView, Item F4, Android only). Murni Kotlin tanpa API
 * Android, supaya bisa diuji unit tanpa emulator.
 *
 * Kejujuran data: hanya yang dilaporkan bridge yang ditampilkan.
 * Field kosong berarti "tidak dilaporkan WebView" dan ditulis
 * [UNAVAILABLE], tidak pernah diinventarisasi. Stack yang sama
 * persis dengan pesan tidak diulang — sheet menulisnya terus terang.
 */
object ConsoleDetail {
    const val UNAVAILABLE = "Tidak tersedia"

    /** "file:baris:kolom" (kolom hanya kalau baris > 0); "" kalau tak ada sumber. */
    fun sourceLine(entry: DevToolsLog.Entry): String {
        if (entry.source.isBlank()) return ""
        var s = entry.source
        if (entry.line > 0) {
            s += ":${entry.line}"
            if (entry.column > 0) s += ":${entry.column}"
        }
        return s
    }

    /** Stack terpisah dari pesan: ada isinya dan berbeda dari teks entri (logika iOS). */
    fun hasStack(entry: DevToolsLog.Entry): Boolean =
        entry.stack.isNotBlank() && entry.stack != entry.text

    /** Stack dilaporkan tapi isinya sama persis dengan pesan (mis. console.error(err)). */
    fun stackEqualsText(entry: DevToolsLog.Entry): Boolean =
        entry.stack.isNotBlank() && entry.stack == entry.text

    /**
     * Error lintas origin yang tiba tersanitasi: pesan "Script error."
     * tanpa sumber/stack (iOS ConsoleDetailView.isSanitized, dipersempit
     * ke teks sanitasi supaya console.error biasa tidak diklaim
     * lintas-origin).
     */
    fun isSanitizedError(entry: DevToolsLog.Entry): Boolean {
        if (entry.level != "error") return false
        if (entry.source.isNotBlank() || entry.stack.isNotBlank()) return false
        val t = entry.text.trim()
        return t == "Script error." || t == "Script error"
    }

    /** Teks lengkap sheet detail: waktu, level, pesan penuh, sumber, stack. */
    fun formatDetail(entry: DevToolsLog.Entry): String {
        val time = SimpleDateFormat("HH:mm:ss", Locale.getDefault()).format(Date(entry.timeMs))
        val sb = StringBuilder()
        sb.appendLine("Waktu: $time")
        sb.appendLine("Level: ${entry.level}")
        sb.appendLine()
        sb.appendLine("Pesan:")
        sb.appendLine(entry.text)
        sb.appendLine()
        val source = sourceLine(entry)
        sb.appendLine("Sumber: ${if (source.isEmpty()) UNAVAILABLE else source}")
        sb.appendLine()
        sb.append("Stack:")
        when {
            hasStack(entry) -> sb.append("\n").append(entry.stack)
            stackEqualsText(entry) -> sb.append(" (lihat Pesan — stack sama dengan isi pesan)")
            else -> sb.append(" $UNAVAILABLE")
        }
        if (isSanitizedError(entry)) {
            sb.appendLine()
            sb.appendLine()
            sb.append(
                "Detail: Detail tidak tersedia: browser menyembunyikan sumber error " +
                    "lintas origin, sehingga yang tercatat hanya pesan \u201CScript error.\u201D. " +
                    "Kalau errornya dari script halaman yang sama origin-nya, sumber dan " +
                    "stack akan tampil di sini."
            )
        }
        return sb.toString()
    }
}
