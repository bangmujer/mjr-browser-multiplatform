package com.bangmujer.mjrbrowser

/**
 * Paging grid menu (Batch C, port pola iOS v1.2.68): grid 5 kolom x 4
 * baris = 20 item per halaman, dengan titik-titik halaman.
 *
 * Aturan pinjam halaman terakhir (iOS 1.2.68): halaman terakhir yang
 * isinya kurang dari 4 item meminjam item dari akhir halaman
 * sebelumnya, supaya halaman terakhir tidak tinggal 1–3 item sendirian.
 * Logika ini murni (tanpa Android) supaya bisa diuji di JVM.
 */
object MenuPager {
    const val COLUMNS = 5
    const val ROWS = 4
    const val PAGE_SIZE = COLUMNS * ROWS
    /** Jumlah minimum item di halaman terakhir sebelum meminjam. */
    const val MIN_LAST_PAGE = 4

    /** Bagi [items] menjadi halaman-halaman, terapkan aturan pinjam. */
    fun <T> pages(items: List<T>): List<List<T>> {
        if (items.isEmpty()) return emptyList()
        val chunks = items.chunked(PAGE_SIZE).map { it.toMutableList() }.toMutableList()
        while (chunks.size > 1) {
            val last = chunks.last()
            if (last.size >= MIN_LAST_PAGE) break
            val prev = chunks[chunks.size - 2]
            if (prev.isEmpty()) break
            last.add(0, prev.removeAt(prev.size - 1))
            if (prev.isEmpty()) chunks.removeAt(chunks.size - 2)
        }
        return chunks
    }

    /** Indikator titik halaman, mis. "● ○ ○" untuk halaman 0 dari 3. */
    fun dots(page: Int, total: Int): String {
        if (total <= 0) return ""
        return (0 until total).joinToString(" ") { if (it == page) "●" else "○" }
    }
}
