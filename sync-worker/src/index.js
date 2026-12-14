// MJR Sync Worker (Cloudflare) — jembatan sync antar perangkat MJR.
// Payload terenkripsi ujung-ke-ujung di aplikasi (PBKDF2+AES-GCM);
// Worker hanya menyimpan ciphertext di R2 + metadata di KV.
// Auth: header X-Sync-Token harus cocok dengan secret SYNC_TOKENS
// (daftar token per perangkat dipisah koma; cabut = hapus dari secret).
const COLLECTIONS = ["bookmarks","passwords","history","tabs","settings","readingList"];

export default {
  async fetch(req, env) {
    const url = new URL(req.url);
    const token = req.headers.get("X-Sync-Token") || "";
    const allowed = (env.SYNC_TOKENS || "").split(",").map(s => s.trim()).filter(Boolean);
    if (!allowed.includes(token)) return json({ error: "unauthorized" }, 401);

    const m = url.pathname.match(/^\/v1\/collections\/([A-Za-z]+)$/);
    if (m && COLLECTIONS.includes(m[1])) {
      const name = m[1];
      if (req.method === "PUT") {
        const body = await req.text();
        let envObj;
        try { envObj = JSON.parse(body); } catch { return json({ error: "bad json" }, 400); }
        if (typeof envObj.CiphertextBase64 !== "string") return json({ error: "bad envelope" }, 400);
        await env.SYNC_R2.put(name + ".json", body);
        await env.SYNC_KV.put("meta:" + name, JSON.stringify({
          version: envObj.Version ?? 0,
          updatedAt: envObj.UpdatedAtUnixMs ?? Date.now(),
          deviceId: envObj.DeviceId ?? "",
        }));
        return json({ ok: true, collection: name });
      }
      if (req.method === "GET") {
        const obj = await env.SYNC_R2.get(name + ".json");
        if (!obj) return json({ error: "not found" }, 404);
        return new Response(await obj.text(), { headers: { "content-type": "application/json" } });
      }
    }
    if (url.pathname === "/v1/meta" && req.method === "GET") {
      const out = {};
      for (const name of COLLECTIONS) {
        const v = await env.SYNC_KV.get("meta:" + name);
        if (v) out[name] = JSON.parse(v);
      }
      return json(out);
    }
    return json({ error: "not found" }, 404);
  },
};

function json(obj, status = 200) {
  return new Response(JSON.stringify(obj), {
    status, headers: { "content-type": "application/json" },
  });
}
