package com.bangmujer.mjrbrowser

/**
 * Pesan sheet error halaman (port iOS 1.2.84, `loadErrorSheet` +
 * `httpErrorInfo` + `loadErrorMessage` di Browser.swift) — MURNI
 * (tanpa API Android) supaya bisa diuji unit di JVM tanpa jaringan.
 *
 * Bahasa: HANYA Bahasa Indonesia. iOS memakai tabel 6 bahasa
 * (id/en/ar/fr/de/ja) dari bahasa yang dipilih di Pengaturan, tapi
 * Android di repo ini TIDAK punya pemilih bahasa dan TIDAK punya
 * resource string (`res/values/` hanya `themes.xml`; semua teks UI
 * hardcode Bahasa Indonesia di Kotlin). Jadi yang di-port adalah
 * kolom "id" iOS verbatim, tanpa mengarang terjemahan ar/fr/de/ja/en
 * yang tidak punya resource/pemilih di Android. Kalau pemilih bahasa
 * ditambahkan kelak, tabel ini yang harus diperluas — jangan menebak
 * terjemahan di sini.
 *
 * Sheet iOS memakai SATU ikon peringatan tetap
 * (`exclamationmark.triangle.fill`) + judul generik
 * ("Halaman tidak dapat dibuka") + pesan per status/kategori; ikon
 * per status iOS (`httpErrorIcon`) hanya dipakai kartu Opsi F yang
 * sudah dihapus di 1.2.84, jadi tidak di-port.
 *
 * Aturan jujur:
 * - Status HTTP < 400 bukan error: [httpErrorInfo] mengembalikan null
 *   dan pemanggil tidak boleh menampilkan sheet.
 * - Status HTTP >= 400 yang tidak ada di tabel: pesan generik yang
 *   menyebut kode apa adanya (pola iOS), bukan status yang dikarang.
 * - Error jaringan tak dikenal: deskripsi WebView ditampilkan apa
 *   adanya kalau ada; pesan generik hanya kalau deskripsinya kosong.
 *   Tidak ada error yang dipalsukan: fungsi ini tidak pernah
 *   menciptakan kode/deskripsi, hanya memetakan yang diterima.
 */
object PageLoadError {

    /** Judul generik sheet (iOS `errorUILabels` kolom "id"). */
    const val BANNER_TITLE = "Halaman tidak dapat dibuka"

    /** Label tombol/row sheet (iOS `errorUILabels` kolom "id"). */
    const val RELOAD_LABEL = "Muat Ulang"
    const val DISMISS_LABEL = "Tutup"
    const val COPY_ADDRESS_LABEL = "Salin alamat"
    const val ADDRESS_LABEL = "Alamat"
    const val ERROR_CODE_LABEL = "Kode error"

    /** Judul + pesan per status HTTP (iOS `httpErrorInfo`, kolom "id"). */
    data class HttpErrorInfo(val title: String, val message: String)

    /**
     * Info untuk [status], atau null bila [status] < 400 (bukan error).
     * Status yang tidak ada di tabel memakai pesan generik iOS yang
     * menyebut kode apa adanya; status >= 500 memakai varian generik
     * server, status lain memakai varian generik halaman.
     */
    fun httpErrorInfo(status: Int): HttpErrorInfo? {
        if (status < 400) return null
        when (status) {
            400 -> return HttpErrorInfo(
                "Permintaan buruk",
                "Server tidak memahami permintaan ini. Coba periksa alamatnya, lalu muat ulang."
            )
            401 -> return HttpErrorInfo(
                "Perlu masuk dulu",
                "Halaman ini memerlukan login. Masuk dulu di situsnya, lalu coba lagi."
            )
            403 -> return HttpErrorInfo(
                "Akses ditolak",
                "Server menolak permintaan ini. Halaman ini mungkin butuh izin khusus atau diblokir untuk lokasimu."
            )
            404 -> return HttpErrorInfo(
                "Halaman tidak ditemukan",
                "Alamat ini tidak ada di server — mungkin sudah dipindah, diganti nama, atau dihapus. Periksa ejaan alamatnya."
            )
            405 -> return HttpErrorInfo(
                "Metode tidak diizinkan",
                "Alamat ini tidak menerima cara akses ini. Biasanya terjadi pada tautan atau formulir yang sudah kedaluwarsa."
            )
            408 -> return HttpErrorInfo(
                "Server kehabisan waktu",
                "Server terlalu lama merespons. Periksa koneksimu, lalu muat ulang."
            )
            410 -> return HttpErrorInfo(
                "Halaman sudah dihapus",
                "Halaman ini sudah dihapus permanen dari server dan tidak akan kembali."
            )
            429 -> return HttpErrorInfo(
                "Terlalu banyak permintaan",
                "Kamu mengirim terlalu banyak permintaan dalam waktu singkat. Tunggu sebentar, lalu muat ulang."
            )
            500 -> return HttpErrorInfo(
                "Server bermasalah",
                "Ini masalah di sisi server, bukan di HP-mu. Coba muat ulang sebentar lagi."
            )
            502 -> return HttpErrorInfo(
                "Gateway buruk",
                "Server perantara gagal mendapatkan jawaban dari server aslinya. Coba muat ulang sebentar lagi."
            )
            503 -> return HttpErrorInfo(
                "Layanan tidak tersedia",
                "Server sedang perawatan atau kewalahan. Coba lagi sebentar lagi."
            )
            504 -> return HttpErrorInfo(
                "Gateway kehabisan waktu",
                "Server perantara menunggu terlalu lama. Coba muat ulang sebentar lagi."
            )
        }
        return if (status >= 500) {
            HttpErrorInfo(
                "Server bermasalah",
                "Server mengembalikan kode galat $status. Coba muat ulang sebentar lagi."
            )
        } else {
            HttpErrorInfo(
                "Halaman tidak dapat ditampilkan",
                "Server mengembalikan kode galat $status. Periksa alamatnya, lalu coba lagi."
            )
        }
    }

