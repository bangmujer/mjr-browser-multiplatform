package com.bangmujer.mjrbrowser

import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
import org.junit.Test

/**
 * Tes murni (tanpa jaringan, tanpa API Android) untuk pemetaan
 * sheet error halaman — port tabel iOS 1.2.84 kolom "id" verbatim.
 * Lihat PageLoadError.kt untuk batas kejujurannya: status < 400
 * bukan error, status tak dikenal menyebut kode apa adanya, error
 * jaringan tak dikenal menampilkan deskripsi apa adanya.
 */
class PageLoadErrorTest {

    @Test
    fun httpTableMatchesIosIndonesianColumn() {
        assertEquals(
            "Permintaan buruk",
            PageLoadError.httpErrorInfo(400)?.title
        )
        assertEquals(
            "Server tidak memahami permintaan ini. Coba periksa alamatnya, lalu muat ulang.",
            PageLoadError.httpErrorInfo(400)?.message
        )
        assertEquals(
            "Perlu masuk dulu",
            PageLoadError.httpErrorInfo(401)?.title
        )
        assertEquals(
            "Halaman ini memerlukan login. Masuk dulu di situsnya, lalu coba lagi.",
            PageLoadError.httpErrorInfo(401)?.message
        )
        assertEquals(
            "Akses ditolak",
            PageLoadError.httpErrorInfo(403)?.title
        )
        assertEquals(
            "Server menolak permintaan ini. Halaman ini mungkin butuh izin khusus atau diblokir untuk lokasimu.",
            PageLoadError.httpErrorInfo(403)?.message
        )
        assertEquals(
            "Halaman tidak ditemukan",
            PageLoadError.httpErrorInfo(404)?.title
        )
        assertEquals(
            "Alamat ini tidak ada di server — mungkin sudah dipindah, diganti nama, atau dihapus. Periksa ejaan alamatnya.",
            PageLoadError.httpErrorInfo(404)?.message
        )
        assertEquals(
            "Metode tidak diizinkan",
            PageLoadError.httpErrorInfo(405)?.title
        )
        assertEquals(
            "Alamat ini tidak menerima cara akses ini. Biasanya terjadi pada tautan atau formulir yang sudah kedaluwarsa.",
            PageLoadError.httpErrorInfo(405)?.message
        )
        assertEquals(
            "Server kehabisan waktu",
            PageLoadError.httpErrorInfo(408)?.title
        )
        assertEquals(
            "Server terlalu lama merespons. Periksa koneksimu, lalu muat ulang.",
            PageLoadError.httpErrorInfo(408)?.message
        )
        assertEquals(
            "Halaman sudah dihapus",
            PageLoadError.httpErrorInfo(410)?.title
        )
        assertEquals(
            "Halaman ini sudah dihapus permanen dari server dan tidak akan kembali.",
            PageLoadError.httpErrorInfo(410)?.message
        )
        assertEquals(
            "Terlalu banyak permintaan",
            PageLoadError.httpErrorInfo(429)?.title
        )
        assertEquals(
            "Kamu mengirim terlalu banyak permintaan dalam waktu singkat. Tunggu sebentar, lalu muat ulang.",
            PageLoadError.httpErrorInfo(429)?.message
        )
        assertEquals(
            "Server bermasalah",
            PageLoadError.httpErrorInfo(500)?.title
        )
        assertEquals(
            "Ini masalah di sisi server, bukan di HP-mu. Coba muat ulang sebentar lagi.",
            PageLoadError.httpErrorInfo(500)?.message
        )
        assertEquals(
            "Gateway buruk",
            PageLoadError.httpErrorInfo(502)?.title
        )
        assertEquals(
            "Server perantara gagal mendapatkan jawaban dari server aslinya. Coba muat ulang sebentar lagi.",
            PageLoadError.httpErrorInfo(502)?.message
        )
        assertEquals(
            "Layanan tidak tersedia",
            PageLoadError.httpErrorInfo(503)?.title
        )
        assertEquals(
            "Server sedang perawatan atau kewalahan. Coba lagi sebentar lagi.",
            PageLoadError.httpErrorInfo(503)?.message
        )
        assertEquals(
            "Gateway kehabisan waktu",
            PageLoadError.httpErrorInfo(504)?.title
        )
        assertEquals(
            "Server perantara menunggu terlalu lama. Coba muat ulang sebentar lagi.",
            PageLoadError.httpErrorInfo(504)?.message
        )
    }

