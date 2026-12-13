# Publishing — Native Host `Mjr.NativeHost` + ekstensi browser MJR

> Status apa adanya (diperbarui main agent 2026-12-13 sesudah merge
> port): folder `native/src/Mjr.NativeHost/` dan folder `extension/`
> SUDAH ADA di tree hasil merge (host C# + ekstensi rebrand), dan
> intake Windows (`ExtensionIntake` + `ExtensionJobWatcher` +
> jendela Tools "Ekstensi Browser") juga sudah ada. Yang BELUM:
> bukti compile/publish di CI, uji perangkat, dan store listing.
> Diff workflow/solution di §2 adalah USULAN yang harus diterapkan
> main agent lewat editor web GitHub dengan persetujuan user, lalu
> dibuktikan lewat CI dan uji perangkat. Jangan klaim host/ekstensi
> "jalan" sebelum bukti itu ada.

Konvensi yang dipakai dokumen ini (dari tugas port, BUKAN dari file yang
sudah ada di salinan — host agent yang memastikan kebenarannya):

- Host C# baru hidup di `native/src/Mjr.NativeHost/`, `OutputType` Exe,
  menghasilkan `Mjr.NativeHost.exe` (Windows).
- Ekstensi rebrand hidup di folder root `extension/`.
- Nama host native-messaging (`name` di manifest host) adalah
  `com.mjrbrowser.host` — ditetapkan oleh implementasi host
  (`Mjr.NativeHost/HostConstants.cs`) dan pendaftaran app
  (`Mjr.Core/ExtensionHostRegistration.cs`); nama di manifest host,
  izin ekstensi, dan registrasi harus sama persis, huruf demi huruf.

## 1. Windows — apakah `installer.iss` perlu diubah?

Jawaban berdasarkan bukti file: **TIDAK perlu baris `[Files]` tambahan,
SEPANJANG langkah publish host di §2 menulis ke folder output yang sama**
(`publish-windows-native`). Installer TIDAK diubah dalam pekerjaan ini.

Bukti — `native/installer/windows/installer.iss`, seksi `[Files]`
(satu-satunya baris `[Files]` di file itu):

```ini
[Files]
Source: "..\..\..\publish-windows-native\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
```

Alasannya:

1. `installer.iss` berada di `native/installer/windows/`, jadi
   `..\..\..\publish-windows-native\*` menunjuk ke folder
   `publish-windows-native/` di root repo — folder yang sama dengan
   tujuan `-o publish-windows-native` pada langkah publish
   `Mjr.Windows` yang sudah ada di workflow (lihat §2).
2. Polanya adalah glob `*` dengan flag `recursesubdirs` — file apa pun
   yang ada di folder itu pada saat `iscc` dijalankan akan ikut
   terinstal, termasuk `Mjr.NativeHost.exe` di tingkat atas folder,
   tanpa perlu menyebut namanya satu per satu.
3. Karena itu, syaratnya bukan baris installer baru, melainkan urutan
   dan tujuan publish: langkah publish host HARUS berjalan SEBELUM
   langkah `iscc` dan HARUS memakai `-o publish-windows-native` yang
   sama. Bila salah satu syarat itu tidak dipenuhi, host tidak akan
   ada di installer — bukan karena glob-nya kurang, melainkan karena
   file-nya tidak ada di folder itu saat installer dibangun.

### Baris tambahan — hanya bila host dipublish ke folder TERPISAH

Bila koordinator memutuskan host dipublish ke folder output yang
berbeda (mis. `publish-native-host`), baris di bawah ini adalah
usulan untuk main agent — BUKAN perubahan yang diterapkan di sini,
dan `installer.iss` tetap tidak disentuh dalam pekerjaan ini:

```ini
Source: "..\..\..\publish-native-host\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
```

Catatan: menambah baris terpisah dengan `DestDir: "{app}"` yang sama
akan menaruh host berdampingan dengan `MJRBrowser.exe`. Jangan ubah
`DestDir`, `[Icons]`, atau `[Run]` yang sudah ada. Keputusan folder
sama vs. folder terpisah adalah keputusan koordinator/main agent;
rekomendasi dokumen ini: folder yang sama (§2), supaya tidak ada
baris installer baru sama sekali.

## 2. Diff workflow yang DIBUTUHKAN (`.github/workflows/build.yml`)

JANGAN ubah file workflow apa pun dalam pekerjaan ini. Blok-blok di
bawah ini adalah usulan diff untuk diterapkan main agent lewat editor
web GitHub dengan persetujuan user.

Sumber yang dibaca (baca-saja): `.github/workflows/build.yml`, job
`build-windows-native` — `runs-on: windows-latest`,
`actions/setup-dotnet@v4` dengan `dotnet-version: "8.0.x"`,
`dotnet build native/Mjr.sln -c Release --nologo`, lalu publish
Windows yang sudah ada:

```yaml
- run: dotnet publish native/src/Mjr.Windows/Mjr.Windows.csproj -c Release -r win-x64 --self-contained true -o publish-windows-native --nologo
```

### 2a. Langkah publish host (job `build-windows-native`)

Tambahkan SATU langkah, tepat SETELAH langkah publish `Mjr.Windows`
di atas dan SEBELUM langkah `choco install innosetup` / `iscc`,
dengan konfigurasi yang sama (Release, runtime `win-x64`,
self-contained, folder output yang sama):

```diff
       - run: dotnet publish native/src/Mjr.Windows/Mjr.Windows.csproj -c Release -r win-x64 --self-contained true -o publish-windows-native --nologo
+      - run: dotnet publish native/src/Mjr.NativeHost/Mjr.NativeHost.csproj -c Release -r win-x64 --self-contained true -o publish-windows-native --nologo
       - run: choco install innosetup -y
```

Yang harus diverifikasi host agent sebelum langkah ini dianggap benar
(belum bisa diverifikasi dari salinan ini, karena `.csproj` host
belum ada):

- Path `.csproj` persis `native/src/Mjr.NativeHost/Mjr.NativeHost.csproj`.
- `OutputType` Exe dan nama output `Mjr.NativeHost.exe`
  (`AssemblyName`, bila disetel, harus menghasilkan nama itu).
- Target framework kompatibel dengan `setup-dotnet` `8.0.x` yang
  dipakai job ini; bila host menargetkan framework lain, langkah
  `setup-dotnet` harus disesuaikan — itu di luar usulan ini dan harus
  diputuskan eksplisit.

Tidak ada perubahan pada langkah `iscc`, `upload-artifact`, atau job
`publish` — nama artefak installer tetap
`MJRBrowser-Windows-Setup.exe` seperti sebelumnya.

### 2b. Penambahan proyek ke `native/Mjr.sln`

JANGAN ubah `Mjr.sln` dalam pekerjaan ini. Usulan untuk main agent
(terapkan lewat editor web GitHub dengan persetujuan user):

1. Tambahkan satu entri `Project` untuk `Mjr.NativeHost`, mengikuti
   pola entri `Mjr.Core` / `Mjr.Windows` / `Mjr.Linux` yang sudah ada
   di file itu (GUID tipe proyek C# yang sama
   `{FAE04EC0-301F-11D3-BF4B-00C04F79EFBC}`), dengan **GUID proyek
   BARU yang dibuat khusus untuk proyek ini** — jangan memakai ulang
   GUID proyek yang sudah ada. GUID-GUID yang sudah terpakai di
   `Mjr.sln` salinan ini dan TIDAK boleh dipakai ulang:
   folder `src` `{0A17B613-90CE-46D8-88BC-EA67D4A37DF5}`,
   `Mjr.Core` `{4056BC96-3E45-4285-B0C1-140D6DCE0B9F}`,
   `Mjr.Windows` `{8635A1D7-73F7-4EE6-A3FF-EED4A1E23D2F}`,
   `Mjr.Linux` `{E360C397-5F1F-49F2-922B-A3ECBF9F8F74}`.

   ```diff
    Project("{FAE04EC0-301F-11D3-BF4B-00C04F79EFBC}") = "Mjr.Linux", "src\Mjr.Linux\Mjr.Linux.csproj", "{E360C397-5F1F-49F2-922B-A3ECBF9F8F74}"
    EndProject
   +Project("{FAE04EC0-301F-11D3-BF4B-00C04F79EFBC}") = "Mjr.NativeHost", "src\Mjr.NativeHost\Mjr.NativeHost.csproj", "{<GUID-BARU>}"
   +EndProject
   ```

2. Tambahkan empat baris konfigurasi proyek yang sama polanya di
   `GlobalSection(ProjectConfigurationPlatforms)` (Debug + Release,
   `ActiveCfg` + `Build.0`, `Any CPU`), memakai `<GUID-BARU>` yang
   sama:

   ```diff
   +		{<GUID-BARU>}.Debug|Any CPU.ActiveCfg = Debug|Any CPU
   +		{<GUID-BARU>}.Debug|Any CPU.Build.0 = Debug|Any CPU
   +		{<GUID-BARU>}.Release|Any CPU.ActiveCfg = Release|Any CPU
   +		{<GUID-BARU>}.Release|Any CPU.Build.0 = Release|Any CPU
   ```

3. Tambahkan satu baris di `GlobalSection(NestedProjects)` supaya
   proyek tampil di bawah folder `src`, memakai GUID folder `src`
   yang sudah ada:

   ```diff
   +		{<GUID-BARU>} = {0A17B613-90CE-46D8-88BC-EA67D4A37DF5}
   ```

4. Tanpa entri solution ini, `dotnet build native/Mjr.sln` di
   workflow tidak membangun host (langkah publish §2a tetap bisa
   berjalan sendiri, tetapi build solution tidak mencakupnya).
   Setelah entri ditambahkan, build solution yang gagal pada host
   akan menggagalkan job seperti proyek lain — itu perilaku yang
   diinginkan, bukan efek samping yang perlu dihindari.

## 3. Linux — isi `.deb`, manifest host, dan registrasi manual

Sumber yang dibaca (baca-saja): `native/installer/linux/build-deb.sh`
dan job `build-linux-native` di workflow (`dotnet publish
native/src/Mjr.Linux/Mjr.Linux.csproj -c Release -r linux-x64
--self-contained true -o publish-linux-native`, lalu
`bash native/installer/linux/build-deb.sh publish-linux-native
"<versi>" MJRBrowser-linux.deb`). `build-deb.sh` TIDAK diubah dalam
pekerjaan ini.

### 3a. Bagaimana `.deb` yang ada bekerja — dan apa konsekuensinya

`build-deb.sh` menyalin SELURUH isi folder publish ke dalam paket:

```bash
cp -r "$PUBLISH_DIR/"* "$PKG/usr/lib/mjrbrowser/"
chmod 755 "$PKG/usr/lib/mjrbrowser/MJRBrowser"
```

Jadi, seperti di Windows, file host Linux akan ikut masuk `.deb`
secara otomatis BILA langkah publish host Linux menulis ke folder
`publish-linux-native` yang sama SEBELUM `build-deb.sh` dijalankan.
Itu adalah usulan workflow Linux yang masih harus ditulis/diputuskan
oleh main agent (job `build-linux-native` saat ini tidak punya
langkah publish host) — dokumen ini tidak mengarang perintah
publish-nya, karena nama proyek/runtime/output host Linux belum
ditetapkan di salinan ini. Yang harus diputuskan dan dibuktikan:
nama file executable host Linux (jangan diasumsikan sama dengan
`Mjr.NativeHost.exe` — build Linux lazimnya tanpa `.exe`), runtime
`linux-x64`, dan apakah host self-contained seperti `Mjr.Linux`.

Dua hal yang TIDAK otomatis dari `cp -r` di atas dan harus
ditangani eksplisit saat langkah Linux ditulis:

- Izin eksekusi: script hanya melakukan `chmod 755` pada
  `MJRBrowser`. Executable host harus dipastikan dapat dieksekusi
  (`chmod 755`) di dalam paket — entah karena publish sudah
  menghasilkannya demikian, atau lewat baris tambahan di
  `build-deb.sh` yang diterapkan main agent dengan persetujuan user.
- Dependensi: `DEBIAN/control` di script mencantumkan dependensi
  untuk app GTK/CEF. Bila host Linux butuh pustaka sistem tambahan
  di luar daftar itu, daftar `Depends:` harus ditambah — jangan
  diasumsikan daftar yang ada sudah cukup.

### 3b. Daftar file yang harus masuk `.deb`

| File | Lokasi di dalam paket | Keterangan |
| --- | --- | --- |
| Executable host Linux (nama final dari host agent) | `/usr/lib/mjrbrowser/<nama-executable-host>` | Berdampingan dengan `MJRBrowser` dan seluruh output publish `Mjr.Linux`; harus dapat dieksekusi. |
| Template manifest host untuk Firefox | `/usr/share/mjrbrowser/native-messaging/com.mjrbrowser.host.json` (usulan lokasi; belum ada di script) | Contoh manifest yang disalin pengguna ke `~/.mozilla/` pada langkah registrasi §3c. Bukan lokasi aktif — browser tidak membaca manifest dari `/usr/share`. |
| Template manifest host untuk Chrome/Chromium | `/usr/share/mjrbrowser/native-messaging/com.mjrbrowser.host.json` (usulan lokasi; dapat berupa file yang sama atau berbeda dari Firefox bila isinya berbeda) | Contoh manifest yang disalin pengguna ke `~/.config/google-chrome/` pada langkah registrasi §3c. Bukan lokasi aktif. |
| (Opsional, bila main agent memutuskan) skrip registrasi | `/usr/lib/mjrbrowser/` atau `/usr/share/mjrbrowser/` | Hanya bila diputuskan; tidak ada skrip seperti itu di salinan ini dan dokumen ini tidak menulisnya. |

Yang TIDAK boleh masuk `.deb` sebagai file yang langsung aktif:
manifest di home directory pengguna. Paket `.deb` diinstal sebagai
root dan tidak boleh menulis ke `~` pengguna — registrasi adalah
langkah per pengguna (§3c).

### 3c. Lokasi manifest host Linux (lokasi AKTIF, per pengguna)

Manifest adalah file JSON yang memberi tahu browser di mana host
berada (`path` menunjuk ke executable di `/usr/lib/mjrbrowser/`)
dan ekstensi mana yang boleh memanggilnya (`allowed_origins` berisi
ID ekstensi). Nama file harus `com.mjrbrowser.host.json`, sama dengan `name`
di dalam manifest. Isi manifest (termasuk `name`, `path`,
`allowed_origins`, dan `type`) ditetapkan host agent — dokumen ini
tidak mengarang isinya.

| Browser | Lokasi manifest aktif |
| --- | --- |
| Firefox | `~/.mozilla/native-messaging-hosts/com.mjrbrowser.host.json` |
| Google Chrome | `~/.config/google-chrome/NativeMessagingHosts/com.mjrbrowser.host.json` |
| Chromium (bila dipakai, bukan Chrome) | `~/.config/chromium/NativeMessagingHosts/com.mjrbrowser.host.json` — lokasi ini TIDAK disebut di tugas; dicantumkan sebagai kemungkinan yang harus dikonfirmasi, bukan fakta yang sudah ditetapkan. |

### 3d. Langkah registrasi manual (Linux, per pengguna)

Lakukan setelah `.deb` terinstal dan setelah ID ekstensi diketahui
(ID unpacked berubah-ubah — lihat `extension/README.md`):

1. Pastikan executable host ada dan dapat dieksekusi:
   `ls -l /usr/lib/mjrbrowser/` — cari nama executable host final
   dan pastikan izinnya dapat dieksekusi.
2. Buat folder manifest bila belum ada:
   `mkdir -p ~/.mozilla/native-messaging-hosts` (Firefox) dan/atau
   `mkdir -p ~/.config/google-chrome/NativeMessagingHosts` (Chrome).
3. Salin template manifest dari paket (§3b) ke lokasi aktif (§3c),
   atau tulis file manifest di lokasi aktif dengan isi yang
   ditetapkan host agent. Pastikan field `path` di dalam manifest
   menunjuk ke `/usr/lib/mjrbrowser/<nama-executable-host>` yang
   benar dan `allowed_origins` memuat ID ekstensi yang sedang
   terpasang (format `chrome-extension://<ID-EKSTENSI>/`).
4. Tutup SEMUA jendela browser yang bersangkutan, lalu buka lagi —
   browser membaca manifest host saat start.
5. Uji dari ekstensi (lihat `extension/README.md`). Bila ID ekstensi
   berubah (hapus lalu Load Unpacked / Load Temporary ulang),
   ulangi langkah 3 dengan `allowed_origins` yang baru — manifest
   lama tidak akan cocok dengan ID baru.
6. Bila `.deb` diperbarui, registrasi per pengguna di `~` TIDAK
   tertimpa oleh paket — tetapi bila `path` executable berubah
   (nama file berubah), manifest di `~` harus diperbarui manual.

### 3e. Yang masih harus diubah di luar dokumen ini (Linux)

- Langkah publish host Linux di job `build-linux-native`
  (workflow) — belum ditulis; main agent dengan persetujuan user.
- Baris `chmod 755` host + penyalinan template manifest ke
  `/usr/share/mjrbrowser/native-messaging/` di `build-deb.sh` —
  belum ditulis; main agent dengan persetujuan user. Dokumen ini
  TIDAK mengubah `build-deb.sh`.

## 4. Windows — registrasi host (catatan, bukan langkah yang diklaim)

Di Windows, manifest host native-messaging untuk Chrome dibaca
lewat registry (`HKCU\Software\Google\Chrome\NativeMessagingHosts\com.mjrbrowser.host`,
nilai default = path file manifest JSON) dan untuk Firefox lewat
registry yang setara
(`HKCU\Software\Mozilla\NativeMessagingHosts\com.mjrbrowser.host`).
Dokumen ini TIDAK menetapkan siapa yang menulis registry itu —
apakah installer, app MJR lewat jendela Tools, atau langkah manual —
karena tidak ada keputusan itu di salinan ini. Host agent / main
agent harus menetapkannya eksplisit sebelum mengklaim instalasi
Windows "selesai"; sampai saat itu, instalasi lewat installer
hanya terbukti (bila §2 diterapkan) menaruh `Mjr.NativeHost.exe`
di folder app, BUKAN mendaftarkan host ke browser.

## 5. Berutang (jujur)

- Host `Mjr.NativeHost` belum ada di salinan ini: belum ada
  `.csproj`, belum terbukti compile, belum terbukti publish,
  belum terbukti `Mjr.NativeHost.exe` dihasilkan.
- Ekstensi di `extension/` belum ada di salinan ini: belum ada
  `manifest.json`, belum ada ID ekstensi, belum ada store listing.
- Diff workflow §2 dan diff `Mjr.sln` §2b belum diterapkan —
  harus diterapkan main agent lewat editor web GitHub dengan
  persetujuan user, lalu dibuktikan lewat CI.
- `installer.iss` tidak diubah (dan tidak perlu diubah bila §2a
  dipakai); `build-deb.sh` tidak diubah (perubahan Linux §3e
  masih berutang).
- Nama host adalah `com.mjrbrowser.host` (lihat atas). Isi manifest,
  nama executable host Linux, dan pemilik langkah registrasi Windows
  (§4) masih berutang — harus diisi dari implementasi yang sebenarnya,
  bukan dari dokumen ini.
- Uji perangkat belum ada: instalasi dari installer Windows,
  instalasi `.deb`, registrasi host, dan klik unduhan dari
  ekstensi ke antrean MJR semuanya belum dibuktikan.
- Tidak ada secret/kunci/token/cookie yang terlibat atau ditulis
  dalam pekerjaan ini.
