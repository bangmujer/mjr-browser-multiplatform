# Changelog — MJR Browser (multiplatform)

## Unreleased

### Added

- **Port ekstensi browser + native host (belum terbukti jalan)**: ekstensi pendamping ala Mister Download Manager (anefzaoui/misterdownloadmanager, GPLv3, atribusi di `extension/NOTICE.md`) di-rebrand ke folder root `extension/` (host `com.mjrbrowser.host`, kunci upstream dibuang, versi 0.1.0, varian Chrome/Firefox/Safari) + host C# baru `Mjr.NativeHost` (`native/src/Mjr.NativeHost/`, protokol native messaging u32 LE + JSON, jawaban aman default, START_WAIT 20 detik) yang menulis job unduhan ke folder antrean; intake Windows (`ExtensionIntake` + `ExtensionJobWatcher` + jendela Tools "Ekstensi Browser") memasukkan job ke DownloadManager yang sudah ada. Cookie login diteruskan lewat file job dan file job bercookie dihapus watcher sesudah diproses (keputusan user 2026-12-13). Belum ada bukti compile/publish host di CI, belum ada store listing (pengajuan Chrome Web Store/AMO langkah akun user), belum ada uji perangkat — jangan klaim unduhan dari Chrome/Firefox masuk antrean MJR sebelum uji perangkat membuktikannya. Utang v1: perintah menu, daftar link, dan pemilih kualitas video HLS/DASH ditolak host dengan jawaban unsupported. VERSION tidak di-bump (tetap 0.8.6).

## 0.8.56

### Fixed

- Smoke Android CI dismiss dialog ANR Pixel Launcher sebelum screenshot.

## 0.8.55

### Fixed

- Padding tombol toolbar Linux diperkecil (CSS sama baris tab), lebar minimum jendela muat 1280.

## 0.8.54

### Fixed

- Tombol kanan baris tab Linux di-PackEnd, strip tab menyusut, border tombol buka-ulang utuh.

## 0.8.53

### Fixed

- Padding tombol baris tab Linux diperkecil via CSS, tombol buka-ulang tidak kepotong tepi kanan.

## 0.8.52

### Fixed

- Tombol baris tab Linux (+/incognito/buka ulang) lebar 36px, tidak mepet tepi kanan.

## 0.8.51

### Fixed

- Toolbar Linux dipendekkan labelnya + kolom alamat WidthChars 12, jendela tidak melebihi layar 1280, dropdown cari utuh (terbukti lokal Xvfb).

## 0.8.50

### Fixed

- Start page Linux tidak overflow kanan: scrollbar horizontal Never + kolom cari WidthChars kecil, dropdown mesin cari tampil utuh.

## 0.8.49

### Fixed

- Dropdown mesin cari start page Linux lebar dibatasi 110px, tidak kepotong tepi.

## 0.8.48

### Fixed

- Input AI Android hint pendek + inputType text (tidak wrap); tombol Terjemah Linux tidak kepotong tepi.

## 0.8.47

### Fixed

- Crash launch Android v0.8.46: GridLayout favorit rowCount 0 saat bookmark kosong; kini minimal 1. Logcat smoke CI difilter AndroidRuntime/package.

## 0.8.46

### Fixed

- Start page Android terisi seksi bawaan bila konfigurasi kosong; input AI satu baris; label tab Linux "Tab baru" bukan about:blank.

## 0.8.45

### Fixed

- Start page Linux tampil launch bersih: event alamat about:blank tidak lagi mematikan IsStartPage (akar penyebab kosong). Hint cari Android dipendekkan agar tidak kepotong spinner.

## 0.8.44

### Fixed

- Tombol profil proxy Windows tidak kepotong: baris tombol jadi WrapPanel (temuan QA Wine v0.8.42).

## 0.8.43

### Fixed

- Start page Linux tampil: view CEF native disembunyikan saat halaman awal (sebelumnya menutupi overlay GTK sehingga about:blank kosong). Kolom cari Android satu baris, tidak wrap.

## 0.8.42

### Added

- Port gap iOS v1.3.48–v1.3.52: daftar profil proxy + ganti cepat/Langsung (Windows), hapus data situs ini (cookie+storage+IndexedDB+cache+service worker+OPFS, Windows), ikon app asli IPA/APK di File Saya (Windows), GitHub selalu mobile (Android). Start page Linux tidak lagi memulihkan tab about:blank kosong.

## 0.8.41

### Fixed

- Padding atas halaman Android AI/Unduh/Tools 64dp supaya judul tidak tumpang-tindih toolbar.

## 0.8.40

### Fixed

- Judul halaman AI Android serasi Windows (26sp bold + subjudul).

## 0.8.39

### Fixed

- Judul halaman AI Windows beneran ditambahkan (replace v0.8.38 gagal diam-diam, diakui QA).

## 0.8.38

### Fixed

- Judul halaman AI serasi halaman lain; tombol Terjemahkan Linux tanpa emoji (toolbar lebih ramping).

## 0.8.37

### Changed

- Halaman Download/History/Music/AI/Tools serasi tab browser H1: token judul halaman 26pt, subjudul muted, kartu kaca radius 14, margin halaman 28/24 (permintaan Ruslim "buat serasi sama tab browser").

## 0.8.36

### Fixed

- Toolbar Android ramping: tersisa back/forward/reload/alamat/favorit/tab/menu; tombol sekunder disembunyikan dari baris (akses via menu/halaman Tools).

## 0.8.35

### Fixed

- Smoke Android dismiss dialog ANR Pixel Launcher sebelum screenshot halaman; toolbar Android tombol sekunder disembunyikan (overflow).

## 0.8.34

### Fixed

- Run ulang sesudah Maven Central 429 menggagalkan job Android v0.8.33 (screenshot Windows start page terbukti tampil di runner).

## 0.8.33

### Fixed

- **Root cause exit -1 Windows ketemu**: smoke test salah menjalankan `CefSharp.BrowserSubprocess.exe` (exe pertama alfabet), bukan app. Kini eksplisit `Mjr.Windows.exe`. Loop screenshot Android di-unroll (syntax error sh di emulator runner).

## 0.8.32

### Fixed

- **Toolbar Android overflow**: tombol pil `minWidth 0`, padding 6dp, tinggi 40dp, teks 13sp; kolom alamat singleLine hint pendek. Smoke Android screenshot semua halaman utama (tap bottom nav 5 halaman) tiap build.

## 0.8.31

### Fixed

- Diagnostik smoke Windows diperlebar: Event Log provider Application Error/.NET Runtime/WER 100 entri + nama exe di log (filter lama terlalu sempit, root cause exit -1 belum tertangkap).

## 0.8.30

### Fixed

- **Bug QA v0.8.29**: smoke Windows tidak lagi exit 0 diam-diam — app mati = anotasi error + Event Log + stderr/stdout artefak; find bar Linux `NoShowAll` (tidak tampil sampai Ctrl+F).

## 0.8.29

### Fixed

- **Bug QA v0.8.28**: screenshot Windows ditulis ke `$GITHUB_WORKSPACE/windows-screenshots` (path upload sama, artefak wajib muncul); smoke Android membuka app drawer sesudah home (ikon MJR terlihat); label versi Linux dari `MjrVersion.Current` (bukan v0.8.0 basi); injeksi script Windows guard `Frame.IsValid` (bug Cubmu halaman kosong).

## 0.8.28

### Fixed