    // Kode error WebViewClient (nilai cerminan android.webkit.WebViewClient,
    // ditulis eksplisit di sini supaya file ini tetap murni/JVM-testable
    // tanpa android.jar; jangan ubah nilainya tanpa memeriksa API Android).
    const val ERROR_UNKNOWN = -1
    const val ERROR_HOST_LOOKUP = -2
    const val ERROR_CONNECT = -6
    const val ERROR_IO = -7
    const val ERROR_TIMEOUT = -8
    const val ERROR_FAILED_SSL_HANDSHAKE = -11
    const val ERROR_FILE_NOT_FOUND = -14

    /** Kategori pesan error jaringan (iOS `loadErrorMessage`). */
    enum class LoadErrorCategory { HOST, CONNECT, OFFLINE, TIMEOUT, SSL, DEFAULT }

    /**
     * Kategori untuk [errorCode]. Android WebView tidak melaporkan kode
     * offline yang berbeda: kegagalan tanpa koneksi muncul sebagai
     * HOST_LOOKUP/CONNECT, jadi OFFLINE tidak pernah dipetakan dari kode
     * di sini (pesannya tetap ada di [loadErrorMessage] untuk kelak,
     * bukan dipakai untuk menebak penyebab dari kode yang bukan offline).
     */
    fun loadErrorCategory(errorCode: Int): LoadErrorCategory = when (errorCode) {
        ERROR_HOST_LOOKUP -> LoadErrorCategory.HOST
        ERROR_CONNECT, ERROR_IO -> LoadErrorCategory.CONNECT
        ERROR_TIMEOUT -> LoadErrorCategory.TIMEOUT
        ERROR_FAILED_SSL_HANDSHAKE -> LoadErrorCategory.SSL
        else -> LoadErrorCategory.DEFAULT
    }

    /**
     * Pesan error jaringan (iOS `loadErrorMessage`, kolom "id").
     * Kategori tak dikenal (DEFAULT): [description] apa adanya kalau
     * tidak kosong — error tak dikenal tidak diganti pesan karangan;
     * pesan generik hanya sebagai fallback deskripsi kosong.
     */
    fun loadErrorMessage(errorCode: Int, description: String?): String {
        val category = loadErrorCategory(errorCode)
        if (category == LoadErrorCategory.DEFAULT) {
            val verbatim = description?.trim().orEmpty()
            if (verbatim.isNotEmpty()) return verbatim
        }
        return when (category) {
            LoadErrorCategory.HOST -> "Host tidak ditemukan. Alamatnya mungkin salah eja, atau DNS yang aktif (mis. AdGuard) memblokir alamat ini. Coba matikan DNS/AdGuard, lalu muat ulang."
            LoadErrorCategory.CONNECT -> "Tidak dapat terhubung ke server. Server tidak menjawab, atau DNS yang aktif (mis. AdGuard) menghalangi alamat ini. Coba matikan DNS/AdGuard, lalu muat ulang."
            LoadErrorCategory.OFFLINE -> "Tidak ada koneksi internet. Periksa Wi-Fi atau data seluler, lalu muat ulang."
            LoadErrorCategory.TIMEOUT -> "Waktu memuat habis. Server lambat atau tidak merespons — coba muat ulang."
            LoadErrorCategory.SSL -> "Koneksi tidak aman: sertifikat situs tidak dapat diverifikasi. Periksa tanggal dan waktu perangkat, atau coba jaringan lain (DNS/proxy bisa ikut campur)."
            LoadErrorCategory.DEFAULT -> "Halaman gagal dimuat. Periksa alamat dan koneksi, lalu coba muat ulang."
        }
    }

    /**
     * Host tanpa awalan "www." + huruf kecil (iOS `bareHost`), dipakai
     * sheet untuk menampilkan alamat. Perlindungan "kegagalan host
     * lain" iOS di Android sudah ditanggung `isForMainFrame` di
     * fragment, bukan oleh perbandingan host di sini.
     */
    fun bareHost(host: String?): String? {
        var h = host?.lowercase()?.trim().orEmpty()
        if (h.isEmpty()) return null
        if (h.startsWith("www.")) h = h.substring(4)
        return h.ifEmpty { null }
    }
}
