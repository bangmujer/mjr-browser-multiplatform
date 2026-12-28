package com.bangmujer.mjrbrowser

import org.json.JSONArray
import org.json.JSONObject

/** Port iOS v1.3.51. Profil terpisah dari proxy aktif; tidak berisi kredensial. */
data class ProxyProfile(val host: String, val port: Int, val type: String) {
    val label: String get() = MjrProxy.proxyRuleUrl(host, port, type == "SOCKS5")
    fun matches(settings: ProxySettings): Boolean =
        settings.enabled && create(settings.host, settings.port, settings.type) == this

    companion object {
        fun create(host: String, port: Int, type: String): ProxyProfile? {
            val h = host.trim()
            // Host saja, tanpa skema, path, userinfo, atau whitespace.
            if (h.isEmpty() || h.any { it.isWhitespace() || it in "/@?#\\\\" } ||
                !MjrProxy.isValidPort(port)) return null
            val normalizedType = when (type.trim().uppercase()) {
                "HTTP" -> "HTTP"
                "SOCKS", "SOCKS5" -> "SOCKS5"
                else -> return null
            }
            val uri = runCatching { java.net.URI(MjrProxy.proxyRuleUrl(h, port, false)) }.getOrNull()
            if (uri?.host == null || uri.port != port) return null
            return ProxyProfile(h.lowercase(), port, normalizedType)
        }

        fun decode(raw: String): List<ProxyProfile> {
            val array = runCatching { JSONArray(raw) }.getOrElse { return emptyList() }
            return (0 until array.length()).mapNotNull { i ->
                val item = array.optJSONObject(i) ?: return@mapNotNull null
                create(item.optString("host"), item.optInt("port"), item.optString("type"))
            }.distinct()
        }

        fun encode(profiles: List<ProxyProfile>): String = JSONArray().apply {
            profiles.distinct().forEach { profile ->
                put(JSONObject().put("host", profile.host).put("port", profile.port).put("type", profile.type))
            }
        }.toString()
    }
}
