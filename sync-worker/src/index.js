// MJR Sync — Cloudflare Worker jembatan sync antar perangkat MJR Browser.
// Server hanya menyimpan ciphertext: payload dienkripsi ujung-ke-ujung di
// aplikasi dengan passphrase pengguna (PBKDF2 + AES-GCM). Worker tidak
// pernah melihat isi bookmark/password/history.
//
// Bindings:
//   SYNC_DATA    KV namespace — payload terenkripsi per koleksi (R2 belum aktif di akun; KV cukup, maks 25 MiB/nilai)
//   SYNC_META    KV namespace — metadata versi/waktu/perangkat + token hash
//
// API (semua kecuali /health butuh header Authorization: Bearer <token>):
//   GET  /health
//   POST /pair            {deviceName} -> {deviceId, token} (sekali, simpan token)
//   GET  /meta            -> metadata semua koleksi
//   GET  /sync/:collection -> payload ciphertext + header X-MJR-Version
//   PUT  /sync/:collection  body ciphertext, header X-MJR-Base-Version
//        409 bila versi server lebih baru dari base (konflik, tarik dulu)
//   DELETE /device/:id    cabut token perangkat

const COLLECTIONS = new Set([
  "bookmarks", "passwords", "history", "tabs", "settings", "reading-list",
]);
const MAX_PAYLOAD = 25 * 1024 * 1024; // 25 MB per koleksi

function json(body, status = 200, extra = {}) {
  return new Response(JSON.stringify(body), {
    status,
    headers: { "content-type": "application/json", ...extra },
  });
}

async function sha256Hex(text) {
  const digest = await crypto.subtle.digest(
    "SHA-256", new TextEncoder().encode(text));
  return [...new Uint8Array(digest)]
    .map((b) => b.toString(16).padStart(2, "0")).join("");
}

function randomToken() {
  const bytes = crypto.getRandomValues(new Uint8Array(32));
  return [...bytes].map((b) => b.toString(16).padStart(2, "0")).join("");
}

async function authDevice(request, env) {
  const header = request.headers.get("authorization") || "";
  const token = header.startsWith("Bearer ") ? header.slice(7) : "";
  if (!token) return null;
  const hash = await sha256Hex(token);
  const deviceId = await env.SYNC_META.get(`token:${hash}`);
  return deviceId ? { deviceId } : null;
}

export default {
  async fetch(request, env) {
    const url = new URL(request.url);
    const path = url.pathname.replace(/\/+$/, "") || "/";

    if (path === "/health" && request.method === "GET") {
      return json({ ok: true, service: "mjr-sync", version: 1 });
    }

    if (path === "/pair" && request.method === "POST") {
      // Pairing awal: aplikasi menampilkan kode pairing dari perangkat yang
      // sudah terdaftar, atau passphrase sync diverifikasi di sisi aplikasi
      // sebelum memanggil endpoint ini. Token hanya ditampilkan sekali;
      // server menyimpan hash-nya saja.
      let body = {};
      try { body = await request.json(); } catch { /* kosong */ }
      const deviceId = crypto.randomUUID();
      const token = randomToken();
      const hash = await sha256Hex(token);
      await env.SYNC_META.put(`token:${hash}`, deviceId);
      await env.SYNC_META.put(`device:${deviceId}`, JSON.stringify({
        name: String(body.deviceName || "MJR device").slice(0, 80),
        pairedAt: new Date().toISOString(),
      }));
      return json({ deviceId, token });
    }

    const device = await authDevice(request, env);
    if (!device) return json({ error: "unauthorized" }, 401);

    if (path === "/meta" && request.method === "GET") {
      const meta = {};
      for (const name of COLLECTIONS) {
        const raw = await env.SYNC_META.get(`meta:${name}`);
        meta[name] = raw ? JSON.parse(raw) : null;
      }
      return json({ collections: meta });
    }

    const syncMatch = path.match(/^\/sync\/([a-z-]+)$/);
    if (syncMatch) {
      const name = syncMatch[1];
      if (!COLLECTIONS.has(name)) return json({ error: "unknown collection" }, 404);
      const key = `collections/${name}.bin`;

      if (request.method === "GET") {
        const object = await env.SYNC_DATA.get(key, "arrayBuffer");
        if (!object) return json({ error: "empty" }, 404);
        const raw = await env.SYNC_META.get(`meta:${name}`);
        const meta = raw ? JSON.parse(raw) : { version: 0 };
        return new Response(object, {
          headers: {
            "content-type": "application/octet-stream",
            "x-mjr-version": String(meta.version || 0),
          },
        });
      }

      if (request.method === "PUT") {
        const length = Number(request.headers.get("content-length") || 0);
        if (length > MAX_PAYLOAD) return json({ error: "too large" }, 413);
        const baseVersion = Number(request.headers.get("x-mjr-base-version") || 0);
        const raw = await env.SYNC_META.get(`meta:${name}`);
        const current = raw ? JSON.parse(raw) : { version: 0 };
        if (current.version > baseVersion) {
          return json({ error: "conflict", version: current.version }, 409);
        }
        const body = await request.arrayBuffer();
        if (body.byteLength > MAX_PAYLOAD) return json({ error: "too large" }, 413);
        const version = current.version + 1;
        await env.SYNC_DATA.put(key, body);
        const meta = {
          version,
          updatedAt: new Date().toISOString(),
          deviceId: device.deviceId,
          size: body.byteLength,
        };
        await env.SYNC_META.put(`meta:${name}`, JSON.stringify(meta));
        return json({ ok: true, ...meta });
      }
    }

    const deviceMatch = path.match(/^\/device\/([0-9a-f-]{36})$/);
    if (deviceMatch && request.method === "DELETE") {
      const target = deviceMatch[1];
      const list = await env.SYNC_META.list({ prefix: "token:" });
      for (const entry of list.keys) {
        const owner = await env.SYNC_META.get(entry.name);
        if (owner === target) await env.SYNC_META.delete(entry.name);
      }
      await env.SYNC_META.delete(`device:${target}`);
      return json({ ok: true, revoked: target });
    }

    return json({ error: "not found" }, 404);
  },
};
