# Mjr.NativeHost — host native messaging ekstensi browser MJR

Host console C# (.NET 8, tanpa package eksternal) yang diluncurkan
browser untuk ekstensi MJR. Nama host BARU: **`com.mjrbrowser.host`**.

> Status: kode ditulis cermat dari sumber upstream yang dibaca
> langsung, tetapi **compile dan perilaku runtime BELUM TERBUKTI**
> (tidak ada `dotnet` di VM penulisan). Jangan klaim host ini jalan
> sebelum `dotnet build` + uji framing end-to-end lewat. Lihat
> "Berutang" di bawah.

## Sumber upstream yang dibaca langsung

- `crates/nmhost/src/main.rs` — framing stdio u32 LE + JSON, struct
  `Message`/`FetchedWith`/`SubIn`/`LookupAsk`/`PollAsk`/`PickAsk`/
  `Notice`/`Reply`, `START_WAIT` 20 detik, dispatch
  download/link/video/menu/recent/poll/pick/lookup/notice, `verdict`,
  `read_message`/`write_message`, `deliver` (bangunkan app).
- `crates/nmhost/tests/host.rs` — host dijalankan sebagai program
  sungguhan lewat stdin/stdout ber-framing, dengan folder data
  sendiri dan app palsu; pola pengujian itu yang diikuti harness
  uji di `native/tests/Mjr.NativeHost.Tests/` (tanpa framework uji,
  tanpa jaringan).
- `crates/ipc/src/extension.rs` — `valid_id`/`store_id`/
  `chromium_ids`/`store_page`, file `extension-seen` berisi
  `browser\tversi` per baris, `mark_seen`/`seen`/`seen_browsers`.
- `crates/ipc/src/capture.rs` — `CaptureRules`: `takes_torrents`/
  `takes_magnets`/`too_small`/`auto_type`/`captures`/`capture_off`/
  `accepts`/`site_excluded`/`panel_on`, `DEFAULT_AUTO_TYPES`,
  `DEFAULT_EXCLUDED_SITES`, `upgraded_types`, `browser_named`,
  `host_of`, wildcard situs/alamat.
- `crates/ipc/src/api.rs` (sebagian) — `VideoLookupAnswer` +
  status `lookup::*`, `RecentAnswer`/`RecentCounts`/`DownloadInfo`,
  `RECENT_BUDGET`.

Skema pesan MENIRU upstream dengan penyesuaian nama/field MJR
seminimal mungkin: field `Message`/`Reply` dipertahankan. Yang
BARU untuk MJR hanyalah: nama host, folder data/antrean, dan skema
file job (di bawah) — tidak ada padanannya di MJR hari ini.

## Protokol

- Framing: u32 little-endian length + JSON UTF-8 di stdin/stdout,
  biner murni. Tidak ada `Console.ReadLine`/`WriteLine` untuk framing.
- Batas pesan: 1 MB (`MAX_MESSAGE` upstream). Pesan yang lebih besar
  dibaca sampai habis lalu dijawab `{"ok":false,"why":"too-large",...}`.
- Setiap pesan yang ter-parse menandai `extension-seen` (seperti
  `serve()` upstream). Setiap tipe pesan yang tidak didukung dijawab
  aman default — **bukan crash, bukan hang** — supaya ekstensi
  fallback ke perilaku browser (filosofi upstream: jawaban tak
  dikenal/gagal dari host harus membuat ekstensi kembali ke perilaku
  browser, bukan error keras).

## Perilaku per pesan

