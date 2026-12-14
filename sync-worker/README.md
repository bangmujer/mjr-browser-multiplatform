# MJR Sync — Cloudflare Worker

Pengganti Chrome Sync (Google menutup Sync API pihak ketiga sejak
2021; menyamar jadi Chrome resmi melanggar ToS). MJR Sync adalah
jembatan antar perangkat MJR (Windows/iOS/Mac/Android) milik
pengguna sendiri:

- **Cloudflare Workers** = API sync, tanpa VPS.
- **R2** = payload terenkripsi (bookmark, password, history, tab
  terbuka, pengaturan, reading list).
- **KV** = metadata versi/waktu/perangkat untuk deteksi konflik.
- **Enkripsi ujung-ke-ujung** di aplikasi: passphrase pengguna →
  PBKDF2-HMAC-SHA256 (210k) + AES-GCM. Cloudflare hanya menyimpan
  ciphertext, tidak bisa membaca isi.
- **Autentikasi**: token per perangkat (`X-Sync-Token`), bisa
  dicabut dengan menghapusnya dari secret `SYNC_TOKENS`.
- **Konflik**: last-write-wins per koleksi (versi + timestamp).

## Protokol

```
PUT /v1/collections/{name}   header X-Sync-Token, X-Sync-Device
GET /v1/collections/{name}
GET /v1/meta
```
Koleksi: `bookmarks`, `passwords`, `history`, `tabs`, `settings`,
`readingList`. Body PUT = envelope JSON
`{Version, UpdatedAtUnixMs, DeviceId, CiphertextBase64, SaltBase64}`.

## Deploy (akun Cloudflare kamu sendiri)

1. Buat akun Cloudflare, install wrangler: `npm i -g wrangler`,
   lalu `wrangler login`.
2. Buat bucket R2: `wrangler r2 bucket create mjr-sync`.
3. Buat KV: `wrangler kv namespace create SYNC_KV`, salin `id`
   hasilnya ke `wrangler.toml`.
4. Buat token acak per perangkat (mis. `openssl rand -hex 24`),
   simpan sebagai secret:
   `wrangler secret put SYNC_TOKENS` → isi `token1,token2`.
5. Deploy: `wrangler deploy`. Catat URL Worker-nya.
6. Di MJR Browser: menu titik tiga → MJR Sync → isi endpoint URL
   Worker + token perangkat ini + passphrase sync (passphrase
   sama di semua perangkat; jangan sampai lupa — server tidak
   bisa memulihkannya).

Tes lokal tanpa deploy: `wrangler dev` lalu arahkan endpoint
aplikasi ke `http://127.0.0.1:8787`.
