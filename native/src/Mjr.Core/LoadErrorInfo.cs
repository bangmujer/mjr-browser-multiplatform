namespace Mjr.Core;

/// <summary>
/// Info sheet error muat halaman (port iOS loadErrorSheet, Opsi D,
/// v1.2.84: sheet yang sama dipakai untuk error jaringan DAN status
/// HTTP). Bahasa Indonesia saja di desktop (UI desktop berbahasa
/// Indonesia; tabel 6 bahasa iOS tidak di-port — perbedaan yang
/// didokumentasikan, bukan klaim). Pesan DNS tetap dijaga
/// ("mungkin diblokir") seperti iOS: aplikasi tidak bisa membuktikan
/// filter DNS memblokir host.
/// </summary>
public sealed record LoadErrorInfo(
    string Title,
    string Message,
    string Address,
    int Code,
    bool IsHttpError)
{
    public const int AbortedCode = -3; // CEF ERR_ABORTED: navigasi dibatalkan (navigasi baru) — bukan error halaman.

    /// <summary>Error jaringan (kode CEF negatif) harus ditampilkan? Aborted tidak pernah.</summary>
    public static bool ShouldShowNetworkError(int code) => code != AbortedCode && code != 0;

    /// <summary>Sheet untuk kegagalan muat jaringan (DNS, koneksi, timeout, SSL).</summary>
    public static LoadErrorInfo ForNetworkError(int code, string url)
    {
        var category = CategorizeNetworkError(code);
        var message = category switch
        {
            "host" => "Host tidak ditemukan. Alamatnya mungkin salah eja, atau DNS yang aktif (mis. AdGuard) memblokir alamat ini. Coba matikan DNS/AdGuard, lalu muat ulang.",
            "connect" => "Tidak dapat terhubung ke server. Server tidak menjawab, atau DNS yang aktif (mis. AdGuard) menghalangi alamat ini. Coba matikan DNS/AdGuard, lalu muat ulang.",
            "offline" => "Tidak ada koneksi internet. Periksa Wi-Fi atau data seluler, lalu muat ulang.",
            "timeout" => "Waktu memuat habis. Server lambat atau tidak merespons — coba muat ulang.",
            "ssl" => "Koneksi tidak aman: sertifikat situs tidak dapat diverifikasi. Periksa tanggal dan waktu perangkat, atau coba jaringan lain (DNS/proxy bisa ikut campur).",
            _ => "Halaman gagal dimuat. Periksa alamat dan koneksi, lalu coba muat ulang.",
        };
        return new LoadErrorInfo("Halaman tidak dapat dibuka", message, DisplayAddress(url), code, IsHttpError: false);
    }

    /// <summary>Sheet untuk status HTTP error (>= 400) — judul/pesan per kode dari tabel iOS (id).</summary>
    public static LoadErrorInfo ForHttpStatus(int status, string url)
    {
        var (title, message) = status switch
        {
            400 => ("Permintaan buruk", "Server tidak memahami permintaan ini. Coba periksa alamatnya, lalu muat ulang."),
            401 => ("Perlu masuk dulu", "Halaman ini memerlukan login. Masuk dulu di situsnya, lalu coba lagi."),
            403 => ("Akses ditolak", "Server menolak permintaan ini. Halaman ini mungkin butuh izin khusus atau diblokir untuk lokasimu."),
            404 => ("Halaman tidak ditemukan", "Alamat ini tidak ada di server — mungkin sudah dipindah, diganti nama, atau dihapus. Periksa ejaan alamatnya."),
            405 => ("Metode tidak diizinkan", "Alamat ini tidak menerima cara akses ini. Biasanya terjadi pada tautan atau formulir yang sudah kedaluwarsa."),
            408 => ("Server kehabisan waktu", "Server terlalu lama merespons. Periksa koneksimu, lalu muat ulang."),
            410 => ("Halaman sudah dihapus", "Halaman ini sudah dihapus permanen dari server dan tidak akan kembali."),
            429 => ("Terlalu banyak permintaan", "Kamu mengirim terlalu banyak permintaan dalam waktu singkat. Tunggu sebentar, lalu muat ulang."),
            500 => ("Server bermasalah", "Ini masalah di sisi server, bukan di perangkatmu. Coba muat ulang sebentar lagi."),
            502 => ("Gateway buruk", "Server perantara gagal mendapatkan jawaban dari server aslinya. Coba muat ulang sebentar lagi."),
            503 => ("Layanan tidak tersedia", "Server sedang perawatan atau kewalahan. Coba lagi sebentar lagi."),
            504 => ("Gateway kehabisan waktu", "Server perantara menunggu terlalu lama. Coba muat ulang sebentar lagi."),
            _ => ($"Error HTTP {status}", $"Server mengembalikan status {status}. Coba muat ulang."),
        };
        return new LoadErrorInfo(title, message, DisplayAddress(url), status, IsHttpError: true);
    }

    /// <summary>Alamat tampil: host bila bisa diparse, selain itu URL penuh (seperti iOS).</summary>
    public static string DisplayAddress(string url)
    {
        try
        {
            var host = new Uri(url).Host;
            return string.IsNullOrEmpty(host) ? url : host;
        }
        catch
        {
            return url;
        }
    }

    /// <summary>
    /// Kategori dari kode error CEF (net_error_list.h): -105 host tidak
    /// ditemukan, -106 tidak ada internet, -118 timeout, -102/-101
    /// koneksi, -200..-219 sertifikat. Kode lain = default.
    /// </summary>
    private static string CategorizeNetworkError(int code) => code switch
    {
        -105 => "host",
        -106 => "offline",
        -118 => "timeout",
        -102 or -101 => "connect",
        >= -219 and <= -200 => "ssl",
        _ => "default",
    };
}