| Pesan | Jawaban / efek |
|---|---|
| `rules` / `hello` | Aturan capture dari file pengaturan (dibaca ulang tiap pesan), `videoLookup: true`. Tidak membangunkan app. |
| `declined` (notice) | Dicatat ke log (tanpa detail privat), `{"ok":true}`. |
| `recent` | Dibaca dari antrean + riwayat JSON MJR (bila dapat dibaca), tanpa membangunkan app. Daftar kosong + `appState:"off"` bila tidak ada data. |
| `downloadAct` | `{"ok":false,"act":{"done":false,"why":"not-supported"},"appState":"off"}` — belum ada kanal ke app berjalan. |
| `videoLookup` / `videoPoll` / `videoPick` | Status aman: `use-window` (lookup di page web & tombol on), `off` (tombol off), `gone` (token tak dikenal host). Tidak membangunkan app; tidak menjalankan yt-dlp. |
| `panel` | `ok` dari `panel_on` + `compact`/`full`/`scale` bila boleh tampil. |
| Perintah menu (`hideSite`, `showSite`, `showDownload`, `openOptions`, `open`, `excludeSite`, `includeSite`) | Bangunkan MJR → tulis job `menu` → `{"ok":true}`; bila MJR tak terkonfirmasi jalan → `not-running`, job tidak ditulis. |
| `links` / `linksPart` | Filter ke URL yang dapat diunduh, validasi part → bangunkan MJR → tulis job `links`. |
| `video` | Validasi page/panel → bangunkan MJR → tulis job `video`. |
| Unduhan (default) | Verdict aturan (`explicit` selalu lolos; URL + `finalUrl` + halaman asal diperiksa; torrent + ukuran minimum). Ditolak aturan → `declined` + `why:"options"`. Lolos → bangunkan MJR → tulis job `download`. |

## Folder & file

