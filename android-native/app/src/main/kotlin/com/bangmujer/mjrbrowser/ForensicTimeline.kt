package com.bangmujer.mjrbrowser

/**
 * Forensik dalam (ronde 2, item F6d) — logika murni, tanpa API Android.
 *
 * Yang SUDAH ADA sebelum ronde ini (jangan diduplikasi): perekam
 * fetch/XHR/WebSocket/crypto/EME/JWT/m3u8 (`forensic-recorder.js`),
 * aturan intercept + breakpoint + dialog jeda, diff rekaman
 * (ForensicDiff), laporan DRM, pindai rahasia, snapshot/diff storage,
 * ekspor HAR/cURL/JSON/HTML. Yang benar-benar BELUM ada dan ditambah
 * di sini:
 * 1. [ResourceTimingEntry.parseResourceTimings] — snapshot on-demand
 *    `performance.getEntriesByType('resource')`: satu-satunya cara
 *    melihat subresource yang TIDAK lewat fetch/XHR (gambar, <script>,
 *    <link>, font, navigasi) beserta durasi + ukuran transfernya.
 *    Perekam JS tidak pernah melihat request ini.
 * 2. [ForensicTimeline.summarize] — ringkasan dari event `net` yang
 *    sudah terekam: jumlah per kelas status, per host, 5 paling
 *    lambat, total waktu. Tanpa data baru, tanpa angka palsu.
 *
 * Batas jujur: Resource Timing dibatasi aturan timing-allow-origin —
 * untuk cross-origin tanpa header TAO, durasi dilaporkan 0 dan
 * transferSize 0 oleh browser sendiri; itu data browser, bukan
 * kegagalan parser. Snapshot diambil on-demand dari ForensicsFragment
 * (tombol), bukan direkam terus-menerus.
 */
data class ResourceTimingEntry(
    val name: String,
    val initiatorType: String,
    val durationMs: Double,
    val transferSize: Long,
    val startTimeMs: Double
) {
    companion object {
        /** Parse JSON array hasil performance.getEntriesByType('resource'). Rusak = kosong. */
        fun parseResourceTimings(json: String?): List<ResourceTimingEntry> {
            if (json.isNullOrBlank()) return emptyList()
            return try {
                val arr = org.json.JSONArray(json)
                val out = mutableListOf<ResourceTimingEntry>()
                for (i in 0 until arr.length()) {
                    val o = arr.optJSONObject(i) ?: continue
                    out.add(
                        ResourceTimingEntry(
                            name = o.optString("name", ""),
                            initiatorType = o.optString("initiatorType", ""),
                            durationMs = o.optDouble("duration", 0.0),
                            transferSize = o.optLong("transferSize", 0L),
                            startTimeMs = o.optDouble("startTime", 0.0)
                        )
                    )
                }
                out
            } catch (_: Exception) {
                emptyList()
            }
        }

        /** Skrip snapshot: maksimal 50 entri terakhir, field yang dibutuhkan saja. */
        const val SNAPSHOT_SCRIPT: String =
            "JSON.stringify(performance.getEntriesByType('resource').slice(-50).map(function(e){return {name:e.name,initiatorType:e.initiatorType,duration:e.duration,transferSize:e.transferSize||0,startTime:e.startTime};}))"
    }
}

data class ForensicTimelineSummary(
    val totalNetEvents: Int,
    /** Kelas status ("2xx"/"3xx"/"4xx"/"5xx"/"0") -> jumlah. */
    val byStatusClass: Map<String, Int>,
    /** host -> jumlah, terbanyak dulu. */
    val byHost: List<Pair<String, Int>>,
    /** 5 event net paling lambat: (url, ms). */
    val slowest: List<Pair<String, Long>>,
    val totalMs: Long
)

object ForensicTimeline {
    fun summarize(events: List<ForensicEvent>): ForensicTimelineSummary {
        val net = events.filter { it.kind == "net" }
        val byStatus = mutableMapOf<String, Int>()
        val hosts = mutableMapOf<String, Int>()
        var totalMs = 0L
        for (e in net) {
            val status = e.detail.optInt("status", 0)
            val cls = when {
                status == 0 -> "0"
                status in 200..299 -> "2xx"
                status in 300..399 -> "3xx"
                status in 400..499 -> "4xx"
                status in 500..599 -> "5xx"
                else -> "lain"
            }
            byStatus[cls] = (byStatus[cls] ?: 0) + 1
            val host = try { java.net.URI(e.url).host ?: "(relatif)" } catch (_: Exception) { "(relatif)" }
            hosts[host] = (hosts[host] ?: 0) + 1
            totalMs += e.detail.optLong("ms", 0)
        }
        val slowest = net
            .sortedByDescending { it.detail.optLong("ms", 0) }
            .take(5)
            .map { it.url to it.detail.optLong("ms", 0) }
        return ForensicTimelineSummary(
            totalNetEvents = net.size,
            byStatusClass = byStatus,
            byHost = hosts.entries.sortedByDescending { it.value }.map { it.key to it.value },
            slowest = slowest,
            totalMs = totalMs
        )
    }
}
