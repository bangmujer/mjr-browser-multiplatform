package com.bangmujer.mjrbrowser

import android.content.Context
import org.json.JSONArray
import org.json.JSONObject

/**
 * Rekaman satu tab untuk file persistensi (Batch C, port iOS
 * SavedBrowserTab): id + judul + URL + grup + terakhir dipakai.
 * [isIncognito] hanya dipakai sebagai pengaman di [TabStore.serialize]:
 * tab incognito TIDAK PERNAH ditulis ke disk — nilainya selalu dibuang
 * sebelum serialisasi, jadi URL/judul incognito tidak pernah keluar
 * dari memori sesi.
 */
data class SavedTabRecord(
    val id: String,
    val title: String,
    val url: String,
    val groupId: String?,
    val lastUsedAt: Long,
    val isIncognito: Boolean = false
)

/** Sesi tab tersimpan: daftar tab + id tab yang sedang aktif. */
data class SavedTabSession(
    val tabs: List<SavedTabRecord>,
    val activeTabId: String?
)

/**
 * Persistensi tab browser Android (Batch C, port iOS saveTabs/loadSavedTabs).
 *
 * Format berversi di `mjr-browser-tabs.json` (filesDir, pola yang sama
 * seperti BrowserHistoryStore):
 * `{"version":1,"activeTabId":"...","tabs":[{"id","title","url","groupId","lastUsedAt"}]}`
 *
 * Yang disimpan HANYA id/judul/URL/grup/waktu — TIDAK PERNAH bundle
 * WebView `saveState` (Bundle itu state runtime, bukan format disk yang
 * aman; memuat ulang URL segar saat restore adalah pendekatan jujur
 * yang sama seperti iOS: tab dipulihkan lalu reload segar, riwayat
 * back/forward tidak dipulihkan). Tab halaman awal (URL kosong) dan
 * tab incognito tidak disimpan. File rusak / versi tak dikenal =
 * default aman (daftar kosong), bukan crash; field yang hilang
 * dibaca dengan opt* sehingga file lama tetap terbaca.
 */
object TabStore {
    const val VERSION = 1
    const val FILE = "mjr-browser-tabs.json"
    private const val LEGACY_FILE = "mdm-browser-tabs.json"

    /** Batas tab tidak aktif (port iOS: 21 hari tidak dipakai). */
    const val INACTIVE_AFTER_MS: Long = 21L * 24L * 60L * 60L * 1000L

    /** Benar bila tab bukan tab aktif dan sudah lewat batas tidak aktif. */
    fun isInactive(lastUsedAt: Long, isActive: Boolean, now: Long = System.currentTimeMillis()): Boolean =
        !isActive && now - lastUsedAt > INACTIVE_AFTER_MS

    /** Hari penuh sejak [lastUsedAt] (untuk label "Terakhir dibuka …"). */
    fun daysAgo(lastUsedAt: Long, now: Long = System.currentTimeMillis()): Long =
        ((now - lastUsedAt) / (24L * 60L * 60L * 1000L)).coerceAtLeast(0L)

    /**
     * Serialisasi sesi. Pengaman ganda: tab incognito dan tab tanpa URL
     * dibuang di sini, apa pun yang dikirim pemanggil.
     */
    fun serialize(records: List<SavedTabRecord>, activeTabId: String?): String {
        val arr = JSONArray()
        for (r in records) {
            if (r.isIncognito) continue
            if (r.url.isBlank()) continue
            arr.put(JSONObject().apply {
                put("id", r.id)
                put("title", r.title)
                put("url", r.url)
                if (r.groupId != null) put("groupId", r.groupId) else put("groupId", JSONObject.NULL)
                put("lastUsedAt", r.lastUsedAt)
            })
        }
        return JSONObject().apply {
            put("version", VERSION)
            if (activeTabId != null) put("activeTabId", activeTabId) else put("activeTabId", JSONObject.NULL)
            put("tabs", arr)
        }.toString()
    }

    /** Parse teks file. Menerima objek berversi maupun array polos (legacy). */
    fun parse(text: String): SavedTabSession {
        return try {
            val trimmed = text.trim()
            if (trimmed.isEmpty()) return SavedTabSession(emptyList(), null)
            if (trimmed.startsWith("[")) {
                return SavedTabSession(parseArray(JSONArray(trimmed)), null)
            }
            val obj = JSONObject(trimmed)
            val arr = obj.optJSONArray("tabs") ?: return SavedTabSession(emptyList(), null)
            val active = obj.optString("activeTabId").takeIf { it.isNotBlank() }
            SavedTabSession(parseArray(arr), active)
        } catch (_: Exception) {
            SavedTabSession(emptyList(), null)
        }
    }

    private fun parseArray(arr: JSONArray): List<SavedTabRecord> {
        val out = mutableListOf<SavedTabRecord>()
        for (i in 0 until arr.length()) {
            val o = arr.optJSONObject(i) ?: continue
            val url = o.optString("url", "")
            if (url.isBlank()) continue
            out.add(
                SavedTabRecord(
                    id = o.optString("id", "").ifBlank { java.util.UUID.randomUUID().toString() },
                    title = o.optString("title", url),
                    url = url,
                    groupId = o.optString("groupId").takeIf { it.isNotBlank() },
                    lastUsedAt = o.optLong("lastUsedAt", 0L).takeIf { it > 0L }
                        ?: System.currentTimeMillis(),
                    isIncognito = false
                )
            )
        }
        return out
    }

    /** Migrasi sekali jalan: file lama v0.8.0 `mdm-browser-tabs.json` → nama baru. */
    private fun migrateLegacyFile(context: Context) {
        val legacy = java.io.File(context.filesDir, LEGACY_FILE)
        val target = java.io.File(context.filesDir, FILE)
        if (!target.exists() && legacy.exists()) {
            try { legacy.renameTo(target) } catch (_: Exception) { }
        }
    }

    fun load(context: Context): SavedTabSession {
        migrateLegacyFile(context)
        val f = java.io.File(context.filesDir, FILE)
        if (!f.exists()) return SavedTabSession(emptyList(), null)
        return try { parse(f.readText()) } catch (_: Exception) { SavedTabSession(emptyList(), null) }
    }

    fun save(context: Context, records: List<SavedTabRecord>, activeTabId: String?) {
        try {
            java.io.File(context.filesDir, FILE).writeText(serialize(records, activeTabId))
        } catch (_: Exception) {
            // Gagal tulis = tab tetap di memori; sesi berikutnya mulai segar.
        }
    }
}