- Folder data kanonis (Windows): `%LocalAppData%\MJR Browser\`
  (override pengujian: variabel lingkungan `MJR_HOST_DATA_DIR`).
- `extension-seen` — di folder data app (sama dengan yang dibaca jendela MJR), format upstream
  (`browser\tversi` per baris). Pembacaan aturan/antrean/riwayat
  juga mencoba lokasi lama Mjr.Core (`%APPDATA%\MisterDownloadManager`
  untuk `mjr_settings.json` / `mjr_download_queue.json` /
  `finallink_history.json`, plus nama lama `mdm_*`).
- Antrean job: `%LocalAppData%\MJR Browser\extension-jobs\`,
  satu file JSON per job, nama unik dari kind + stempel + GUID
  (tidak ada bagian nama dari input browser), tulis atomik
  (file `.tmp` + pindah). App MJR wajib menghapus/memindahkan file
  job setelah diproses.
- Log: `<folder data>\logs\mjr-native-host.log` — hanya baris
  "diserahkan ke browser" / lookup, tanpa URL lengkap, cookie,
  token, post body, atau detail jendela privat.

## Skema file job

`ExtensionJob`: `id`, `kind` (`download`/`links`/`video`/`menu`),
`createdAtUtc`, `browser`, `url`, `finalUrl`, `filename`,
`referrer`, `pageUrl`, `size`, `mime`, `post`, `postType`,
`private`, `explicit`, `hasCookies`, `userAgent`, `proxy`,
`proxyPac`, `proxyLogin`, `title`, `src`, `direct`, `part`,
`links`, `linksPart`, `pageImages`, `subs`, `fetchedReferer`,
`fetchedOrigin`, `menuAction`, `menuTarget`, `menuPage`,
`browserHandoff`.

**Keputusan keamanan:** cookie/`cookieJar`/akun Google dari browser
TIDAK PERNAH ditulis ke file job maupun log; hanya flag
`hasCookies`. Unduhan terautentikasi membutuhkan kanal IPC
bertoken ke app yang berjalan (berutang, di bawah) — file job di
disk bukan tempat kredensial.

## Aturan capture & pengaturan MJR

`MjrSettings.cs` hari ini **tidak memuat field capture apa pun**,
jadi pembacaan bersifat defensif: `CaptureRules.ParseSettingsJson`
menerima objek datar (field snake_case upstream atau camelCase MJR),
objek di bawah `settings` (bentuk `downloads.json` upstream), atau
`capture`/`captureRules`; field yang hilang/rusak memakai default
upstream (integration on, semua browser, daftar tipe default,
`captureMinKb` 0, torrent belum diputuskan = diambil). File hilang/
rusak → default penuh. Bila app MJR kelak menyimpan aturan capture,
gunakan nama field upstream agar host langsung membacanya.

## Membangunkan MJR Browser

`ProcessBrowserWake`: bila proses MJR belum jalan, cari exe di
direktori host sendiri (`MJRBrowser.exe`, lalu `MjrBrowser.exe`,
lalu `MJR Browser.exe`; override pengujian `MJR_BROWSER_EXE`),
mulai terlepas (stdio dialihkan/dibuang, tanpa argumen — tidak ada
argumen CLI MJR yang terbukti), lalu tunggu sampai 20 detik hingga
file `extension-seen` ada atau proses MJR terdeteksi. Nama exe
pasti dari hasil publish **belum terbukti** — konfirmasi sebelum
publish (lihat "Yang harus diterapkan main agent").

## Yang harus diterapkan main agent (DILARANG di salinan ini)

1. **Mjr.sln**: tambahkan proyek `src\Mjr.NativeHost\Mjr.NativeHost.csproj`
   (GUID proyek baru) + konfigurasi Debug/Release + nested di bawah
   `src`. Salinan ini sengaja tidak menyentuh `Mjr.sln`.
2. **Publish**: `dotnet publish` (framework-dependent, net8.0, TIDAK
   self-contained) dengan exe hasil publish diletakkan BERSAMA exe
   MJR Browser (host mencari exe MJR dari direktorinya sendiri).
   Set `<Version>` csproj selaras `VERSION` repo bila jawaban `version`
   harus bermakna.
3. **Manifest native messaging + registrasi** (pekerjaan agent lain /
   main agent): manifest Chromium (`allowed_origins` = origin ekstensi
   MJR) + Firefox (`allowed_extensions` = ID add-on MJR) bernama
   `com.mjrbrowser.host`, menunjuk exe host; registrasi registry
   Windows / folder host browser. Host ini tidak membawa
   `--register`/`--unregister` (upstream memilikinya; MJR belum).
4. **Pemeriksaan caller** di `Program.cs` (meniru `our_caller`
   upstream) begitu ID/origin ekstensi MJR final.
5. **Sisi app MJR**: pembaca folder `extension-jobs` (hapus/pindah
   setelah proses), pembaca/penulis `extension-seen`, penyimpanan
   aturan capture di pengaturan, kanal IPC bertoken untuk cookie +
   `recent`/`downloadAct`/`videoLookup` yang sebenarnya, dan
   argumen CLI bila app kelak membutuhkannya.
6. **Uji**: `dotnet build` + jalankan harness uji (lihat bawah) +
   uji framing end-to-end dengan browser sungguhan.

## Pengujian

Harness uji murni tanpa jaringan/framework di
`native/tests/Mjr.NativeHost.Tests/` (proyek console yang me-link
file logika host, tanpa mengubah file host). Menjalankannya
membutuhkan `dotnet` dan entri sln (butir 1 di atas) atau
`dotnet run --project native/tests/Mjr.NativeHost.Tests`.
Cakupan: framing (round-trip, header LE, pesan terlalu besar,
EOF), parsing pesan, aturan capture, `extension-seen`, penulisan
job atomik, store recent, dan dispatcher (fallback aman, verdict,
wake gagal → tidak ada job). Lihat README di folder uji.

## Berutang (jujur)

- Compile (`dotnet build`) dan perilaku runtime belum terbukti —
  tidak ada `dotnet` di VM penulisan.
- `LinksPart::valid` persis upstream tidak sempat dibaca langsung;
  validasi di `LinksPart.IsValid()` adalah interpretasi defensif MJR.
- Bentuk persis `RecentAsk`/`RecentAct`/`GoogleAccount`/`BrowserCookie`
  upstream tidak semuanya dibaca dari `crates/ipc/src/lib.rs`; field
  yang tidak pasti diterima secara toleran (node JSON) dan didokumentasikan.
- `RecentAnswer` MJR dibaca dari file (bukan dari app berjalan):
  `speed` selalu 0, `icons` kosong, `share` false, `downloadAct`
  tidak didukung, quality menu selalu `use-window`/`off`/`gone`.
- Pemeriksaan caller (origin/ID ekstensi) belum ada — ID ekstensi
  MJR belum ditetapkan dan tidak ditebak.
- `--register`/`--unregister`/manifest tidak termasuk slice ini.
- Nama exe MJR hasil publish belum terkonfirmasi dari artefak.
- Tidak ada kanal IPC ke app berjalan: host tidak dapat memakai
  cookie browser, tidak dapat menanyakan app yang berjalan, dan
  tidak dapat menjalankan lookup video.
