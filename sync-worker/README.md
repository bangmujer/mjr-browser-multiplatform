# MJR Sync Worker

Endpoint produksi: https://mjr-sync.bangmujer20.workers.dev
Ter-deploy 2026-12-15 WIT ke akun Cloudflare Ruslim (subdomain bangmujer20).
KV: mjr-sync-meta (metadata+token hash), mjr-sync-data (payload ciphertext).
R2 belum aktif di akun, payload memakai KV (maks 25 MiB per koleksi).

API: GET /health; POST /pair {deviceName}; GET /meta;
GET/PUT /sync/:collection (bookmarks|passwords|history|tabs|settings|reading-list,
PUT header X-MJR-Base-Version, 409 bila konflik); DELETE /device/:id.
Semua selain /health dan /pair butuh Authorization: Bearer <token perangkat>.
Payload WAJIB dienkripsi ujung-ke-ujung di aplikasi (passphrase pengguna);
Worker hanya menyimpan ciphertext.
