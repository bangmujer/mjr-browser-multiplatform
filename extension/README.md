# MJR Browser — browser extension (rebrand of the upstream extension)

Version `0.1.0`. This folder is a rebranded copy of the `extension/`
folder from Mister Download Manager
(https://github.com/anefzaoui/misterdownloadmanager); see `NOTICE.md`
for attribution and the GPLv3 licence. The native-messaging host name
is `com.mjrbrowser.host`.

Status: copied and rebranded only. It has NOT been tested end-to-end
against an MJR Browser native host yet, and no store listing exists.
Do not claim that the extension works until that test has been done.

## Which manifest to use

- Chrome / Edge / Brave / Opera / Vivaldi (Chromium, MV3):
  `manifest.json`.
- Firefox (MV3): rename/copy `manifest.firefox.json` to `manifest.json`
  in a separate copy of this folder before loading — do not overwrite
  the Chromium manifest in this folder.
- Safari: `manifest.safari.json` is the starting manifest for the
  manual Apple steps below; Safari needs a native app wrapper built
  with Xcode, which is not part of this folder.

## Load Unpacked — Chrome / Chromium (manual, developer mode)

1. Open `chrome://extensions/` (or the equivalent page in Edge/Brave/
   Opera/Vivaldi).
2. Turn on **Developer mode**.
3. Click **Load unpacked** and choose this `extension/` folder
   (the one containing `manifest.json`).
4. The extension appears as "MJR Browser". A hand-loaded copy does
   not update itself; repeat these steps for a newer copy.
5. The extension only connects when the MJR native host
   (`com.mjrbrowser.host`) is installed and running. Without it, the
   popup reports that MJR Browser is not installed / not reached —
   that is expected until the host side is installed.

## Temporary add-on — Firefox (manual)

1. Open `about:debugging#/runtime/this-firefox`.
2. Click **Load Temporary Add-on…** and choose the `manifest.json`
   in a copy of this folder prepared with `manifest.firefox.json`
   (see above).
3. A temporary add-on is removed when Firefox restarts; repeat the
   steps after a restart. There is no AMO (addons.mozilla.org)
   listing for this rebrand.

## Safari

Safari needs manual Apple steps that are not in this folder: create a
Safari Web Extension target in Xcode from `manifest.safari.json`,
sign it with an Apple Developer account, and ship it inside a macOS/iOS
app. No Safari store listing is claimed or included here.

## Notes

- The extension name/description are rebranded in the `en` and `id`
  locales only. Other locales still show the upstream wording for
  most strings; they fall back to `en` for the name/description.
- The "Support" link in the popup still points at the upstream
  author's GitHub Sponsors page (left untouched from upstream).
  Treat it as an upstream artefact, not an MJR donation link, until
  a coordinator decision says otherwise.
- Help links in the extension point at the MJR Browser repository
  README (https://github.com/bangmujer/mjr-browser-multiplatform);
  there is no separate MJR help page for the extension yet.

---

*Bagian di bawah ini digabungkan koordinator dari dokumen packaging (cara daftar host, cara uji, batasan).*

## 3. Cara daftar host — lewat jendela Tools "Ekstensi Browser" di MJR

Pendaftaran host adalah langkah yang menghubungkan ID ekstensi di
atas dengan native host MJR, supaya browser mengizinkan ekstensi
memanggil host (`allowed_origins` di manifest host harus memuat
ID ekstensi yang sedang terpasang).

1. Buka app desktop MJR Browser (Windows/Linux).
2. Buka jendela Tools **"Ekstensi Browser"** di MJR, dan ikuti
   langkah pendaftaran host yang ditampilkan di jendela itu.
   Masukkan/gunakan ID ekstensi yang dicatat pada §1 langkah 5
   (Chrome) atau §2 langkah 4 (Firefox).
3. Selesaikan pendaftaran sampai jendela itu menyatakan host
   terdaftar untuk ID tersebut.
4. Tutup SEMUA jendela browser yang bersangkutan, lalu buka lagi —
   browser membaca pendaftaran host saat start.

> Catatan: jendela Tools "Ekstensi Browser" (`BrowserExtensionWindow`) kini ada di tree gabungan ini; perilaku pendaftarannya sendiri belum terbukti di perangkat — jangan klaim pendaftaran berhasil sebelum jendela itu sendiri menyatakannya dan uji §4 lolos.

Untuk pendaftaran manual di Linux (tanpa jendela Tools), lihat
`native/src/Mjr.NativeHost/PUBLISHING.md` §3 (lokasi manifest
`~/.mozilla/native-messaging-hosts/` dan
`~/.config/google-chrome/NativeMessagingHosts/` + langkah salin
manifest). Pendaftaran manual dan pendaftaran lewat jendela Tools
harus menghasilkan manifest yang sama — bila keduanya berbeda,
yang berlaku adalah yang membuat uji §4 lolos.

## 4. Cara uji — klik unduhan di Chrome, job masuk antrean MJR

Uji ini BELUM pernah dibuktikan; jalankan persis seperti tertulis
dan catat hasilnya:

1. Pastikan MJR Browser sudah terinstal dari build yang memuat
   `Mjr.NativeHost` (lihat `PUBLISHING.md`), ekstensi sudah
   terpasang dan nyala (§1), dan host sudah terdaftar untuk ID
   ekstensi yang sedang terpasang (§3).
2. Pastikan MJR Browser sedang berjalan (atau, bila desain final
   menyatakan host dapat membangunkan/menjalankan MJR sendiri,
   catat perilaku yang benar-benar terjadi — jangan diasumsikan).
3. Di Chrome, buka halaman yang berisi tautan unduhan yang
   didukung, dan klik unduhan seperti biasa.
4. Periksa antrean unduhan di MJR Browser: job unduhan yang
   bersangkutan harus masuk ke antrean MJR.
5. Uji dinyatakan lolos HANYA bila job benar-benar terlihat di
   antrean MJR. Bila unduhan malah jalan di Chrome, tidak ada job
   yang masuk, atau muncul error, catat persis apa yang terjadi
   (pesan error, apakah MJR berjalan, ID ekstensi saat itu) dan
   periksa dulu: apakah ID ekstensi berubah sejak pendaftaran (§5),
   apakah browser sudah di-restart setelah pendaftaran, dan apakah
   host terdaftar untuk ID yang sekarang.
6. Ulangi uji yang sama di Firefox bila ekstensi Firefox sudah ada,
   dengan mengingat batasan sementara di §2.

## 5. Batasan — jujur

- **Store listing belum ada.** Ekstensi ini belum diajukan ke
  Chrome Web Store maupun Firefox Add-ons (AMO), dan belum ada
  ID store, belum ada halaman listing, belum ada proses review
  yang berjalan. Satu-satunya cara memasang saat ini adalah
  Load Unpacked / Temporary Add-on di atas. Pengajuan store
  adalah pekerjaan terpisah yang berutang (oleh main agent/user).
- **Safari butuh langkah manual Apple.** Safari tidak memakai
  Chrome Web Store, Firefox Add-ons, Load Unpacked, atau
  native-messaging manifest yang sama. Ekstensi Safari harus
  dibangun/ditandatangani lewat alur Apple (Safari Web Extension
  di Xcode, App Store / distribusi Apple) — langkah itu TIDAK
  tercakup dokumen ini dan belum dikerjakan. Jangan berasumsi
  ekstensi ini jalan di Safari.
- **ID unpacked berubah-ubah — `allowed_origins` harus didaftarkan
  ulang bila ID berubah.** ID ekstensi unpacked/temporary tidak
  stabil seperti ID store: menghapus lalu memasang ulang, memuat
  ulang sebagai temporary add-on di Firefox, atau memindahkan
  folder ekstensi dapat menghasilkan ID baru. Manifest host hanya
  mengizinkan ID yang tertulis di `allowed_origins`; ID baru =
  host menolak panggilan = uji §4 gagal. Setiap ID berubah,
  ulangi pendaftaran §3 dengan ID yang baru, lalu restart browser.
- **Belum terbukti.** Tidak ada bukti compile, publish, instalasi,
  registrasi, atau uji perangkat untuk ekstensi maupun host pada
  saat dokumen ini ditulis. Green build bukan bukti — hanya uji
  perangkat (§4) yang membuktikan.
- **Tidak ada secret/kunci/token/cookie** yang dipakai atau
  ditulis dalam pekerjaan dokumen ini.