- **Emulator Android timeout boot berulang** (#572/#576): step Enable KVM (udev rule) sebelum emulator, API 33 google_apis. Screenshot Windows disimpan path absolut supaya artefak ter-upload.

## 0.8.27

### Fixed

- **Smoke test CI v0.8.26 gagal**: Windows app keluar exit -1 di runner (smoke kini continue-on-error + log, build tidak ikut gagal), emulator Android tidak boot karena akselerasi hardware dimatikan (kini `disable-linux-hw-accel: false` + opsi swiftshader). Linux sukses + screenshot.

## 0.8.26

### Changed

- **Tes semua platform tiap build hijau** (instruksi Ruslim 2026-12-15): runner Windows-saja berakhir — Windows + Android + Linux jalan tiap versi, masing-masing smoke test launch + screenshot artefak (Windows runner, Android emulator + ikon launcher, Linux Xvfb), rilis menampilkan semua aplikasi runner lagi.

## 0.8.25

### Added

- **Ikon aplikasi logo baru di semua platform** (instruksi Ruslim 2026-12-15): dari logo README resmi — Windows `.ico` multi-ukuran 16–256 (EXE/installer/taskbar), Android adaptive icon + launcher/round semua densitas, Linux hicolor 16–512 di paket .deb + `.desktop` Icon=mjr-browser.

## 0.8.24

### Fixed

- **Token MJR Sync tampil tersamar + tombol Salin** (keluhan Ruslim 2026-12-15 dari iPhone): dialog Sync Windows menampilkan token pairing tersamar (6 awal + 4 akhir), tombol salin, penjelasan kolom kosong = pairing otomatis dan passphrase sama di semua perangkat; sesudah pairing token langsung tampil tanpa buka ulang dialog.

## 0.8.23

### Fixed

- **Unit test Android `builtinIdsContainRecorder`**: jumlah builtin userscript kini 13 (collect-offline-page), tes masih mengharapkan 12 sehingga job Android gagal dan screenshot emulator terlewat di v0.8.21. Tes diperbarui ke 13.

## 0.8.22

### Changed

- **Redesain profesional per platform** (master prompt Ruslim 2026-12-15): sistem desain `DESIGN.md` — UI Windows/Linux (desktop) dan Android (mobile) dibedakan, tanpa emoji, ikon vektor lingkaran pastel gaya Perkakas iOS. Windows: `MjrDesign.PastelIcon` diterapkan ke kartu Tools (ikon kiri, judul+subjudul kanan). Linux/Android mengikuti token yang sama.

## 0.8.21

### Added

- **Android runner + screenshot** (permintaan Ruslim 2026-12-15): job Android dinyalakan lagi, smoke test emulator (install APK, buka app, proses wajib hidup) + screenshot halaman awal sebagai artefak `android-screenshots`.

## 0.8.20

### Fixed

- **Channel JS→native mati (QA v0.8.19)**: panel Unduh media muncul tapi klik tidak bereaksi — CefSharp async binding belum di-bind, prelude nonce melewati wrap. Prelude kini BindObjectAsync kelima channel (MjrLog/MjrMedia/MjrShare/MjrDevTools/MjrMeterOCR) lalu wrap nonce. Strip tab overflow tanpa scrollbar.

## 0.8.19

### Fixed

- **Sfile Lewati Timer**: arm sejak halaman file dibuka (perilaku iOS v1.3.19 terbukti), countdown langsung kelewat.

## 0.8.18

### Added

- **Panel unduh media ala IDM**: tombol melayang "Unduh media" muncul di halaman saat video terdeteksi (termasuk YouTube), klik membuka resolver + pilihan kualitas.

### Fixed

- **Ikon kotak kosong (tofu)**: rantai fallback font ikon diperpanjang (Segoe Fluent → MDL2 → Segoe UI Symbol → Noto Sans Symbols 2 → DejaVu Sans), fallback favicon inisial huruf berwarna, tombol tutup tab "×" teks.

## 0.8.17

### Changed

- **Strip tab compact ala Safari Tahoe** (koreksi Ruslim 2026-12-15): tab pil melayang rapat dekat address pill dalam satu baris toolbar, bukan baris terpisah di bawah; pin ikon kecil kiri, drag urut ulang, overflow gulir halus, sidebar 3 keadaan tetap.
- Banner AdBlock halaman awal ikut bahasa UI (minor QA v0.8.16).

## 0.8.16

### Changed

- **Halaman awal ala Safari** (keputusan Ruslim 2026-12-15): tanpa kolom pencarian besar (pencarian lewat address pil), dashboard seksi Favorites/Sering Dikunjungi/Laporan Privasi/Daftar Bacaan/Tab Perangkat Lain/Unduhan Terakhir/Saran, tombol Edit untuk nyala/mati seksi + pilihan wallpaper gradien (aurora/sunset/ocean/graphite/polos) persisten, incognito tanpa data pribadi.

## 0.8.15

### Fixed

- **Entri menu hilang (QA v0.8.13)**: menu titik tiga kini memuat Bilah bookmark, DNS over HTTPS, MJR Sync…, dan Fitur Safari — sebelumnya ShowSyncDialog/BuildDohMenu tidak pernah dipanggil sehingga Sync + DoH tidak bisa diakses. Bookmarks bar auto-refresh sesudah tambah favorit + placeholder saat kosong. Worker MJR Sync produksi memakai KV (bukan R2).

## 0.8.14

### Added

- **Fitur Safari** (pilihan Ruslim 2026-12-15): Web Apps (shortcut Desktop/Start Menu + kelola), Hide Distracting Items (klik elemen, aturan per situs persisten), Profil Pribadi/Kerja/baru (cache CEF terpisah, ganti = restart), Handoff via MJR Sync, Ringkas halaman AI, Mode Fokus (Esc keluar), Sembunyikan IP proxy+DoH (bukan Private Relay).

### Fixed

- **Client MJR Sync diselaraskan ke Worker produksi** (mjr-sync.bangmujer20.workers.dev, KV): pairing POST /pair, Bearer token, PUT/GET /sync/:collection body biner salt16+AES-GCM, X-MJR-Base-Version + konflik 409. Kode Worker produksi disalin ke sync-worker/.
- **i18n minor (QA v0.8.12)**: item combo bahasa tidak diterjemahkan, label bahasa "berlaku langsung", string dinamis unduhan/status lewat kamus.

## 0.8.13

### Added

- **Fitur Chrome** (pilihan Ruslim 2026-12-15): pin tab (ikon saja di kiri, Ctrl+W tidak menutup, persisten), mute tab (indikator bisu; per elemen media via JS karena CefSharp tidak mengekspos SetAudioMuted), split view dua halaman (pemisah bisa digeser, Ctrl+Shift+S), bookmarks bar (Ctrl+Shift+O, klik tengah tab baru), DNS over HTTPS asli via argumen CEF (Google/Cloudflare/Quad9, berlaku sesudah restart).
- **MJR Sync via Cloudflare** (pengganti Chrome Sync): Worker API + R2 payload terenkripsi + KV metadata di `sync-worker/` (wrangler.toml contoh + README deploy), client Windows menu MJR Sync (endpoint custom, token per perangkat, passphrase, Sync sekarang), enkripsi ujung-ke-ujung PBKDF2+AES-GCM, konflik last-write-wins. Deploy menunggu akun Cloudflare pengguna; format sama dengan client iOS/Mac.

## 0.8.12

### Added

- **Windows Hello asli** (pilihan Ruslim 2026-12-15): TFM naik ke net8.0-windows10.0.19041.0 (minimum Windows 10 2004) supaya proyeksi WinRT tersedia; gerbang Kata Sandi memakai UserConsentVerifier lewat interop HWND, fallback PIN aplikasi bila Hello tidak tersedia/ditolak. Syarat: PIN/biometrik Windows terdaftar di Settings.
- **Bahasa UI penuh 6 bahasa** (ID/EN/ES/FR/DE/AR): 646 teks UI diterjemahkan (toolbar, sidebar, Unduh/Riwayat/Musik/AI/Tools, dialog, menu, toast statis), ganti bahasa tanpa restart lewat penerjemah pohon visual, RTL untuk Arab. Teks dinamis berangka tetap apa adanya.

## 0.8.11

### Fixed

- **ffmpeg dibundel di installer Windows** (laporan QA v0.8.10): merge video-only YouTube sebelumnya butuh ffmpeg di PATH sehingga gagal di Windows bersih. CI mengunduh build essentials ffmpeg dan memasang ffmpeg.exe di samping aplikasi; MediaMerger mendahulukan yang dibundel, fallback PATH.
- **Hardening font**: semua FontFamily "Consolas" tunggal jadi rantai fallback (Consolas, Cascadia Mono, Courier New, Segoe UI) dan kolom persen baris unduhan tidak lagi memakai FontFamily eksplisit (crash shaping FailFast di Wine; belum terbukti di Windows asli, QA verifikasi ulang).

## 0.8.10

### Fixed

- **Kandidat YouTube video ≤720p (laporan QA v0.8.9)**: video-only kini dipasangkan dengan audio di semua tinggi (sebelumnya hanya >720p, jadi video tanpa stream muxed hanya keluar "Audio saja"), dedupe per resolusi, H.264/avc1 didahulukan, audio mp4 terbaik dipilih untuk merge.
- **Glyph ikon unduhan/File Saya**: emoji diganti glyph Segoe Fluent dengan FontFamily fallback eksplisit (Segoe UI Symbol/Segoe UI) supaya shaping font yang tidak ada tidak FailFast.

## 0.8.9

### Added

- **Tab overview grid** (port TabOverviewView iOS): kartu tab dengan snapshot opsional, pencarian, seksi grup, dan seksi tidak aktif lebih dari 21 hari dengan tombol tutup massal.
- **AI projects + buat gambar**: filter sesi per proyek, kelola/pindah sesi antar proyek, dan dialog Buat gambar (endpoint images/generations provider bentuk-OpenAI; Gemini/Claude ditolak jujur) yang menyimpan hasil ke folder unduhan.
- **Forensik exporter lengkap**: Salin Postman/OpenAPI/Insomnia/PHP, Buat userscript, Token & resep (nilai dimasking), dan Deteksi GraphQL dari rekaman forensik.
- **Platform**: Picture-in-Picture video dari menu titik tiga; kunci PIN aplikasi untuk Kata Sandi tersimpan (Windows Hello asli belum aktif — butuh proyeksi WinRT); skala antarmuka 80-150% (chrome saja); tema Premium Dark/Light; bahasa antarmuka 6 bahasa untuk menu utama (Arab RTL).
- **Unduhan lanjutan**: maks file bersamaan default 5 dengan antrean yang benar-benar mengisi semua slot, batas kecepatan global KB/s, mode cepat 60 koneksi, unduhan baru mulai jeda, lanjutkan antrean otomatis saat dibuka, matikan PC setelah semua selesai (hitung mundur 60 detik bisa batal), segment bar per koneksi di detail job, Ulang dari awal, Gabung audio dari detail, dan aksi massal multi-select (jeda/lanjut/hapus terpilih). Pengaturan di Tools → Pengaturan unduhan.

- **Tawaran simpan login** saat submit form kata sandi (HTTPS saja, incognito dibuang, jangan-tanya-lagi per host; kata sandi tidak pernah ke log), **QR halaman ini**, **Bagikan sesi**, **Lihat source halaman**, **Paste Link** di halaman awal, dan **Cari pengaturan** (hub searchable). Mode kompatibilitas UA per situs ternyata sudah ada.
- **Impor Ekstensi** dari .zip/.crx (CRX2/CRX3)/folder dengan dialog izin sebelum pasang (aktif sesudah restart; tanda tangan CRX tidak diverifikasi). Sekalian memperbaiki bug lama: ekstensi unpacked tidak pernah termuat karena filter `--load-extension` memakai Directory.Exists untuk path berkas.
- **Musik lanjutan**: antrean putar, shuffle, repeat mati/semua/satu, artwork tertanam (ID3/FLAC/MP4), mini player lintas halaman, sleep timer dengan fade.
- **File Saya lanjutan**: penampil plist (XML+biner), hex, SQLite (parse manual hanya-baca), CSV tabel, Buka sebagai…, Favorit, Baru Dihapus (sampah aplikasi, bisa pulihkan), dan Pindah berkas. Hapus kini memindah ke Baru Dihapus, bukan permanen.

### Fixed

- **Crash startup v0.8.7/v0.8.8 (laporan QA Wine)**: ThemeManager memutasi `brush.Color` pada SolidColorBrush token Mjr* dari ResourceDictionary yang frozen/read-only, sehingga aplikasi crash sebelum jendela tampil. Sekarang resource brush diganti baru (pemakaian Mjr* DynamicResource), termasuk aksen Windows dan palet Premium.

### Changed

- **Catatan rilis ringkas**: deskripsi halaman rilis GitHub dipotong (bullet kalimat pertama, maks 8 per seksi) dan aset berversi lama di rilis latest dibersihkan otomatis; detail lengkap tetap di CHANGELOG.md ini.

## 0.8.8

### Added

- **Port gap iOS ke Windows, batch 1** (instruksi Ruslim 2026-12-15; runner CI Windows saja selama rangkaian ini, Linux/Android menyusul): default sidebar rel ikon saja supaya konten web jadi pusat; **toast unduhan selesai** kanan bawah (klik membuka halaman Unduh, bisa dimatikan di Tools → Penyimpanan, port `notificationsEnabled` iOS); **kartu Add Torrent** di Tools (port TorrentAddView — tempel magnet atau pilih file .torrent, pratinjau nama/info hash/tracker/ukuran, masuk antrean yang sama); **Duplikat tab + Tutup semua tab** (menu klik-kanan pil tab + menu overview); tombol **Dari clipboard** di halaman Unduh (port Add from Clipboard); **info penyimpanan** di Tools (cache browser, folder unduhan, sisa disk) + **Hapus cache browser** (Cache/Code Cache/GPUCache saja, cookie/login tidak disentuh). Batch 2 di versi yang sama: **manajer bookmark** (cari/buka/hapus + impor/ekspor HTML Netscape dari Chrome/Safari/Firefox, duplikat dilewati); **riwayat back/forward per tab** (klik-kanan tombol kembali/maju, dicatat sendiri karena CefSharp tidak mengekspos riwayat navigasi); **Unduh semua gambar/media (ZIP)** dari menu titik tiga (maks 100 berkas, yang gagal dihitung jujur); **shield per situs** di dialog Pengaturan situs (status AdBlock + tracking protection + **Bekukan timer di situs ini** — interval lama dibersihkan, timer baru dilumpuhkan). Batch 3 di versi yang sama: **Laporan Privasi Activity Rings** (tiga cincin 7 hari — pelacak diblokir/situs dikunjungi/host unik — + pelacak & situs terbanyak 30 hari, dari BlockStatsStore baru; blokir hanya terhitung saat mode Ketat nyala dan dicatat di Windows/Linux); **Cookie situs ini** (daftar nama/domain/HttpOnly/Secure tanpa nilai, hapus per cookie atau semua); **Hapus Data** per kategori (riwayat, semua cookie, cache, daftar bacaan, statistik blokir, bookmark — tidak ada yang terhapus tanpa centang); **sponsored-feed hiding** userscript bawaan baru (kiriman Sponsored/Bersponsor/Promoted di Facebook/Instagram/X/YouTube disembunyikan, kosmetik, saklar di Userscripts). Batch 4a di versi yang sama: **pemutar Musik & Video** menggantikan placeholder (pustaka audio/video dari folder unduhan, putar/jeda/berhenti/sebelumnya/berikutnya, seek, volume, lanjut otomatis ke berkas berikutnya, Buka berkas dari mana saja; mesin MediaElement WPF — format yang didukung mengikuti codec Windows); **editor File Saya** (edit teks monospace maks 2 MB, Info + SHA-256, kompres ZIP per berkas, folder baru, impor berkas, daftar Terbesar, pencari Duplikat isi identik). Belum terbukti di Windows asli — verifikasi lokal build Release 0 error.

## 0.8.7

### Security

- **Nonce bridge JS → native (Windows, Linux, Android)**: kelima channel `MjrLog/MjrMedia/MjrShare/MjrDevTools/MjrMeterOCR` yang terekspos ke semua situs kini wajib membawa nonce per tab/WebView (16 byte acak) yang hanya hidup di closure prelude injeksi; pesan tanpa nonce yang cocok dibuang, jadi situs tidak bisa lagi spoof media/share/forensik atau menyelesaikan `EvalAsync`. Flag tracking-protection Ketat yang sebelumnya tidak diteruskan di Windows kini disambungkan (paritas Linux/Android).
- **Allowlist skema link AI (Windows)**: hyperlink markdown AI hanya `http/https` yang bisa diklik; skema lain (`file:`, handler protokol Windows, dll.) tampil sebagai teks biasa dan tidak pernah di-`Process.Start`. URL rusak tidak lagi berpotensi crash.
- **Token berbagi berkas LAN diperkeras**: token 4 byte → 16 byte (128-bit), perbandingan waktu-tetap, dan rate-limit per IP (10 percobaan token gagal dalam 5 menit → IP diblokir 5 menit dengan 429).
- **Autofill wajib HTTPS (Windows, Linux, Android)**: kata sandi tersimpan tidak lagi diisi ke halaman HTTP (pengecualian loopback); sebelumnya host cocok saja sudah cukup.
- **Kolom rahasia tersembunyi (Windows)**: kunci API AI, kunci debrid, dan cookie ndus Terabox kini `PasswordBox`, bukan teks polos.

### Added

- **Redesign UI/UX Windows H1 — Safari Asli + Kontrol Chrome** (keputusan Ruslim 2026-12-15, dari audit langsung di Wine): satu toolbar ramping pil kaca ala Safari Tahoe (pil sidebar+dropdown, back/forward tersegmentasi, pil alamat di tengah dengan domain di tengah + gembok HTTPS + reload di dalam pil, pil bagikan/tab baru/overview) ditambah avatar profil + menu titik tiga ala Chrome; aksi sekunder pindah ke menu titik tiga sehingga toolbar tidak pernah overflow/terpotong lagi. Tab pil melayang berfavicon di baris bawah toolbar. Sidebar 3 keadaan — penuh / rel ikon saja / sembunyi total — toggle toolbar + `Ctrl+Shift+B`, diingat antar-restart (`MjrSettings.SidebarState`). Tema terang/gelap mengikuti Windows (termasuk perubahan saat berjalan), aksen mengikuti warna aksen Windows, backdrop Mica di Windows 11 dengan fallback solid. Ikon vektor Segoe Fluent Icons menggantikan emoji (tidak ada lagi tofu). Saran alamat dari riwayat + favorit ala omnibox. Esc menutup semua dialog. Label versi sidebar + Tentang membaca `MjrVersion.Current` (sebelumnya basi "v0.8.0"). Halaman Musik jadi keadaan kosong yang jujur (sebelumnya teks dev "dibangun di slice berikutnya"). Label "Tempel link" + "Checksum (opsional)" di halaman Unduh. Status bar tidak lagi nyangkut "Memuat…". Target klik toolbar 36px + tooltip + nama aksesibilitas. Belum terbukti di Windows asli — verifikasi lokal: build Release 0 error + harness; tampilan/Mica/ikon perlu uji perangkat Ruslim.
- **Pintasan Ctrl+Shift+B** di pemetaan bersama (`Mjr.Core.KeyboardShortcuts` + cerminan Kotlin): toggle sidebar di Windows; Linux/Android menerima pemetaan tapi belum punya sidebar 3 keadaan (tidak berpengaruh di sana).

### Fixed

- **"Unduh video" di halaman YouTube**: detektor media tidak pernah menangkap URL di watch page (MSE `blob:`), jadi tombol selalu menjawab "Belum ada media terdeteksi". Kini halaman tonton YouTube (watch/shorts/live/youtu.be) diarahkan ke resolver link yang sama seperti Tempel Link.
- **Dua tes meter Android yang gagal di head sebelumnya**: `V083ETest.voltageWithFewerThanThreeDigitsReturnsReadingUnchanged` contohnya keliru ("22,9" punya 3 digit total dan memang ternormalisasi jadi "229", sama seperti port iOS di `Mjr.Core`) — contoh diganti fase 2 digit sungguhan; `MeterTextLines.firstNumberToken("88,")` kini mengembalikan "88" (pemisah ekor dibuang sebelum cek valid — sebelumnya kode pemotongan tidak pernah tercapai untuk kasus itu).

## 0.8.6

### Added

- **Proxy merata ke klien internal (F1 ronde 2, Android only)**: pengaturan proxy yang sama (`MjrProxy.resolve*`, HTTP/SOCKS5, host/port) kini diterapkan lewat pembawa murni baru `ProxySettings` + `MjrProxy.openConnection` — tanpa mengubah signature API lama (overload/konstruktor baru + jalur lama mendelegasi dengan proxy null = langsung seperti sebelumnya) — ke: `YoutubeClient` (Innertube), `MegaClient` (`fileInfo`/`folderFiles`/`folderFileUrl`; `DownloadManager.downloadMega` ikut ter-wire), `CloudClients` (Drive/MediaFire/PixelDrain/GoFile; `dropboxDirect` murni ubah-string, tanpa koneksi), `TeraboxClient` + `CobaltClient` (konstruktor sekunder), `LinkResolver` (short-link + probe HEAD + penerusan ke semua sub-klien; ter-wire dari Downloads, Remote Control, dan agen AI), `PageTranslate` (`translateTextsViaProxy`/`translateCollectedViaProxy`, ter-wire dari BrowserFragment), `AiTools.fetch_url` (via `IAiToolContext.proxySettings` ber-default null, di-override konteks Android), dan pemuat favicon di `BrowserFragment` (gagal = globe seperti sebelumnya, tanpa retry langsung). Tidak ada fallback diam-diam: proxy nyala + tak terjangkau = error yang kelihatan di jalur masing-masing. DNS kustom tetap hanya tersimpan, tidak dipakai. Diuji `F1ProxyTest` (resolusi murni per klien, tanpa jaringan).

- **Sheet error halaman ala iOS 1.2.84 (Android only, F2)**: `BrowserFragment` kini memakai `WebViewClient.onReceivedError` + `onReceivedHttpError` (frame utama saja, host gagal harus cocok dengan host halaman yang dituju) yang menampilkan bottom sheet yang sama untuk error jaringan dan error HTTP: grabber, ikon peringatan, judul "Halaman tidak dapat dibuka", pesan per status/kategori, alamat (host) + kode error, tombol Muat Ulang (lebar penuh), Salin alamat (URL penuh), Tutup. Navigasi tetap diizinkan — tidak ada pemblokiran/penggantian halaman di handler; halaman server tetap di belakang sheet dan Tutup = lihat halaman asli (form login 401 tetap jalan, tidak ada override autentikasi). Pesan per status dari tabel yang sama dengan iOS, kolom Bahasa Indonesia verbatim (`PageLoadError.kt`, fungsi murni + `PageLoadErrorTest` tanpa jaringan): 400/401/403/404/405/408/410/429/500/502/503/504, status tak dikenal menyebut kode apa adanya, error jaringan tak dikenal menampilkan deskripsi WebView apa adanya. Bahasa: hanya Bahasa Indonesia — Android tidak punya pemilih bahasa/resource string (iOS 6 bahasa), jadi terjemahan lain tidak dikarang. Sheet bertahan sampai navigasi berikutnya/ditutup (pola iOS), ditutup saat pindah tab/tab baru/view dihancurkan. Desktop tidak berubah.
- **Proxy live untuk semua tab (Android only, F2, pola iOS 1.2.84 `updateUIView`)**: `BrowserFragment.applyProxyLive()` menerapkan ulang pengaturan proxy tersimpan lewat `WebViewProxy`/`ProxyController` saat fragment resume, saat kembali terlihat (`onHiddenChanged`, karena shell hide/show tidak memicu `onResume`), dan saat pindah/membuat tab — menjangkau semua tab termasuk incognito karena Android memakai satu WebView bersama + override proses-wide, tanpa membuat ulang WebView dan tanpa mengubah perilaku tab lain (tanpa reload, tanpa perubahan cacheMode/pembersihan cache). Jalur simpan Tools → Proxy & DNS yang sudah ada (terapkan + reload tab aktif) tidak berubah; yang ditambah adalah jangkauan live-nya untuk pengaturan yang berubah lewat jalur lain (mis. restore backup).

- **Baca meter tahap E2 (Batch F3, Android only — jujur, belum divalidasi di perangkat)**: dependensi ML Kit Text Recognition (`com.google.mlkit:text-recognition:16.0.1`, model Latin dibundel, pola yang sama dengan barcode ML Kit yang sudah ada) + pembaca asinkron `MeterMlKitReader` yang mencoba mengisi awal 3 kolom fasa di layar konfirmasi dari salinan pratinjau foto di memori (hanya kalau kolom masih kosong), lewat parser baris murni `MeterTextLines` + perbaikan koma terkendala AVG + aturan format yang sudah ada. Perbaikan koma terkendala AVG ala iOS 1.2.81 sebagai fungsi murni `MeterFormat.commaRepair` + `withCommaRepair` (semua penempatan koma dicoba dengan urutan digit dipertahankan, tanpa mengubah satu digit pun; guard pemisah dipertahankan — string tanpa pemisah tidak pernah dipotong). Baris Token AI di layar konfirmasi (`MeterTokenCaption`, port caption iOS): total + masuk/keluar + berpikir, hanya kalau provider melaporkannya, tidak pernah ditebak. Kamera capture (`MeterCameraCapture`, pola CameraX + permission yang sudah ada dari Pindai QR): tombol kamera di dialog `type=capture`, JPEG hanya lewat file sementara di cacheDir yang dihapus setelah dibaca; izin harus sudah diberikan lewat jalur yang sudah ada (tidak ada permission launcher baru). Diuji `V085MeterE2Test` (fungsi murni, tanpa jaringan). Konfirmasi + AVG tidak pernah diisi + foto asli tidak diubah + upload tidak disentuh tetap berlaku. Tidak ada file model biner, tidak ada bobot CoreML yang disalin, tidak ada klaim akurasi.
- **Berutang (tahap E2, tidak diklaim selesai)**: (e) RowNet→TFLite — tidak ada konversi + validasi di set foto yang sama yang bisa dibuktikan, jadi tidak ada model yang dibundel; (f) geometri pita 3-baris Acrel — urutan baris mengikuti urutan ML Kit, bukan pengelompokan geometri Y; layar 3 baris dibaca sebagai 3 angka pertama dan cek AVG dilewati; (a) akurasi ML Kit di foto display nyata — belum ada bukti perangkat; (d) kunci fokus/exposure kamera ala iOS 1.2.81 tidak ada (default CameraX), dan izin kamera tidak diminta dari alur meter (harus sudah diberikan). Semua berutang ini harus dibuktikan di perangkat sebelum dipercaya; green build bukan bukti.

- **Detail console ala iOS v1.2.85 (Item F4, Android only)**: ketuk baris console di DevTools membuka sheet detail (BottomSheet) berisi pesan lengkap, sumber `file:baris:kolom`, dan stack trace — hanya kalau WebView melaporkannya. Bridge halaman bersama (`devtools-bridge.js`, port iOS `DevToolsBridge.script`) kini menangkap `e.filename/lineno/colno` + `e.error.stack` untuk window error dan `e.reason.stack` untuk unhandled rejection; `console.log/info/warn/error/debug` tetap tanpa sumber/stack seperti iOS. Yang tidak dilaporkan ditulis terus terang "Tidak tersedia", tidak pernah diinventarisasi; error lintas origin yang tiba tersanitasi ("Script error." tanpa sumber/stack) dijelaskan di sheet, bukan dikosongkan diam-diam; stack yang sama persis dengan pesan tidak diulang. Entri console lama tanpa detail tetap tampil seperti sebelumnya, dan teks baris console di `consoleView` tidak berubah. Diuji `ConsoleDetailF4Test` (parsing JSON bridge + pembentukan detail). Desktop tidak berubah: field JSON tambahan diabaikan `DevToolsStore` desktop, dan sheet detail desktop belum dibangun. BELUM terbukti di perangkat.

- **Provider AI bernama (F5, desktop Windows + Linux, port Android Batch A / iOS BrowserAI.swift)**: `AiProvider.cs` — Gemini (native `generateContent`, default gemini-3.6-flash), ChatGPT, Claude (native Messages API, max_tokens 2048), Balitech (gateway tetap), Meta API (api.meta.ai/v1, Muse Ember 1.1 default / 1.0 / Wonder 1.0), Custom (base URL pengguna, perilaku lama dipertahankan sebagai default). Kunci per provider di SecretStore (`mjr_ai_key_*`, kunci lama `mjr_ai_key` tetap milik Custom), model per provider, katalog disalin dari katalog Android/iOS. `AiClient` kini memanggil API tiap provider dengan bentuk request/response aslinya dan mem-parse token usage + thinking tokens; dialog Pengaturan AI (Windows + Linux) menampilkan pemilih provider + endpoint tetap + catatan per provider + katalog model. Whisper/transkrip video tetap memakai endpoint + kunci Custom saja. Mode agen tetap berbasis JSON teks, jadi jalan di semua provider.
- **Proxy tervalidasi + proxy HTTP untuk AI (F5, desktop)**: `MjrProxy.cs` (port Android `MjrProxy.kt`) — host kosong / port di luar 1–65535 = proxy mati, tanpa argumen sampah ke CEF; host IPv6 dibungkus kurung. CEF Windows + Linux kini memakai argumen tervalidasi saat start (`ProxyServerArg` lama tidak diubah). `AiClient` (chat + daftar model) memakai proxy HTTP dari pengaturan yang sama, dibaca segar tiap client; proxy SOCKS5 aktif untuk AI gagal dengan pesan jelas (klien HTTP .NET tidak mendukung SOCKS), bukan fallback diam-diam ke langsung. DNS kustom tetap hanya tersimpan.
- **Persistensi tab (F5, desktop Windows + Linux, port Android TabStore Batch C / iOS saveTabs)**: tab biasa tersimpan sebagai id/judul/URL/grup/waktu-terakhir-dipakai di JSON berversi (`mjr-browser-tabs.json`, `TabStore.cs`) dan dipulihkan dengan muat-ulang segar saat launch (URL dari argumen di Linux tetap menang); state CEF tidak pernah ditulis ke disk dan riwayat back/forward tidak dipulihkan. Tab incognito dan tab halaman awal tidak pernah tersimpan. Disimpan saat tab dibuat/diaktifkan/ditutup dan saat jendela ditutup.
- **Sheet error muat halaman (F5, desktop Windows + Linux, port iOS loadErrorSheet Opsi D)**: `LoadErrorInfo.cs` + dialog per platform — alasan berbahasa jelas (host/koneksi/offline/timeout/SSL, pesan DNS tetap dijaga), alamat + kode error, Muat Ulang / Salin alamat / Tutup. Dipakai untuk error jaringan frame utama (Windows: event `LoadError` CefSharp; Linux: `OnLoadError` CefGlue) DAN status HTTP >= 400 (Windows: `FrameLoadEnd.HttpStatusCode`; Linux: `OnLoadEnd`), per tab seperti iOS; navigasi baru membersihkannya. Bahasa Indonesia saja (tabel 6 bahasa iOS tidak di-port).
- **Baca meter tahap E1 (F5, desktop Windows + Linux — jujur, bukan port RowNet)**: bridge `window.MjrMeterOCR` (Windows: bound object CefSharp; Linux: channel V8 ke-5 di `ChannelNames`) + layar konfirmasi (3 fasa bisa diedit + AVG opsional hanya dicek, tidak pernah diisi), evaluasi `__mjrMeterFill`/`__mjrMeterDone` setelah konfirmasi, aturan format murni (`MeterFormat.cs`, port Android `MeterFormat.kt`): tegangan 3 digit pertama, arus buang nol depan, titik diterima, arus integer ≥3 digit dipotong hanya tampil/isi, cek AVG atas presisi penuh. Konfirmasi hanya dibuka untuk host inspeksi `10.128.4.218` (gate JS + pemeriksaan host native). Foto asli tidak pernah diubah, upload tidak disentuh. Fallback AI tersambung ke `AiClient` provider aktif, hanya atas ketukan, hanya salinan foto di memori (tanpa resize di desktop, tanpa pratinjau foto di dialog). Layar 3 baris (Acrel): cek AVG dilewati.

- **HTTPS-Only (F6a, default MATI = perilaku lama)**: saklar di Tools → Pengaturan menaikkan navigasi frame utama `http://` → `https://` lewat keputusan murni yang sama (`HttpsOnlyPolicy` Kotlin + cerminan `Mjr.Core.HttpsOnlyPolicy`): `WebViewClient.shouldOverrideUrlLoading` + entri `navigate()`/`loadUrl()` di Android, `CefBrowserView.Load()` di Linux. Localhost, `.local`, IP privat RFC 1918 (termasuk host inspeksi `10.128.4.218`), dan host tanpa titik tidak pernah dinaikkan; pengecualian pengguna per host tersimpan di `httpsOnlyExceptionsJson` (Android) / `HttpsOnlyExceptions` (C#). Batas jujur: WebView/CEF tidak punya API HTTPS-Only native — subresource tidak dinaikkan, tidak ada dialog fallback otomatis (https gagal = error muat biasa, matikan saklar atau kecualikan hostnya). Entri navigasi Windows (CefSharp) belum memakai kebijakan ini — berutang, lihat Notes. Diuji `F6Test` (logika murni, tanpa jaringan).
- **Perlindungan pelacakan Ketat (F6b, default MATI = Standar/perilaku lama)**: saklar di Tools → Pengaturan yang tersambung ke mekanisme nyata, bukan kosmetik — (1) Android `shouldInterceptRequest` memblokir subresource ke host pelacak kurasi dengan respons kosong 204 (frame utama tidak pernah diblokir), (2) userscript baru `tracking-protection.js` (diinjeksikan selalu, aktif hanya bila flag `window.__mjrTrackingStrict` disetel native; dipasang sebelum `intercept.js`) membungkus fetch/XHR/sendBeacon ke host yang sama, (3) `CookieManager.setAcceptThirdPartyCookies(false)` saat Ketat. Safe Browsing tetap dinyalakan eksplisit di WebView (API 26+) di semua mode dan tidak pernah dimatikan saklar ini. Mode Ketat memaksa userscript adblock ikut terinjeksikan walau saklar adblock mati. Daftar host kurasi kecil (16 host, sama di Kotlin/C#/JS), bukan Ghostery; tracker first-party/CNAME cloaking tidak terdeteksi; jumlah yang diblokir tidak dihitung/ditampilkan. Di desktop, flag Ketat mengendalikan injeksi JS + (Linux) kebijakan murni; pemblokiran subresource tingkat CEF (`CefRequestHandler`, belum ada di `MjrClient`) masih berutang. Bagian JS/cookie Ketat berlaku penuh setelah restart app/tab baru (flag injeksi + cookie disetel saat WebView dibuat); pemblokiran `shouldInterceptRequest` berlaku langsung. Diuji `F6Test`.
- **Mode Desktop per situs + viewport (F6c, Android)**: arti mode desktop mengikuti iOS — UA desktop (sudah ada, tidak berubah). Tambahan Android: mode Desktop kini juga menyetel `useWideViewPort` + `loadWithOverviewMode` di `applySiteSettingsFor` (perlu muat ulang, dialog pengaturan sudah memuat ulang); mode lain mengembalikan bawaan WebView. Batas jujur: WebView tidak mengemulasi pointer/sentuhan desktop — situs yang mendeteksi `pointer: coarse`/touch tetap melihat perangkat sentuh. Di desktop CEF tidak ada preferensi viewport — jendela desktop memang sudah lebar, mode desktop di sana tetap UA saja. Diuji `F6Test`.
- **Forensik dalam (F6d, hanya yang belum ada)**: yang sudah ada (intercept/breakpoint/diff/DRM/pindai rahasia/snapshot storage/HAR/cURL) tidak diduplikasi. Baru: (1) perekam `forensic-recorder.js` kini merekam pratinjau body request (string saja, maks 500 karakter) + header respons (maks 20, maks 200 karakter) untuk fetch/XHR, dan header respons itu masuk ekspor HAR (Android + C#); request header tidak direkam utuh. (2) Snapshot Resource Timing on-demand di ForensicsFragment (`performance.getEntriesByType('resource')`, maks 50 terakhir) — satu-satunya cara melihat subresource gambar/skrip/font yang tidak lewat fetch/XHR — beserta parser murni + cerminan C# (`ResourceTimingEntry`/`ForensicTimeline`). (3) Ringkasan timeline dari event `net` yang sudah terekam (kelas status, host terbanyak, 5 paling lambat, total ms). Batas: timing cross-origin dibatasi `timing-allow-origin` (durasi/ukuran 0 dari browser); UI snapshot desktop masih berutang (parser + ringkasan C# sudah ada). Diuji `F6Test`.
- **Bahasa UI (F6e): TIDAK diimplementasikan — berutang, lihat Notes.** Tidak ada klaim i18n.

### Fixed
- **CI desktop merah di v0.8.6 diperbaiki (run #376)**: dua error compile di proyek bersama `Mjr.Core` membuat job Windows + Linux gagal (Android hijau, publish ke-skip, v0.8.6 belum terbit). (1) `MeterFormat.cs` `phases.Select(DisplayString)` ambigu karena `DisplayString` punya dua overload (`double` dan `double, int`) — kini lambda eksplisit `p => DisplayString(p)`. (2) `TabStore.cs` memakai argumen bernama `isIncognito:` padahal parameter record-nya `IsIncognito` (argumen bernama C# peka huruf besar/kecil) — kini `IsIncognito: false`; perilaku tidak berubah (tab hasil parse memang bukan incognito, dan `Serialize` tetap membuang tab incognito). Diverifikasi lokal sebelum push: `Mjr.Core` + `Mjr.Linux` build Release 0 error.

### Fixed
- **CI Android packageDebug intermiten diperbaiki (run #379–#384)**: sesudah v0.8.6 + tiga fix crash terbit (run #383), run #384 merah lagi di `:app:packageDebug` (`PackageAndroidArtifact$IncrementalSplitterRunnable`, tanpa nested cause) — pola intermiten sejak native lib ML Kit OCR masuk (#379–#382 merah, #383 lolos, #384 kambuh), padahal unit test lolos dan `assembleDebug` lokal di head yang sama sukses. Perbaikan: `packaging.jniLibs.useLegacyPackaging = true` di `build.gradle.kts` (menghindari jalur packaging inkremental untuk .so; APK lokal 73 MB → 39,5 MB karena .so dikompresi) + `--stacktrace` pada langkah assembleDebug di workflow supaya penyebab bersarang terlihat bila gagal lagi. Perilaku app tidak berubah; .so kini dikompresi di APK dan diekstrak saat install (legacy).

- **Aset tanpa versi di rilis ikut diperbarui**: job publish sebelumnya hanya meng-upload aset berversi (`MJRBrowser-v0.8.6.*`), jadi aset tanpa versi (`MJRBrowser.apk`, `MJRBrowser-Windows-Setup.exe`, `MJRBrowser-linux.deb`) di rilis `v0.8.6`/`latest` membeku di build era run #383. Kini publish menyalin ketiganya ke nama tanpa versi dan meng-upload keenam aset ke kedua rilis, supaya link rolling selalu menunjuk build terbaru.

### Notes / Berutang

- **DebridClient + TorrentClient: dukungan di tingkat klien selesai, belum ter-wire ke pengaturan.** Keduanya mendapat konstruktor sekunder proxy (`unrestrict` lewat proxy; torrent: announce tracker lewat proxy + soket peer lewat `Socket(proxy)`), tetapi tidak ada pemanggil produksi keduanya di app saat ini, jadi tidak ada call site yang bisa di-wire tanpa menambah fitur/pemanggil baru — itu di luar F1. Sampai ada pemanggil yang meneruskan `ProxySettings`, keduanya tetap koneksi langsung seperti sebelumnya.
- **Desktop (C#) tidak berubah**: `YoutubeClient`/`TeraboxClient`/`MegaClient`/`CloudClients`/`CobaltClient`/`DebridClient`/`TorrentClient`/`LinkResolver`/`PageTranslate`/`AiTools` di `native/src/Mjr.Core` masih koneksi langsung; tidak ada `MjrProxy` C# di ronde ini.
- **Belum terverifikasi di perangkat.** SOCKS5-vs-HTTP per klien, proxy tak terjangkau per jalur, dan terowongan CONNECT HTTP untuk soket peer torrent harus dibuktikan di tes perangkat. Green build bukan bukti. Versi tidak di-bump (tetap 0.8.5).

- **Belum terverifikasi di perangkat.** Tidak ada JDK/Android SDK di mesin ini — tidak ada compile lokal; verifikasi pertama lewat CI. Green build bukan bukti. Uji perangkat wajib: 401 (form login terlihat lewat Tutup), 403/404 (sheet + halaman server di belakang), error jaringan (host tak ditemukan/timeout), proxy live (simpan proxy di Tools → kembali ke browser → semua tab termasuk incognito memakai proxy; proxy tak terjangkau = error muat yang kelihatan, bukan bypass diam-diam).
- **Versi tidak di-bump** (tetap 0.8.5 di `VERSION`/`versionName`).

- **Belum terverifikasi di perangkat/desktop.** Tidak ada compile lokal; verifikasi lewat CI `build.yml` di GitHub, dan hanya tes desktop pengguna yang membuktikan perilaku. Green build bukan bukti. Risiko compile tertinggi: event `LoadError`/`FrameLoadEnd.HttpStatusCode` CefSharp (diverifikasi dari dokumentasi API CefSharp, bukan dari assembly lokal), `ComboBoxText.RemoveAll` + `Label.Selectable` di GtkSharp Linux, dan dialog konfirmasi meter Linux (pola Run-loop yang sudah ada di file yang sama).
- **Berutang / belum di-port (F5, jujur):** kunci per provider belum masuk vault Backup & Restore (vault masih membawa kunci Custom lama saja — kunci Gemini/Meta/dll. harus diisi ulang setelah restore, sama seperti catatan Android); proxy belum diterapkan ke DownloadEngine, ApiTester, Whisper, dan klien internal lain (YouTube/Terabox/MEGA/cloud/Cobalt/debrid/torrent/link-resolver/translate/agent tools masih koneksi langsung; proxy SOCKS untuk klien HTTP .NET tidak didukung); seksi "Tidak aktif" (21+ hari) di pengalih tab belum ada di desktop (semua tab tersimpan dipulihkan, tab strip menampilkan semuanya); menu paging 5×4 + geser pil tidak di-port (desktop tidak punya menu "⋯" / pil alamat — toolbar + pintasan keyboard tidak berubah); OCR on-device meter (RowNet/CoreML) tidak ada — kolom fasa mulai kosong, kamera belum tersedia, tidak ada pratinjau foto di dialog desktop; sheet error hanya Bahasa Indonesia; pratinjau foto meter + crop display untuk fallback AI belum ada.
- **Perubahan perilaku yang disengaja (didokumentasikan):** `AiClient` kini gagal HTTP dengan `InvalidOperationException` berisi kode + cuplikan badan (sebelumnya `EnsureSuccessStatusCode`); pengaturan proxy tidak valid kini berarti proxy mati saat CEF start (sebelumnya argumen mentah diteruskan — dialog Pengaturan sudah memvalidasi port 1–65535, jadi hanya file pengaturan yang diedit manual yang terpengaruh); `WhisperClient` kini selalu memakai pengaturan Custom yang tersimpan bila pengaturan yang diteruskan memakai provider lain (sebelumnya memakai kunci/base URL provider aktif).
- Aturan "jangan hapus apa pun" ditegakkan (nol file/fungsi hilang; semua perubahan adalah aditif atau penggantian 1:1 in-place di dalam method yang sama — `ShowAiSettings` Windows/Linux dan `AiClient`/`AiSettings` — dengan perilaku lama dipertahankan sebagai default Custom).

- **Belum terverifikasi di perangkat / CI.** Tidak ada JDK/Android SDK di mesin ini; tidak ada compile lokal. Verifikasi lewat CI `build.yml` di GitHub, dan hanya tes perangkat pengguna yang membuktikan perilaku. Green build bukan bukti.
- **Berutang (F6):** (1) entri navigasi Windows belum memakai `HttpsOnlyPolicy` (jalur muat CefSharp di `MainWindow` belum dibaca/diubah item ini); (2) pemblokiran subresource tingkat CEF di desktop belum ada (butuh `CefRequestHandler` baru di `MjrClient` Linux + padanan CefSharp Windows — API-nya belum diverifikasi, jangan ditebak); (3) UI snapshot Resource Timing + ringkasan timeline di desktop (ForensicsWindow/ForensicsDialog) belum dibangun; (4) dialog fallback HTTPS-Only (tawaran muat http saat https gagal) belum ada; (5) bahasa UI — lihat di bawah; (6) daftar pengecualian HTTPS-Only belum punya UI edit (hanya tersimpan/dibaca; default kosong).
- **Bahasa UI berutang (F6e, bukti):** tidak ada `res/values/strings.xml` (hanya `themes.xml`); string UI masih hardcode bahasa Indonesia di `BrowserFragment`/`ToolsFragment`/`ForensicsFragment` dan di kode C# desktop. Karena string tidak terpusat di resource, tidak ada terjemahan yang dibangun dan tidak ada yang diklaim. Pekerjaan i18n yang benar adalah migrasi string ke resource dulu, baru locale — itu di luar item ini.
- **Tema inspeksi tidak disentuh.** Item ini tidak menyentuh tema web inspeksi, theme picker, atau efek kaca apa pun (Bening dihapus di iOS v1.2.46).
- Aturan "jangan hapus apa pun" berlaku untuk item ini: hanya aditif + modifikasi yang mempertahankan perilaku; perilaku lama adalah default di semua saklar baru.

Belum ada bump versi (tetap 0.8.5); verifikasi pertama lewat CI `build.yml` di GitHub; green build bukan bukti — hanya tes perangkat pengguna yang membuktikan.

## 0.8.5

### Added
- **Proxy browsing (Batch B, Android only)**: pengaturan proxy yang sudah ada (HTTP/SOCKS5, host/port) kini diterapkan ke WebView lewat `ProxyController` androidx.webkit (`WebViewProxy.kt`, `MjrProxy.kt`) — `setProxyOverride` saat proxy nyala, `clearProxyOverride` saat mati — diterapkan saat app mulai dan saat disimpan di Tools → Proxy & DNS, lalu tab aktif di-reload. `ProxyConfig.Builder.addProxyRule` menerima skema SOCKS (`socks://`, dok. resmi Android), jadi SOCKS5 jalan untuk browsing, bukan hanya HTTP — bentuk `socks://` vs `socks5://` di WebView perangkat harus dibuktikan di tes perangkat. Tidak ada aturan `addDirect()`: proxy tak terjangkau = error muat halaman yang kelihatan, bukan bypass diam-diam. Proxy juga diterapkan ke unduhan (probe + semua segmen, job berikutnya setelah toggle), `AiClient` (chat + daftar model), dan `WhisperClient` lewat `java.net.Proxy` dari pengaturan yang sama; `ApiTester` sudah memakai proxy, resolusinya disatukan. Diuji `V083BTest` (resolusi murni, tanpa jaringan).
- **Tab persistence + tab tidak aktif + menu paging + geser pil (Batch C, Android only)**: tab biasa tersimpan sebagai id/judul/URL/groupId/lastUsedAt di JSON berversi (`mjr-browser-tabs.json`, `TabStore.kt`) dan dipulihkan dengan muat-ulang segar; bundle WebView tidak pernah ditulis ke disk dan riwayat back/forward tidak dipulihkan. Tab incognito tidak pernah tersimpan. Tab yang 21+ hari tak disentuh (bukan tab aktif) pindah ke seksi "Tidak aktif" di pengalih tab (buka lagi / tutup). Pengalih tab: favicon + filter cari, tanpa snapshot (tidak ada snapshot di kode, tidak dipalsukan). Menu baru "⋯": grid 5×4 = 20/halaman, titik, halaman terakhir <4 pinjam dari sebelumnya, semua aksi toolbar yang sama + salin URL. Geser kiri/kanan di pil alamat pindah tab (hanya saat tidak fokus + tanpa seleksi teks, tidak consume touch), saklar default on di Tools → Pengaturan. Diuji `BatchCTest`.
- **Baca meter tahap E1 (Batch E, Android only — jujur, bukan port RowNet)**: bridge `window.MjrMeterOCR` dipasang hanya di host `10.128.4.218`, layar konfirmasi (3 fasa bisa diedit + AVG opsional hanya dicek, tidak pernah diisi), evaluasi `__mjrMeterFill`/`__mjrMeterDone` setelah konfirmasi, aturan format murni + diuji (`MeterFormat.kt`, `V083ETest`): tegangan 3 digit pertama, arus buang nol depan, titik diterima, arus integer ≥3 digit dipotong hanya tampil/isi, cek AVG atas presisi penuh. Foto asli tidak pernah diubah, upload tidak disentuh. Fallback AI tersambung ke `AiClient` Batch A, hanya atas ketukan, hanya salinan di memori ≤1200px JPEG q85 (bukan crop display — deteksi persegi display belum ada). Layar 3 baris (Acrel): cek AVG dilewati.
- Versi 0.8.5 di semua tempat (file `VERSION`, `versionName` APK, `MjrVersion.Current` desktop, header `FEATURES.md`).

### Removed
- **Musik + File Saya (Batch D) dihapus sebelum rilis atas permintaan pengguna (2026-12-13):** Batch D sempat dibangun (pemutar `MediaPlayer` + tab File Saya) tetapi tidak pernah terkirim sebagai rilis — tab Musik tetap placeholder seperti sebelum Batch D, tab File Saya tidak ada sehingga bilah bawah tetap 6 tab, dan file `MusicFragment.kt`, `MusicLibrary.kt`, `MusicPlayer.kt`, `MusicQueue.kt`, `MyFilesFragment.kt`, `fragment_music.xml`, `fragment_myfiles.xml`, serta `MusicBatchDTest.kt` tidak ada di rilis ini. Seksi "File Saya" di dalam tab Riwayat (sudah ada sebelum Batch D) TIDAK dihapus dan tetap jalan. (file `VERSION`, `versionName` APK, `MjrVersion.Current` desktop, header `FEATURES.md`).

### Fixed
- **CI Android merah di v0.8.5 diperbaiki (run #358)**: penghapusan Batch D ternyata belum tuntas di repo — layout `fragment_music.xml`/`fragment_myfiles.xml` sudah hilang tetapi `MusicFragment.kt`, `MusicLibrary.kt`, `MusicPlayer.kt`, `MusicQueue.kt`, `MyFilesFragment.kt`, dan `MusicBatchDTest.kt` masih ada, jadi `compileDebugKotlin` gagal (unresolved `fragment_music`/`fragment_myfiles`/`navigateToMusic`). Keenam file yatim itu kini benar-benar dihapus, sesuai catatan Removed di atas. Dua kegagalan berikutnya yang tertutup error pertama juga diperbaiki: `V083BTest` memakai `p.type`/`p.address` padahal `java.net.Proxy` hanya punya metode `type()`/`address()` (Kotlin tidak membuat properti sintetis untuk metode tanpa awalan get), dan `Slice5Test` masih mengharap 11 userscript bawaan padahal Batch A menambah `auto-normal` menjadi 12.

### Notes
- **Belum terverifikasi di perangkat.** Kompilasi Android + unit test diverifikasi lokal sebelum push perbaikan CI (26/26 hijau, `assembleDebug` sukses); desktop diverifikasi lewat CI `build.yml` di GitHub, dan hanya tes perangkat pengguna yang membuktikan perilaku. Green build bukan bukti.
- **Klien yang BELUM memakai proxy:** YoutubeClient, TeraboxClient, MegaClient, CloudClients, CobaltClient, DebridClient, TorrentClient, LinkResolver, PageTranslate, AiTools, dan pemuat favicon masih koneksi langsung. DNS kustom tetap hanya tersimpan. Desktop tidak berubah di batch ini.
- **Meter OCR tahap E1: ML Kit Text Recognition TIDAK di-wire, tidak ada OCR on-device, tidak ada model yang dibundel/dikonversi, tidak ada klaim akurasi RowNet/CRNN, tidak ada bobot CoreML yang disalin.** Kolom fasa mulai kosong untuk ketikan manual; kamera (`type=capture`) belum tersedia, tidak ada permission/CameraX baru. Geometri parser pita 3-baris Acrel tidak diklaim selesai. Tahap E2: ML Kit/model yang benar dikonversi + divalidasi + bukti perangkat.
- Aturan "jangan hapus apa pun" ditegakkan pada merge batch B/C/E (nol file hilang, nol fungsi hilang, perilaku lama dipertahankan); satu-satunya penghapusan adalah file Batch D di atas, atas permintaan eksplisit pengguna.

## 0.8.3

### Added
- **Auto Normal v13 (Batch A, port iOS v1.2.79)**: `native/shared-js/auto-normal.js` — port verbatim dari `AutoNormalScript.swift` iOS (dedent + host guard di dalam script, karena injeksi Android/C# berjalan di semua halaman; hanya `10.128.4.218` yang disentuh): opsi Normal, angka rutin (lampu 0, frekuensi 50, suhu terminal 27, terminal PLC 27), chooser suhu ruangan 24/25 + filter kapasitor 0–8, panel rasio unbalance (Max - Min) / Total di dalam kartu arus tiga fasa. Diuji harness DOM 10/10 (host guard, isi lampu, klik Normal, chooser 24, panel 288/278/285 → 1,2% / 0,012, tegangan tidak kena panel, tombol meter tersembunyi tanpa bridge). Terdaftar di `UserscriptManager` (Android + C#) dan `MjrJsBridge`/`BrowserScripts` — saklarnya "auto-normal", default aktif.
- **Gallery Unlock stash (Batch A, port iOS v11)**: `gallery-unlock.js` kini menyimpan file yang dipilih di `__mjrOriginalFiles` pada elemen input (capture-phase `change` listener + scan awal/observer), supaya pembaca meter kelak memakai piksel asli lewat properti yang sama seperti iOS. Klik tidak dibajak dan tidak ada kompresi JS di Android — picker sistem + jalur upload tidak berubah; file yang dipilih memang file aslinya.
- **Provider AI bernama (Batch A, Android only, port iOS BrowserAI.swift)**: `AiProvider.kt` — Gemini (native generateContent, default gemini-3.6-flash), ChatGPT, Claude (native Messages API, max_tokens 2048), Balitech (gateway tetap), Meta API (api.meta.ai/v1, Muse Ember 1.1 default / 1.0 / Wonder 1.0), Custom (base URL pengguna, perilaku lama dipertahankan sebagai default). Kunci per provider di SecretStore (`mjr_ai_key_*`, kunci lama `mjr_ai_key` tetap milik Custom), model per provider, katalog disalin dari iOS. `AiClient` kini memanggil API tiap provider dengan bentuk request/response aslinya dan mem-parse token usage + thinking tokens; `AiFragment` menampilkan provider spinner + endpoint tetap + catatan per provider, dan baris token menampilkan token berpikir bila dilaporkan. Diuji `V083Test` (request/response Gemini/Claude/OpenAI + katalog + parser daftar model). Mode agen tetap berbasis JSON teks, jadi jalan di semua provider.
- Versi 0.8.3 di semua tempat (file `VERSION`, `versionName` APK, `MjrVersion.Current` desktop).

### Notes
- **Tombol "Baca meter" Auto Normal BELUM aktif di Android.** Script hanya menampilkannya kalau ada bridge native (`window.MjrMeterOCR`, Batch E) — bridge itu belum dibuat, jadi tombol tidak muncul dan tidak ada OCR yang dipalsukan. Isi form + chooser + panel unbalance yang jalan di Batch A; baca meter, konfirmasi, cek AVG, dan aturan format (tegangan 3 digit dkk.) adalah Batch E.
- **Kunci per provider belum masuk vault Backup & Restore** (vault masih membawa kunci Custom lama saja) — kunci Gemini/Meta/dll. harus diisi ulang setelah restore. Whisper/transkrip video juga masih memakai endpoint + kunci Custom saja.
- **Belum terverifikasi di perangkat.** Build lokal tidak dijalankan (tidak ada JDK/Android SDK di mesin ini); verifikasi lewat CI `build.yml` di GitHub. Akurasi Gemini/Claude/Meta API di chat Android dan perilaku Auto Normal di halaman inspeksi LAN sungguhan wajib dibuktikan lewat tes perangkat Mujer sebelum dipercaya.
- Desktop (Windows/Linux) ikut mendapat Auto Normal + Gallery stash lewat shared-js yang sama, tapi provider AI bernama belum di-port ke C# — desktop masih satu endpoint OpenAI-compatible seperti sebelumnya.

## 0.8.2

### Added
- **Pintasan keyboard (parity iOS Cmd+ → Ctrl+ di Windows/Linux, keyboard eksternal di Android)**: Ctrl+T tab baru, Ctrl+W tutup tab, Ctrl+Shift+T buka tab yang ditutup, Ctrl+Shift+N tab incognito, Ctrl+N unduhan baru, Ctrl+R reload, Ctrl+Shift+R hard reload (tanpa cache), Ctrl+L fokus address bar, Ctrl+F cari di halaman, Ctrl+D bookmark, Ctrl+P cetak, Ctrl+[ / Ctrl+] back/forward (juga Alt+Panah), Ctrl+J unduhan, Ctrl+, pengaturan, Ctrl+-/=/0 zoom, Ctrl+1–5 pindah tab, Ctrl+Alt+Panah tab sebelum/berikut, F12 / Ctrl+Shift+I/C DevTools. Pemetaan tunggal di `Mjr.Core.KeyboardShortcuts` (diuji harness, 27 cek) + cerminan Kotlin `KeyboardShortcuts` (diuji `V082Test`).
- **Gestur Android (parity iOS)**: geser tepi kiri/kanan untuk back/forward (ala `allowsBackForwardNavigationGestures`), tarik refresh (`SwipeRefreshLayout`), tombol reload baru (klik = reload, tahan = hard reload), tahan tombol back = daftar riwayat mundur, tombol kembali sistem = mundur di WebView. Saklar di Tools → Pengaturan → Gestur (default nyala, port iOS `gestureEdgeSwipe`); tersimpan di backup settings.
- **Perbaikan**: Ctrl+Shift+T/N di Linux kini benar-benar jalan — sebelumnya cabang `Gdk.Key.t`/`n` + Shift tidak pernah kena karena keyval GDK berubah dengan Shift (T/N kapital); pemetaan baru menormalisasi keyval dulu.

### Notes
- **Desktop tidak punya gestur tepi**: navigasi sentuh di Windows/Linux ditangani Chromium sendiri; saklar Gestur hanya berpengaruh di Android. Sidebar (Cmd+Shift+B di Mac) tidak di-port: multiplatform desktop tidak punya sidebar ala Floating Chrome Mac. Geser pill bawah untuk pindah tab (masih dikerjakan di iOS) belum di-port.

## 0.8.1

### Changed
- **Sapu bersih `mdm` → `mjr` di kode** (lanjutan rename v0.8.0): semua penanda `__mdm*` + channel JS (`MdmLog`/`MdmMedia`/`MdmShare`/`MdmDevTools`) di `native/shared-js/` menjadi `__mjr*` + `MjrLog`/`MjrMedia`/`MjrShare`/`MjrDevTools`; namespace + proyek C# `Mdm.*` → `Mjr.*`; sebutan "MDM" di docs → "MJR Browser"/"MJR".
- **File data di-rename ke `mjr-*.json`**: `mdm-state.json`, `mdm-browser-settings.json`, `mdm-browser-history.json`, `mdm-reading-list.json`, `mdm-logins.json`, `mdm-browser-tabs.json`, `mdm-ai-chats.json`, `mdm-api-requests.json`, `mdm-intercept-rules.json`, `mdm_download_queue.json`, `mdm_settings.json`, `mdm_ai_sessions.json`, `mdm_secrets.json`, `mdm_userscripts.json` → nama `mjr-*` yang sama. **Migrasi otomatis sekali jalan**: saat pertama dibuka, app memindahkan file lama ke nama baru (isi tidak berubah); kalau file baru sudah ada, file lama diabaikan.
- **Backup lama tetap bisa di-restore**: backup `.tgz` v0.7.0/v0.8.0 (format + envelope tidak berubah) tetap terbaca; file `mdm-*.json` di dalam backup ikut dimigrasi ke `mjr-*.json` saat restore.
- Versi 0.8.1 di semua tempat (file `VERSION`, `versionName` APK, subtitle header desktop, teks Tentang, versi creator HAR, fallback versi Android).

### Notes
- **Tidak ada perubahan fitur di v0.8.1 — sapu `mdm` + bump versi saja.** Semua fitur v0.8.0 tidak berubah.

## 0.8.0

### Changed
- **Rename: Mister Download Manager → MJR Browser** (mengikuti rename iOS v1.2.0; repo GitHub baru `bangmujer/mjr-browser-multiplatform`).
- **Android**: `applicationId` + package Kotlin → `com.bangmujer.mjrbrowser` (direktori sumber `.../misterdownloadmanager` → `.../mjrbrowser`, semua `package` + `import` diperbarui); label app → MJR Browser; `rootProject.name` → `MJRBrowser`.
- **Windows**: nama produk/installer → MJR Browser; installer → `MJRBrowser-Windows-Setup.exe`. Inno Setup `AppId` GUID `{{8F3A1C42-7B5D-4E91-A6C2-1D9F4B7E3A05}}` DIPERTAHANKAN — installer baru tetap meng-upgrade instalasi lama. Nama binary ikut berubah: `MJRBrowser.exe` (`AssemblyName` + `MyAppExeName`).
- **Linux**: nama paket → `mjr-browser`; `.deb` → `MJRBrowser-linux.deb`; desktop file → `mjr-browser.desktop` (`Name=MJR Browser`, `Exec=mjrbrowser`, `Icon=mjr-browser`); ikon → `mjr-browser.png`; path paket `/usr/lib/mjrbrowser`, symlink `/usr/bin/mjrbrowser` (target binary `MJRBrowser`).
- **Rilis**: aset baru `MJRBrowser.apk`, `MJRBrowser-Windows-Setup.exe`, `MJRBrowser-linux.deb` (workflow + `make-release-body.sh`); nama rilis "MJR Browser v0.8.0" + "MJR Browser latest"; URL repo baru di isi rilis. README kini punya tabel "Rilis per versi" (v0.1.1–v0.7.0 + aturan nama baru).
- Nama app di semua tempat user-visible: judul jendela + subtitle header desktop, teks Tentang (Windows/Linux/Android), prompt sistem AI ("asisten di dalam MJR Browser"), `appInfo()` agen ("MJR Browser v…"), halaman Remote Control ("MJR Browser — Remote Control"), nama job cetak Android, footer HTML laporan forensik, tombol share Terabox ("Unduh di MJR Browser"), status intercept ("Blocked by MJR Browser"), creator HAR (`"name": "MJRBrowser"`), pesan error restore ("bukan backup MJR Browser").
- Prefix file backup → `MJRBrowser-Backup-` (mengikuti iOS v1.2.0; format + isi backup tidak berubah).
- Versi 0.8.0 di semua tempat (file `VERSION`, `versionName` APK, subtitle header desktop, teks Tentang, versi creator HAR, `MdmVersion.Current`, fallback versi Android). Catatan: creator HAR Kotlin ketinggalan bump v0.7.0 (masih 0.6.0) — kini disamakan ke 0.8.0; begitu juga teks Tentang Android.

### Notes
- **Tidak ada perubahan fitur di v0.8.0 — rename + bump versi saja.** Semua fitur v0.7.0 (Batch A–F) tidak berubah.
- **Kompatibilitas backup DIPERTAHANKAN**: format backup tidak berubah (envelope magic `MDM1` + AES-GCM per chunk 1 MiB, vault PBKDF2-HMAC-SHA256 100 ribu iterasi, nama file data `mdm-*.json` apa adanya) — **backup v0.7.0 bisa di-restore ke v0.8.0** di ketiga platform.
- **Android TIDAK upgrade otomatis dari v0.7.0**: `applicationId` berubah → Android menganggapnya app berbeda (install berdampingan, bukan upgrade). Pindahkan data via Backup & Restore (buat `.tgz` di v0.7.0 → restore di v0.8.0), lalu hapus app lama.
- **Windows upgrade di tempat** (AppId sama; Inno Setup mengingat folder install lama).
- **Linux**: paket baru `mjr-browser` tidak berkonflik file dengan paket lama `misterdownloadmanager` (path `/usr/lib` + `/usr/bin` berbeda) — keduanya bisa terpasang bersamaan; hapus paket lama dengan `sudo apt remove misterdownloadmanager` setelah pindah.
- **Data user desktop TIDAK pindah**: folder data (`%APPDATA%\MisterDownloadManager`, `~/.config/MisterDownloadManager`, `Downloads\MisterDownloadManager`, folder `cef-cache` berisi ekstensi + Widevine) SENGAJA dipertahankan namanya supaya setting/unduhan/ekstensi lama langsung terbaca v0.8.0.
- Verifikasi lokal rename: `dotnet build native/Mdm.sln -c Release` 0 error (6 warning lama); harness C# 245 PASS, 0 FAIL; smoke test Linux lulus (binary `MJRBrowser`, CEF init + first paint + V8); tes unit Android 103 (102 lulus; 1 gagal — TorrentDownloadTest, lingkungan sandbox, sama seperti v0.7.0); APK debug terverifikasi (package `com.bangmujer.mjrbrowser`, versionName 0.8.0, label MJR Browser).

## 0.7.0

### Added
- **Batch A — Browser**: halaman awal native (favorit + 6 mesin pencari + voice search, seksi privasi/reading/terbaru/sering/direkomendasikan), daftar bacaan (simpan halaman, tandai sudah dibaca), zoom per situs 50–200% (langkah 10%, berlaku live tanpa reload) + perbaikan viewport pinch-zoom, cetak halaman (dialog sistem). Riwayat browser terpisah (cap 500, dedupe berurutan, tab incognito tidak dicatat). Core baru: `StartPage`, `SiteZoom` (C# + Kotlin) + `pinch-zoom.js`.
- **Batch B — AI agent 26 alat**: 5 alat lama diganti nama ke nama iOS (`page_info` → `get_page_info`, `pause_download`/`resume_download` → `manage_download`, `enqueue_link` → `add_download`) + 21 alat baru (file, tab, halaman, console, network, cookie, storage, API Tester). Nilai cookie TIDAK PERNAH dikirim ke model (nama/domain/path/masa berlaku saja); secret API disembunyikan. Core baru: `AiTools` (C# + Kotlin) + `DevToolsLog` (ring buffer 50/scope).
- **Batch C — API Tester + Remote Control + Proxy & DNS + DevTools**: API Tester (simpan request, kirim, respons dirapikan; secret di SecretStore, bukan JSON) di 3 platform; Remote Control LAN (tambah/jeda/lanjut unduhan dari perangkat lain di WiFi yang sama, auth token/Bearer, server dual-stack); proxy HTTP/SOCKS5 (berlaku saat CEF start; DNS kustom hanya tersimpan — lihat Notes); DevTools kustom MDM (Console + REPL, inspect elemen, network, storage, info halaman; channel `MdmDevTools` ke-4) + **F12 DevTools ala Chrome** (DevTools Chromium asli di Windows/Linux; DevTools kustom MDM tetap ada). Core baru: `ApiTester`, `RemoteControl`, `ProxySettings`, `DevToolsStore` (C# + Kotlin) + 6 file `devtools-*.js`.
- **Batch D — Forensik deep**: intercept/modify request (block, ganti URL, set header, ganti body, ganti respons), breakpoint (dialog jeda dengan edit URL/header/body, auto-lanjut 60 dtk), diff rekaman (endpoint/token/cookie/kripto baru vs baseline), laporan DRM (HTML). Perekam diperluas: nama cookie di event net (hanya header eksplisit — cookie HttpOnly/otomatis tidak terlihat dari JS). Core baru: `InterceptRule` (C# + Kotlin) + `intercept.js`; `ForensicStore` + `ForensicDiff` + `DrmReport`.
- **Batch E — Backup & restore**: satu file `.tgz` terenkripsi passphrase (format SAMA dengan iOS v1.1.22, terverifikasi lintas-implementasi dua arah C#↔Kotlin): manifest + vault (PBKDF2-HMAC-SHA256 100 ribu iterasi + AES-GCM) + 8 file data JSON + file Downloads (kecuali `*.part`); restore SELALU minta passphrase, validasi manifest+vault dulu, buka ulang tab dari backup. Core baru: `BackupRestore` + `DesktopBackup` (C#) / `BackupRestore` + `AndroidBackup` (Kotlin).
- **Batch F — Fitur Chrome/Brave**: terjemah halaman in-place (MENGGANTIKAN proxy v0.6.0 — `TranslateHelper` dihapus; baca teks via JS, terjemah via endpoint web Google Translate tanpa key, tulis balik via JS, "Tampilkan asli" tanpa reload; 20 bahasa), ekstensi Chrome di desktop (Web Store via "External Extensions" — Chromium unduh + pasang sendiri, aktif luncuran berikut; Load Unpacked langsung di Linux via CefGlue, di Windows via flag `--load-extension` saat start; kelola aktif/nonaktif/hapus), Widevine (status CDM + pasang via halaman uji EME). Android: terjemah saja (ekstensi mustahil di WebView; Widevine sudah native di WebView). Core baru: `PageTranslate`, `ChromeExtensions`, `WidevineStatus` (C# + `PageTranslate` Kotlin).
- Versi 0.7.0 di semua tempat (file `VERSION`, `versionName` APK, subtitle header desktop, teks Tentang, versi creator HAR, `MdmVersion.Current`).

### Fixed
- Riwayat browser mencatat `about:blank` dari tab halaman awal — sekarang dilewati di Windows + Linux (ditemukan saat tes Batch A).
- API Tester Linux: pilihan request di ListBox kadang salah saat nama sama — sekarang dicocokkan per `Id`, bukan referensi.
- `parseResponse` Kotlin (Batch F): grup pasangan terjemah salah diiterasi (mengulang pasangan pertama) — sekarang iterasi elemen grup itu sendiri; C# sudah benar dari awal.
- `JsonSerializer` bawaan meng-escape kutip jadi `\u0022` di skrip terjemah — sekarang `UnsafeRelaxedJsonEscaping` (`\"`, JS tetap valid, lebih mudah dibaca).
- CefGlue `CefListValue` harus `SetSize` dulu sebelum `SetString` (ditemukan saat konversi manifest ekstensi Linux).

### Notes
- **DNS kustom (Batch C) HANYA DISIMPAN, belum dipakai di mana-mana** — proxy-nya yang jalan. DNS beneran butuh Secure DNS (DoH) di preferensi CEF desktop, dan di Android browsing tidak bisa diubah (WebView ikut DNS sistem). Menunggu jawaban Ruslim.
- **Batas jujur Batch D**: intercept/breakpoint hanya fetch/XHR (bukan request awal halaman atau WebSocket); nama cookie hanya dari header eksplisit.
- **Batas jujur Batch F**: terjemah memakai endpoint web Google Translate yang tidak resmi (bisa diganti); ekstensi Web Store aktif luncuran berikut (Windows: Load Unpacked juga); Widevine CDM software (L3) — layanan Verified Media Path bisa menolak/batasi kualitas; Chrome Sync / login akun Google tetap tidak bisa; Android tidak bisa ekstensi Chrome.
- `TorrentDownloadTest.downloadFromRealSeeder` (Android) tetap gagal di sandbox Muse — butuh tracker + peer sungguhan; bukan regresi (103 tes selesai, hanya itu yang gagal). Di CI tes ini tetap jalan.
- Tes v0.7.0: harness C# 245/0 (21 cek Batch F baru); Kotlin `V070Test` 13/13, `V070BTest` 9/9, `V070CTest` 7/7, `V070DTest` 5/5, `V070ETest` 7/7, `V070FTest` 10/10; full suite Android 102/103 (hanya TorrentDownloadTest lingkungan); `dotnet build` 0 error; smoke test Linux (xvfb) lolos.
- `flutter analyze` tidak lagi dipakai di repo ini (Flutter sudah dihapus di v0.4.0).

## 0.6.0

### Added
- **Batch 1 — Unduhan**: gabung video-only + audio (Windows/Linux: ffmpeg stream-copy `-c copy -movflags +faststart`; Android: MediaMuxer — ffmpeg TIDAK dibundel di desktop, UI menolak dengan pesan install bila tidak ada; kandidat YouTube video-only >720p kini muncul sebagai "Unduh + Gabung" dengan URL audio pasangannya), ekstrak arsip ZIP/TAR (parser TAR tulisan tangan, anti zip-slip; TAR.BZ2 ditolak dengan pesan jelas — bukan gagal diam-diam), kategori unduhan (Video/Musik/Dokumen/Arsip/Program/Gambar/Torrent/Lainnya, filter di tabel + tampil di detail), verifikasi checksum MD5/SHA-1/SHA-256 (kolom di Tempel Link, hex 32/40/lainnya ditebak otomatis; tidak cocok → Failed dengan pesan jelas), penjadwal unduhan (jendela jam, termasuk lewat tengah malam 22:00–06:00; di luar jendela antrean menunggu, tercatat di ringkasan), pemantau link clipboard (tawarkan tiap link sekali, isi kotak link + status), pembersih file sementara (`.part`/`.enc`/`.tmp`/`.segments`, melindungi file yang masih hidup). Core baru: `DownloadCategory`, `ChecksumVerifier`, `ArchiveExtractor`, `MediaMerger`, `DownloadScheduler`, `TempCleaner`, `ClipboardLinkWatcher` (C# + Kotlin). Harness C# 81/81 PASS; Kotlin `V060Test` 15/15 PASS.
- **Batch 2 — Browser**: grup tab (nama + warna, menu klik-kanan/tahan-lama "Pindah ke grup", dialog grup baru + kelola grup; Windows/Linux tersimpan di pengaturan, Android di JSON pengaturan), tab incognito (Windows: `RequestContext` tanpa cache; Linux: `CefRequestContext` tanpa `CachePath`; Android: `LOAD_NO_CACHE` + bersihkan cache saat keluar — tidak dicatat di tab yang ditutup, tidak menyimpan state; batasan jujur Android: cookie masih berbagi dengan tab biasa karena satu `CookieManager` per app), mode baca (skrip baru `native/shared-js/reader-extract.js` — heuristik readability-lite, diekstrak ke dialog baca dengan jumlah kata), terjemah halaman (buka versi terjemahan di tab baru, bahasa target dari pengaturan, bawaan "id"), cari di halaman (desktop: Ctrl+F, bilah cari + hitungan "N cocok"; Android: bilah cari + `findAllAsync` + `FindListener`), pengaturan per situs (User-Agent Bawaan/Mobile/Desktop/Kustom, gambar, JavaScript; diterapkan tiap navigasi + setelah disimpan; Reset mengembalikan bawaan). Core baru: `TabGroup`, `SiteSettings`, `ReaderMode`, `TranslateHelper` (C# + Kotlin).
- **Batch 3 — AI**: input suara (Windows/Linux: rekam mic lewat ffmpeg — dshow di Windows, pulse lalu alsa di Linux — lalu transkrip via Whisper provider yang sama dengan chat; Android: `SpeechRecognizer` sistem, bahasa id-ID, butuh izin mikrofon), jawaban AI dirender Markdown (Windows: FlowDocument-ish via `TextBlock` + inlines; Linux: markup Pango; Android: `Html.fromHtml` dari `MarkdownParser.toHtml`), mode agen (toggle di tab AI, maks 5 putaran, tiap panggilan alat minta persetujuan user dulu — dialog Ya/Tidak; alat: `page_info`, `list_downloads`, `pause_download`, `resume_download`, `enqueue_link` — hanya baca + antre/jeda/lanjut unduhan), lampiran video + ZIP (video: 3 frame kunci 0/30/60 detik + transkrip 90 detik pertama via Whisper; ZIP: teks dari entri, maks 100 KB/file + 500 KB total). Core baru: `MarkdownParser`, `AiAgent`, `WhisperClient`, `VoiceInput`, `AttachmentProcessor` (C# + Kotlin).
- Batas jujur yang dicabut dari v0.4.0/v0.5.0: merge video+audio, ekstrak arsip, input suara, dan Markdown AI kini ADA (lihat di atas). Yang masih belum ada: pemutar media / musik (slice 4, parkir), AI lampiran multi-gambar (satu lampiran per pesan; frame video ke-2/3 hanya dipakai bila frame pertama ada — frame pertama dikirim sebagai lampiran, transkrip selalu dikirim sebagai teks).
- Versi 0.6.0 di semua tempat (file `VERSION`, `versionName` APK, subtitle header desktop, teks Tentang, versi creator HAR).

### Fixed
- Kotlin `DownloadTableQuery.apply()`: filter status menimpa filter kategori (cabang `when` memakai daftar asli, bukan daftar yang sudah difilter kategori) — sekarang semua cabang memakai daftar yang sudah difilter. Ditemukan oleh `V060Test.tableQueryCategoryFilter` (diharapkan 2, dapat 3).
- CefGlue 120: `CefBrowserHost.CreateBrowser` menaruh `requestContext` di argumen TERAKHIR (bukan ke-5); `Find` hanya 4 argumen (tanpa identifier); request context diambil lewat `GetRequestContext()` (metode, bukan properti); handler find memakai `CefRectangle` (bukan `CefRect`). Ditemukan saat kompilasi Batch 2 Linux.
- CefSharp 156: tidak ada konstruktor `ChromiumWebBrowser(string, IRequestContext)` — incognito memakai properti `RequestContext` yang bisa diset sebelum `Load()`; `IWebBrowser.Find`/`StopFinding` sudah dihapus — find-in-page lewat DevTools `FindInPageClient`.
- Android: `addTextChangedListener { }` ambigu (bukan ekstensi core-ktx di proyek ini) — diganti `TextWatcher` eksplisit; `return@onLinkDetected` di lambda yang ditugaskan ke properti tidak valid — diganti guard `if (isAdded)`.

### Notes
- `TorrentDownloadTest.downloadFromRealSeeder` (Android) tetap gagal di sandbox Muse — butuh tracker + peer sungguhan; bukan regresi (53 tes selesai, hanya itu yang gagal). Di CI tes ini tetap jalan.
- `flutter analyze` tidak lagi dipakai di repo ini (Flutter sudah dihapus di v0.4.0); `dotnet build` 0 warning / 0 error, smoke test Linux (xvfb) lolos (browser dibuat + first paint, exit 124 = jalan penuh 30 detik; error sertifikat google.com di log adalah CA egress sandbox, bukan bug app).

## 0.5.0

### Added
- Paritas MJR Browser (iOS) v1.1.20 (tiga fitur): **tabel Unduhan**, **workspace Tools**, dan **sistem tab browser + buka-ulang tab** — di Windows (WPF), Linux (GTK), dan Android (Kotlin).
- Tabel Unduhan: filter Semua/Aktif/Antre/Jeda/Selesai/Gagal, cari (nama/URL/platform), sortir Terbaru/Terlama/Nama A–Z/Terbesar; baris (ikon status, nama + host•ukuran, % + kecepatan/status, bilah progres); panel detail (Windows/Linux) atau dialog detail (Android, ketuk baris); menu klik-kanan / tahan-lama (Jeda, Mulai/Lanjutkan, Coba lagi, Buka File, Tampilkan di folder, Hapus); tombol Jeda Semua + Lanjutkan Semua. Core baru: `DownloadTableQuery` (filter + cari + sortir, dipakai ketiga platform) dan `DownloadManager.CreatedAt` + `PauseAll()` + `StartAll()` (C#) / `pauseAll()` + `resumeAll()` (Kotlin). Harness C# 31/31 PASS; Kotlin `ParityTest` 11/11 PASS (termasuk round-trip JSON `createdAt` + fallback legacy). Perbedaan jujur vs iOS: multiplatform tidak punya status "Verifying" (Aktif = Downloading saja); "Tampilkan di folder" tidak ada padanannya di Android sehingga tidak ditampilkan.
- Workspace Tools: sidebar kategori (Semua/Unduhan/Developer/Privasi/Jaringan) + cari + grid kartu (min 220px; 2 kolom di Android). 10 kartu — Unduhan: Video Grabber (→ Browser), Terabox/YouTube/MEGA (→ tab Unduh + fokus kotak Tempel Link), Debrid (pill "N/5 Key", → kolom kunci di Pengaturan); Developer: Log Diagnostik (→ Forensik), Pindai QR; Privasi: AdBlock & Ekstensi (→ Userscript), Kata Sandi; Jaringan: Berbagi Berkas. Hanya tujuan yang benar-benar ada yang ditampilkan (aturan iOS: tanpa placeholder) — Musik (slice 4 parkir), Tambah Torrent (tidak ada UI tambah torrent), Remote Control, API Tester, DevTools, dan Proxy & DNS tidak ada di sini. Footer: "Torrent dan Debrid masih eksperimental."
- Pengaturan kunci Debrid (5 layanan: Real-Debrid, AllDebrid, Premiumize, TorBox, Mega-Debrid) akhirnya punya UI di ketiga platform — sebelumnya kuncinya hanya ada di data model (`MdmSettings.DebridKeys` / `debridKey()`) tanpa tempat mengisi; pill kartu Debrid menunjukkan jumlah kunci terisi.
- Sistem tab browser: satu tab = satu browser (Windows: satu `ChromiumWebBrowser` + satu `BrowserBridge` per tab; Linux: satu `CefBrowserView` per tab; Android: satu WebView + state per tab via `saveState`/`restoreState`). Strip tab + tombol "+" + tombol "↩ Buka tab yang ditutup"; Ctrl+T (tab baru), Ctrl+W (tutup tab), Ctrl+Shift+T (buka-ulang tab) di desktop; pengalih tab (dialog daftar tab + tab baru + buka tab yang ditutup) di Android. Tumpukan tab yang ditutup: 10 terakhir dengan URL asli (`ClosedTabStack`, dipakai ketiga platform); tab halaman awal tidak pernah dicatat; menutup tab terakhir meresetnya jadi halaman awal yang segar (bukan menutup jendela). Media dari tab latar tidak menguasai tombol "Unduh video" (hanya tab aktif). Perbedaan jujur vs iOS: daftar tab Android hanya di memori (tidak persisten antar proses); tidak ada tab inkognito di platform mana pun.
- Versi 0.5.0 di semua tempat (file `VERSION`, `versionName` APK, subtitle header desktop, teks Tentang, versi creator HAR).

### Fixed
- Windows (lama, ketemu saat port tabel): kandidat Tempel Link langsung terhapus `RefreshDownloads()` karena kandidat dan daftar unduhan berbagi wadah yang sama. Sekarang kandidat hidup di wadahnya sendiri (`CandidatesList`) — tidak lagi tertelan rebuild.
- Linux (lama, ketemu saat port tabel): tidak ada pemisah kandidat — sudah terpisah (`_candidatesBox`), tidak ada perubahan perilaku.

### Notes
- `TorrentDownloadTest.downloadFromRealSeeder` (Android) gagal di sandbox Muse — tes itu butuh tracker + peer torrent sungguhan dan jaringan sandbox tidak sampai ke sana; bukan regresi dari perubahan ini (file torrent tidak disentuh; 37/38 tes lain lolos, termasuk semua `ParityTest`). Di CI (internet penuh) tes ini tetap jalan.

## 0.4.0

### Added
- Native apps (scaffold, v0.4.0): Windows C# WPF (.NET 8) with a real Chromium browser tab (CefSharp.Wpf.NETCore 156.0.300) + 6-tab Fluent-style shell; Linux C# GtkSharp (GTK 3) shell with the same 6 tabs + Adwaita header bar; Android Kotlin shell with a Chromium WebView browser tab (address bar, back/forward, progress) + bottom navigation. Shared C# core library `Mdm.Core` with the multi-connection download engine (Range probe, 8–60 connections, 1 MB segments, retry-once per empty segment) used by Windows and Linux.
- Browser bridge (slice 1, v0.4.0): the 13 shared browser scripts (lift, timer bypass, Terabox stream/cleanup, generic stream, adblock, forensic recorder, gallery unlock, media detector, offline-page collector, storage snapshot) extracted verbatim from the Flutter code into `native/shared-js/` (single source of truth — Windows/Linux copy them, Android embeds them as assets); JS→native bridge on all three platforms with the same 3 channels (`MdmLog` / `MdmMedia` / `MdmShare`) — CefSharp `JavascriptObjectRepository` on Windows, CefGlue V8 extension + process messages on Linux, `addJavascriptInterface` on Android; scripts injected on every page load with the lift/timer/gallery settings. `Mdm.Core/MdmDebug` logs to stdout AND `~/.config/MisterDownloadManager/mdm-debug.log` when `MDM_DEBUG=1`.
- Downloads (slice 2, v0.4.0): `Mdm.Core` gained `DownloadManager` (queue max 3 concurrent, pause/resume/cancel, 500 ms speed window, `JobsChanged` throttled to 250 ms, queue persisted to `mdm_download_queue.json`, downloading→paused on restore), `HistoryStore` (`finallink_history.json`, max 200), `DownloadPaths` (files to `~/Downloads/MisterDownloadManager`, app data to `%APPDATA%` / `~/.config`); `DownloadEngine` now probes with a 1-byte Range GET (Dart parity) + reports per-chunk progress + falls back to a single no-Range download when the server ignores Range (probe 206, segments answered 200). Windows (WPF) + Linux (GTK) got real Downloads / History / File Saya pages wired to the manager (progress bars, speed, pause/resume/cancel, open file/folder, clear history) and the browser's "Unduh video" button now enqueues the last detected media and jumps to the Downloads tab. Android got a Kotlin port (`DownloadEngine` + `DownloadManager` + `HistoryStore`, same queue/history JSON filenames, download folder `getExternalFilesDir/FinalLink` — app-specific storage, no storage permission needed) with Downloads + History fragments (FileProvider for "Buka file"). Engine bugs fixed in this slice: resume used to destroy the already-downloaded prefix (`FileMode.Create` + copy of only `.part` files) — now it seeks to the existing length and appends; segments reported no progress (0% → 100% jump) — now per-chunk. Local end-to-end test vs a Range server on `[::1]`: 4/4 passed (fresh 5 MB download, resume from a 1 MB partial, Range-lying server fallback, history recorded). Sandbox note: .NET HttpClient to `127.0.0.1` is blocked in this sandbox (same as Java) — local tests use `[::1]`; the engine is unaffected on real machines.
- Platform (slice 3, v0.4.0): Tempel Link on the Downloads page of all three platforms — paste any link, the app detects the platform and lists downloadable candidates (YouTube muxed + audio-only, MEGA file/folder, Terabox folder, torrent, debrid, cloud, Cobalt social, short-link, direct file). C#: `MegaCrypto` (AES-128-CTR written by hand — .NET has no CTR mode — + CBC attr decrypt + ECB share-key decrypt, verified 13/13 against openssl vectors incl. a 4 MB cross-boundary decrypt), `MegaClient` (file info + folder listing + download URL), `YoutubeClient` (YoutubeExplode 6.6.4, H.264-first muxed + best audio-only), `TeraboxClient` (WAP jsToken + share/download + dlink, ndus cookie from settings when login is needed), `DebridClient` (Real-Debrid, AllDebrid, Premiumize, TorBox, Mega-Debrid), `CloudClients` (Dropbox, Google Drive, MediaFire, PixelDrain, GoFile), `CobaltClient`, `LinkResolver` (16-platform detector + short-link unshortener, max 12 hops), `TorrentClient` (MonoTorrent 2.0.7, .torrent + magnet with DHT metadata, verified end-to-end vs a real seeder: 5 MB file, SHA-256 match). Kotlin ports of all of the above (MEGA crypto via javax.crypto AES/CTR, YouTube via Innertube HTTP, torrent via a hand-written BitTorrent client — handshake, tracker announce, piece SHA-1 verify, BEP 9 metadata for magnets; no DHT on Android, magnets without trackers fail with an explicit message), plus `MdmSettings` (SharedPreferences: ndus cookie, Cobalt instance, debrid keys). MEGA-encrypted downloads now work end-to-end on all three platforms (download ciphertext → decrypt → final file). Settings dialog/panel on all three platforms (Terabox ndus cookie + Cobalt instance). Kotlin unit tests: 11/11 pass (MEGA crypto vectors, magnet/bencode parse, platform detect, torrent download from a real seeder over `[::1]`).
- AI + Kata Sandi + Tools + QR + Forensik + File Sharing (slice 5, v0.4.0): real AI + Tools tabs on all three platforms (Music stays a placeholder — slice 4 parked). C#: `SecretStore` (DPAPI on Windows, AES-256-GCM + random key file on Linux), `AiClient` (OpenAI-compatible chat, BYO key, sessions in `mdm_ai_sessions.json`, model list, usage tokens; image attachments sent as-is — no resize on desktop), `PasswordStore` (generator with guaranteed one char per class + autofill script), `QrCode` (QRCoder encode ECC L 8px + hand-written PNG decoder for decode — QRCoder emits 1-bit grayscale PNGs, sub-byte unpacking required), `FileSharingServer` (raw TcpListener HTTP, token-gated, listing + download + delete, traversal guard), `ForensicStore` (6 event kinds, per-host clearing, API endpoints, HAR 1.2 + cURL + JSON/HTML reports, 7-pattern secret scan, storage snapshot + diff), `UserscriptManager` (11 builtin toggles + custom .js import). Windows: BrowserBridge rewritten — MdmLog routes forensic events + `__mdmEval` results, `EvalAsync` via CefSharp, autofill, userscript-aware cached injection; WPF AI page (sessions, settings dialog with model picker, plain-text bubbles, token line) + Tools page (connections 8–60, ndus/Cobalt, 6 platform notes, clear history, tool buttons) + 5 code-built windows (Passwords, QR, Forensics, File Sharing, Userscripts) + File Saya upgraded to a full manager (subfolders, search, sort, delete, copy path, WiFi share). Linux: CefBrowserView wired the same way (`__mdmEval` helper + TCS, forensic routing, autofill, SetHost on navigation); GTK AI + Tools notebook pages + 5 dialogs + File Saya upgrade. Verified live on Linux (xvfb): fetch observed by the recorder (`mdmForensic net GET … status 200`) → `forensic recorded` in the bridge → store; `__mdmEval` round-trip returned `fetched:21`. Kotlin ports of all of the above (EncryptedSharedPreferences with plain fallback, AI with Dart-faithful image resize ≤1600px JPEG q85, ML Kit + CameraX QR camera, zxing-core encode/decode, raw ServerSocket sharing, forensic store, userscript manager) + Ai/Tools/Passwords/QR/Userscripts/FileSharing/Forensics fragments; MainActivity now keeps tab fragments alive (hide/show — the browser no longer reloads on every tab switch, and Forensics can eval the live WebView). Kotlin unit tests: 27/27 pass (PlatformClientsTest 10 + Slice5Test 16 + TorrentDownloadTest 1 — the torrent e2e needs the `[::1]` seeder + tracker rig running). Android APK 30,407,023 B (sha256 `6d731593…`, CameraX + ML Kit grew it from 7 MB), all 14 new slice-5 classes in classes3.dex, all 13 JS assets byte-identical. Honest limits (same as the Flutter source): AI replies are plain text (no markdown), desktop QR decode is PNG-only (JPEG scan is Android-only), desktop AI image attachments are not resized, voice input is not ported, and the recorder only observes — no request interception or breakpoints. .NET build 0 warnings / 0 errors.
- Installer + release switch + Flutter removed (slice 6, v0.4.0): the native apps are the release now. Windows: new Inno Setup script `native/installer/windows/installer.iss` packages the self-contained WPF publish output (CefSharp + CEF runtime included, same AppId as the Flutter installer so it upgrades the old install); CI builds it with `iscc` + the version from the `VERSION` file. Linux: new `native/installer/linux/build-deb.sh` builds the .deb from the self-contained GTK publish output (`/usr/lib/misterdownloadmanager/`, `/usr/bin/misterdownloadmanager` symlink, desktop file + 512px icon; Depends: GTK 3 + CEF system libraries + libicu alternatives — libsecret/libmpv dropped, the native app uses neither). Android: the release APK is the native Kotlin `assembleDebug` build (debug-signed, no release keystore yet). Workflow: the three Flutter jobs are gone; `publish` now needs the three native jobs and reads the version from the `VERSION` file (0.4.0) instead of `pubspec.yaml`. Flutter deleted from the repo: `lib/`, `android/` (Flutter), `windows/`, `linux/`, `test/`, `assets/`, `pubspec.yaml`, `pubspec.lock`, `analysis_options.yaml`, `tools/extract-shared-js.py` (119 files) — `native/shared-js/` is the source of truth for the scripts now. Docs rewritten in the same batch: BUILDING.md (native build), README.md, FEATURES.md, LIMITATIONS.md, PRIVACY.md. Honest gaps vs the retired Flutter v0.3.0: no media player / Music tab is a placeholder (slice 4, parked), no video+audio ffmpeg merge (muxed ≤720p + audio-only only), no archive extraction, no voice input, AI replies are plain text.
- Docs: README migration notice + this changelog entry in the same push.

### Changed
- The release switched from the Flutter artifacts to the native artifacts (Windows Setup from the WPF publish, Linux .deb from the GTK publish, APK from the Kotlin build). The Flutter builds are gone with the Flutter code.

### Fixed
- CefSharp API facts (verified against the 156.0.300 assemblies + CefSharp source): each UI binding ships its OWN `CefSettings` class — WPF uses `CefSharp.Wpf.CefSettings` (`using CefSharp.Wpf;`), not `CefSharp.CefSettings`. `Cef.IsInitialized` is `bool?` — test with `!= true`. CefSharp requires `PlatformTarget x64` (AnyCPU is rejected by its .targets). Building the WPF project on Linux needs `<EnableWindowsTargeting>true</EnableWindowsTargeting>`.
- CefGlue (Linux) fork bomb: `CefMainArgs` needs `argv[0]` = program name — .NET `Main(string[] args)` excludes it, so without prepending it the first subprocess argument (`--type=zygote`) was treated as the program name, the `--type` switch was lost, `ExecuteProcess` returned -1 in every subprocess, and each subprocess ran the full app (99 processes in 25 s, none finishing `Initialize`). Fixed by prepending `Environment.ProcessPath` + a `--type=` guard that exits subprocesses immediately. `CefRuntime.Load(path)` is unsupported on Linux — plain `Load()` only. `WinExe` on Linux discards all console output — the Linux project is `Exe`. `CreateBrowserSync` returns null when called off CEF's UI thread — browser creation now goes through `CefRuntime.PostTask(CefThreadId.UI, ...)` + async `CreateBrowser`. No zygote from a .NET host (forking a multithreaded managed process kills GPU/renderer children) — `--no-zygote`, plus `--disable-gpu` and `--disable-dev-shm-usage` for headless/small-`/dev/shm` machines. CefGlue 120 has no message router (`window.cefQuery` does not exist) — JS→C# goes through a V8 extension + `CefProcessMessage`.
- Linux browser verified end-to-end (xvfb): browser created (id=1), first paint 800×600, V8 context on the real page, `load end` status 200, `MdmMedia` messages received for both a `<video>` element and an `.mp4` link. .NET build 0 warnings / 0 errors; Android APK 5,949,791 B (sha256 `1f353069…`), all 13 JS files byte-identical inside its assets.

## 0.3.0

### Added
- Desktop WebView engines: Windows uses real WebView2 (Edge Chromium) and Linux uses CEF 149, so the Browser tab is a full browser on desktop — no more "open in external browser" fallback. One `MdmWebController` abstraction serves webview_flutter (Android), WebView2 (Windows), and CEF (Linux); the app starts the desktop engines before `runApp`. CEF cannot use a wildcard JavaScript channel origin, so Linux bridges JS→Dart through a tiny loopback HTTP server on 127.0.0.1 (POST + Private Network Access header); Windows posts through `window.chrome.webview.postMessage`.
- Liquid Glass + 92vh dialogs (v1.1.12): GitHub Overlay dialogs stretch to 92vh with a frosted-glass style (dark/light aware, blur 24px + saturate 1.6), and docked sheets are no longer lifted past 96% of viewport height.
- Generic stream detection (v1.0.93): any site's `.m3u8`/`.mp4`/`.mov`/`.m4v` links (og:video / twitter:player:stream metas + script scans) get an in-page video player injected, with ad-domain filtering and Terabox hosts skipped.
- Timer bypass, full port (v1.0.75): three modes — virtual clock (wraps Date/performance.now/timers ×50 while an episode is armed), resolver (shrinks intervals/timeouts to 20–25ms + unlocks hidden UI), or both — plus optional auto-click "Get Link" (one click per episode, 60s window). Mode + auto-click are set in Browser settings. Fully generic — no per-provider matchers exist in the iOS source.
- Music: shuffle + repeat (off → all → one) in the player and Music tab; MP3 artwork (ID3v2 APIC) shown in the player and song rows.
- YouTube: codec labels (H.264 / VP9 / AV1 / AAC / Opus / Vorbis) on every stream row, H.264-first ordering, and one row per resolution (duplicates removed, preferring H.264 then higher bitrate).
- WiFi file sharing (FileSharingView): a LAN file server over the Downloads folder with a QR code + URL, a fresh 8-hex pairing token per start, token required on every request (403 otherwise), file download + delete, path-traversal guard; stops when the app goes to background.
- Offline web source (v1.0.94): "Simpan halaman offline" downloads the page plus its resources (max 200 files / 100 MB total / 20 MB per file), rewrites links to local files, and saves an index.html + ZIP.
- Forensics recorder + power tools (v1.0.95–1.0.99, DRM v1.1.0): records fetch/XHR (with JWT sniffing + m3u8 `#EXT-X-KEY` peek), WebSocket frames, crypto.subtle operations (algorithm names only, never key material), and EME/DRM events; the forensics sheet adds live network recording, API endpoint grouping, JWT payload view, DRM section, storage snapshot + diff, secret scanning (masked hits), and HAR / cURL / JSON / HTML export. Power tools: download the playing video (direct file, or HLS → MP4 via ffmpeg when available), download all images as a ZIP (max 100 URLs / 100 MB), export the current session (URL + history + cookies) as JSON.
- Media playback actually works now: `media_kit_libs_video` added — without it, media_kit had no mpv backend on any platform and the player could not play anything (the v0.2.0 APK shipped without it; playback was never tested on a real device). Linux runtime needs system `libmpv2` (declared in the .deb Depends); CI installs `libmpv-dev` + `libepoxy-dev` for the Linux build.

### Changed
- Linux build dependencies: `clang cmake ninja-build pkg-config libpulse-dev libmpv-dev libepoxy-dev` added to the build-linux job (CEF + media_kit_video plugin requirements).
- Linux .deb now declares `Depends: libgtk-3-0, libsecret-1-0, libmpv2`.
- LIMITATIONS.md: new honest notes for the desktop engines (Linux has no JS return values, early page fetches can escape the recorder, no cookies exposed on desktop) and the timer bypass (no captcha, no per-provider matchers).

### Fixed
- Desktop WebView shim syntax: the minified `mk()` bridge had an unbalanced brace that made both shims invalid JavaScript; rewritten in readable form and covered by a Node harness (4/4).
- Linux build: first attempt failed at CMake because `media_kit_video_plugin` links `PkgConfig::mpv` — fixed by installing `libmpv-dev` + `libepoxy-dev`.
- Windows build: the STL1011 silence attempt used a misspelled macro (`__SILENCE_EXPERIMENTAL_COROUTINE_DEPRECATION_WARNINGS`); corrected to `_SILENCE_EXPERIMENTAL_COROUTINE_DEPRECATION_WARNINGS` so the define actually reaches the webview_windows plugin build.

## 0.2.0

### Added
- Download manager: queue (max 3 concurrent), pause/resume with Range, persistence across restarts, MEGA restarts from scratch (cipher depends on byte offset).
- MEGA folders: browse folder links, share-key decryption, per-file download.
- Terabox: browse subfolders, prefill from the browser's "Unduh di MDM" share button.
- Torrents: .torrent + magnet links (DHT metadata for magnets), peer download, pause/resume/stop.
- Debrid: Real-Debrid, AllDebrid, Premiumize, TorBox, Mega-Debrid (keys in secure storage).
- Archive extraction: ZIP, TAR, TAR.GZ into a same-named subfolder.
- YouTube view: search (Video | Music tabs), muxed + audio-only streams, video-only + audio auto-merge via ffmpeg.
- Media player (mpv): full-screen video/audio player, mini player bar, Music tab (Spotify-style), My Files (browse the download folder).
- AI tab: OpenAI-compatible chat (own key), saved sessions, one image/file attachment per question, voice input, token usage; browser AI panel (ask about the current page).
- Password manager: encrypted on-device, generate, browser autofill.
- QR scanner: camera + image file (zxing2), opens URLs in the browser.
- Web forensics (subset): page info, HTTP headers, cookies, scripts, localStorage, fingerprint probes.
- Page-source download (Unduh Source Web) from the browser menu.
- Userscript manager: per-script toggles, import .js files.
- Desktop shell (Windows/Linux): sectioned sidebar with an active-download badge, two-column Downloads.
- Browser power: lift script with docked-sheet guard (v1.1.11), MediaFire empty-bar skip, general hide guard (v1.1.10), Terabox video guard + share button (v1.1.12), Gallery Unlock userscript, floating DevTools + media buttons (v1.1.8), Via-style address pill with select-all (v1.1.10), collapse empty gaps (v1.1.14; v1.1.15: visible-text check, ad-iframe exception, trim trailing min-height so the footer rises), Terabox in-page video streaming without login (v1.1.16: API-first, `__INITIAL_STATE__` fallback, HLS via signed streaming URL).

### Changed
- Tab bar grows to six tabs: Browser, Unduh, Riwayat, Musik, AI, Tools.
- Riwayat tab gains a "File Saya" segment (the download-folder file manager).
- README redesigned as an English landing page + FEATURES / BUILDING / LIMITATIONS / PRIVACY docs.
- Release bodies now use the standard template (What's New / Improvements / Bug Fixes / Downloads / Compatibility / Installation Notes / Full Changelog), generated from this changelog.

### Fixed
- MEGA decryption: the 32-byte link key is merged — it must be unmerged (XOR first 16 bytes with second 16) before use; without this, downloads were garbage and file names always fell back to "mega-file".
- MEGA attributes: decrypt with raw CBC (no padding) instead of PKCS7, which always threw on NUL-padded attributes.
- Terabox `listFiles` now navigates subfolders (`root=0&dir=<fs_id>`).
- file_picker upgraded 8.3.7 → 13.4.1: the 8.x Android module was compiled against android-34 and failed the compileSdk 36 check (`:file_picker:checkReleaseAarMetadata`); 13.x has no Android module of its own (federated `android_file_picker`). share_plus upgraded 10.1.4 → 13.3.1 and flutter_secure_storage 9.2.4 → 11.2.0 for the same reason (file_picker 13.x needs win32 6.x; share_plus 10.x and secure-storage-windows 3.x pin win32 5.x). mime forced to ^2.0.0 via `dependency_overrides` because share_plus 13.x needs mime 2.x while dtorrent_task 0.4.1 (latest) still pins mime 1.x — dtorrent_task only uses `lookupMimeType`, unchanged in mime 2.0.0. file_picker 13.x also changes the Dart API (`FilePicker.pickFiles()` returns `List<PlatformFile>`, bytes via `readAsBytes()`); share_plus 13.x deprecates `Share` in favor of `SharePlus.instance.share(ShareParams(...))` — both migrated.
- pubspec structure: the v0.2.0 dependencies were accidentally written under `dependency_overrides:` instead of `dependencies:`, so the Android plugin registrant silently omitted WebView, SharedPreferences, foreground service, and the other plugins (the APK built and analyze passed, but the app would have failed at runtime with MissingPluginException). All 18 packages moved back to `dependencies:`; the registrant now lists all 19 Android plugins.
- Random password generator now guarantees at least one lowercase, one uppercase, one digit, and one symbol (previously pure random — a 16-char password could contain no digit at all, ~8% chance, and the "mixed chars" test failed intermittently in CI run #66).
- Linux CI: added system dependencies `libsecret-1-dev` (required by flutter_secure_storage 11) and `libasound2-dev` (required by volume_controller, ALSA) to the build-linux job.

## 0.1.1
- Per-platform themes: Android Material 3, Windows Fluent, Linux Adwaita. (iOS/macOS themes are dead code — those folders were removed; they are not built in this repo.)
- Workflow: old runs auto-cancel on a new push (concurrency, saves GitHub Actions quota).
- Releases are versioned (v0.1.1) + `latest` stays; each release shows the three apps + fix notes.

## 0.1.0
- First release: Flutter scaffold + core downloader (browser, YouTube, MEGA, Terabox, social via Cobalt, cloud, short-link resolver) + download history.
- Safari-style bottom chrome (collapses to a host pill on scroll).
