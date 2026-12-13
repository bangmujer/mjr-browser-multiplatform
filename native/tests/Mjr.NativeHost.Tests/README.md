# Mjr.NativeHost.Tests — harness uji murni

Harness console tanpa framework uji dan tanpa jaringan: file logika
host di-link dari `native/src/Mjr.NativeHost/` (kecuali `Program.cs`,
titik masuk host). Menjalankannya butuh `dotnet` dan entri proyek ini
di `Mjr.sln` (pekerjaan main agent — salinan Bagian 1 dilarang
menyentuh sln):

```sh
dotnet run --project native/tests/Mjr.NativeHost.Tests
```

Keluar 0 bila semua pemeriksaan lulus, 1 bila ada yang gagal.
Cakupan: framing biner, parsing pesan, aturan capture, file
`extension-seen`, penulisan job atomik (termasuk "cookie tidak
pernah tertulis ke disk"), store recent dari file, dan dispatcher
(fallback aman, verdict, wake gagal → tidak ada job).

Compile dan perilaku runtime BELUM TERBUKTI (tidak ada `dotnet` di
VM penulisan). File-file di sini BARU; tidak ada test lama yang
diubah (di salinan ini memang belum ada proyek test).