    @Test
    fun httpUnknownStatusShowsCodeVerbatimAndNonErrorsAreNull() {
        assertNull(PageLoadError.httpErrorInfo(200))
        assertNull(PageLoadError.httpErrorInfo(301))
        assertNull(PageLoadError.httpErrorInfo(399))
        val genericClient = PageLoadError.httpErrorInfo(418)
        assertEquals("Halaman tidak dapat ditampilkan", genericClient?.title)
        assertEquals(
            "Server mengembalikan kode galat 418. Periksa alamatnya, lalu coba lagi.",
            genericClient?.message
        )
        val genericServer = PageLoadError.httpErrorInfo(599)
        assertEquals("Server bermasalah", genericServer?.title)
        assertEquals(
            "Server mengembalikan kode galat 599. Coba muat ulang sebentar lagi.",
            genericServer?.message
        )
        // 451 (contoh status lain yang tak ada di tabel) tidak dikarang:
        // pesan generik menyebut kodenya apa adanya.
        assertEquals(
            "Server mengembalikan kode galat 451. Periksa alamatnya, lalu coba lagi.",
            PageLoadError.httpErrorInfo(451)?.message
        )
    }

    @Test
    fun loadErrorCategoriesMatchIosMessages() {
        assertEquals(
            "Host tidak ditemukan. Alamatnya mungkin salah eja, atau DNS yang aktif (mis. AdGuard) memblokir alamat ini. Coba matikan DNS/AdGuard, lalu muat ulang.",
            PageLoadError.loadErrorMessage(PageLoadError.ERROR_HOST_LOOKUP, null)
        )
        assertEquals(
            "Tidak dapat terhubung ke server. Server tidak menjawab, atau DNS yang aktif (mis. AdGuard) menghalangi alamat ini. Coba matikan DNS/AdGuard, lalu muat ulang.",
            PageLoadError.loadErrorMessage(PageLoadError.ERROR_CONNECT, null)
        )
        assertEquals(
            "Tidak dapat terhubung ke server. Server tidak menjawab, atau DNS yang aktif (mis. AdGuard) menghalangi alamat ini. Coba matikan DNS/AdGuard, lalu muat ulang.",
            PageLoadError.loadErrorMessage(PageLoadError.ERROR_IO, null)
        )
        assertEquals(
            "Waktu memuat habis. Server lambat atau tidak merespons — coba muat ulang.",
            PageLoadError.loadErrorMessage(PageLoadError.ERROR_TIMEOUT, null)
        )
        assertEquals(
            "Koneksi tidak aman: sertifikat situs tidak dapat diverifikasi. Periksa tanggal dan waktu perangkat, atau coba jaringan lain (DNS/proxy bisa ikut campur).",
            PageLoadError.loadErrorMessage(PageLoadError.ERROR_FAILED_SSL_HANDSHAKE, null)
        )
    }

    @Test
    fun loadErrorUnknownShowsDescriptionVerbatim() {
        // Error tak dikenal: deskripsi WebView tampil apa adanya.
        assertEquals(
            "net::ERR_PROXY_CONNECTION_FAILED",
            PageLoadError.loadErrorMessage(-99, "net::ERR_PROXY_CONNECTION_FAILED")
        )
        assertEquals(
            "File tidak ditemukan di perangkat.",
            PageLoadError.loadErrorMessage(PageLoadError.ERROR_FILE_NOT_FOUND, "File tidak ditemukan di perangkat.")
        )
        // Deskripsi kosong: fallback generik, bukan karangan deskripsi.
        assertEquals(
            "Halaman gagal dimuat. Periksa alamat dan koneksi, lalu coba muat ulang.",
            PageLoadError.loadErrorMessage(PageLoadError.ERROR_UNKNOWN, "   ")
        )
        assertEquals(
            "Halaman gagal dimuat. Periksa alamat dan koneksi, lalu coba muat ulang.",
            PageLoadError.loadErrorMessage(PageLoadError.ERROR_UNKNOWN, null)
        )
    }

    @Test
    fun bareHostStripsWwwAndLowercases() {
        assertEquals("example.com", PageLoadError.bareHost("WWW.Example.com"))
        assertEquals("example.com", PageLoadError.bareHost("example.com"))
        assertNull(PageLoadError.bareHost(null))
        assertNull(PageLoadError.bareHost(""))
        assertNull(PageLoadError.bareHost("www."))
    }

    @Test
    fun sheetLabelsMatchIosIndonesianColumn() {
        assertEquals("Halaman tidak dapat dibuka", PageLoadError.BANNER_TITLE)
        assertEquals("Muat Ulang", PageLoadError.RELOAD_LABEL)
        assertEquals("Tutup", PageLoadError.DISMISS_LABEL)
        assertEquals("Salin alamat", PageLoadError.COPY_ADDRESS_LABEL)
        assertEquals("Alamat", PageLoadError.ADDRESS_LABEL)
        assertEquals("Kode error", PageLoadError.ERROR_CODE_LABEL)
    }
}
