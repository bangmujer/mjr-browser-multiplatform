package com.bangmujer.mjrbrowser

import android.content.Context

/**
 * Pengaturan minimal (slice 3): cookie Terabox (ndus), instance Cobalt,
 * dan API key layanan debrid. Disimpan di SharedPreferences — API key
 * tidak pernah dikirim ke mana pun selain API layanan itu sendiri.
 * UI pengaturannya ada di tab Unduhan (tombol Pengaturan) sampai slice 5
 * membangun halaman Tools yang lengkap.
 */
class MjrSettings(context: Context) {
    private val prefs = context.getSharedPreferences("mjr_settings", Context.MODE_PRIVATE).also {
        migrateLegacySettings(context)
    }

    companion object {
        @Volatile
        private var legacyMigrated = false

        /**
         * Migrasi sekali jalan dari SharedPreferences v0.8.0
         * ("mdm_settings"): salin semua entri ke "mjr_settings" (kunci
         * yang sudah ada di file baru tidak ditimpa), lalu hapus file lama.
         */
        @Synchronized
        private fun migrateLegacySettings(context: Context) {
            if (legacyMigrated) return
            legacyMigrated = true
            try {
                val legacy = context.getSharedPreferences("mdm_settings", Context.MODE_PRIVATE)
                val all = legacy.all
                if (all.isEmpty()) {
                    try { context.deleteSharedPreferences("mdm_settings") } catch (_: Exception) { }
                    return
                }
                val target = context.getSharedPreferences("mjr_settings", Context.MODE_PRIVATE)
                val edit = target.edit()
                var moved = false
                for ((k, v) in all) {
                    if (target.contains(k)) continue
                    when (v) {
                        is String -> edit.putString(k, v)
                        is Boolean -> edit.putBoolean(k, v)
                        is Int -> edit.putInt(k, v)
                        is Long -> edit.putLong(k, v)
                        is Float -> edit.putFloat(k, v)
                        is Set<*> -> {
                            @Suppress("UNCHECKED_CAST")
                            edit.putStringSet(k, v as Set<String>)
                        }
                    }
                    moved = true
                }
                if (moved) edit.apply()
                try { context.deleteSharedPreferences("mdm_settings") } catch (_: Exception) { }
            } catch (_: Exception) { }
        }
    }

    var teraboxNdus: String?
        get() = prefs.getString("terabox_ndus", null)
        set(v) = prefs.edit().putString("terabox_ndus", v).apply()

    var cobaltInstance: String
        get() = prefs.getString("cobalt_instance", "api.cobalt.tools") ?: "api.cobalt.tools"
        set(v) = prefs.edit().putString("cobalt_instance", v).apply()

    fun debridKey(service: DebridService): String? =
        prefs.getString("debrid_${service.name}", null)

    fun setDebridKey(service: DebridService, key: String?) =
        prefs.edit().putString("debrid_${service.name}", key).apply()

    var connections: Int
        get() = prefs.getInt("connections", 32)
        set(v) = prefs.edit().putInt("connections", v).apply()

    var aiBaseUrl: String
        get() = prefs.getString("ai_base_url", "https://api.openai.com/v1") ?: "https://api.openai.com/v1"
        set(v) = prefs.edit().putString("ai_base_url", v).apply()

    var aiModel: String
        get() = prefs.getString("ai_model", "gpt-4o-mini") ?: "gpt-4o-mini"
        set(v) = prefs.edit().putString("ai_model", v).apply()

    /** Provider AI aktif (Batch A, port iOS AIProvider). Default "Custom"
     * supaya instalasi lama (base URL + model + kunci generik) jalan
     * persis seperti sebelumnya tanpa migrasi apa pun. */
    var aiProvider: String
        get() = prefs.getString("ai_provider", AiProvider.CUSTOM.displayName) ?: AiProvider.CUSTOM.displayName
        set(v) = prefs.edit().putString("ai_provider", v).apply()

    /** Model per provider, JSON {"Gemini": "...", ...}. Kunci yang tidak
     * ada memakai defaultModel provider itu; Custom memakai aiModel lama. */
    var aiModelsJson: String
        get() = prefs.getString("ai_models", "{}") ?: "{}"
        set(v) = prefs.edit().putString("ai_models", v).apply()

    fun aiModelFor(provider: AiProvider): String {
        if (provider == AiProvider.CUSTOM) return aiModel
        return try {
            org.json.JSONObject(aiModelsJson).optString(provider.displayName, "")
                .takeIf { it.isNotBlank() } ?: provider.defaultModel
        } catch (_: Exception) { provider.defaultModel }
    }

    fun setAiModelFor(provider: AiProvider, model: String) {
        if (provider == AiProvider.CUSTOM) { aiModel = model; return }
        try {
            val o = org.json.JSONObject(aiModelsJson)
            o.put(provider.displayName, model)
            aiModelsJson = o.toString()
        } catch (_: Exception) { }
    }

    /** Base URL efektif: tetap untuk Custom, tetap untuk provider bernama. */
    fun aiBaseUrlFor(provider: AiProvider): String =
        provider.fixedBaseUrl ?: aiBaseUrl

    fun isBuiltinEnabled(id: String): Boolean =
        prefs.getBoolean("builtin_$id", true)

    fun setBuiltinEnabled(id: String, enabled: Boolean) =
        prefs.edit().putBoolean("builtin_$id", enabled).apply()

    /** Jadwal unduhan (v0.6.0, port iOS): aktif + jam mulai/selesai "HH:mm" waktu lokal. */
    var schedulerEnabled: Boolean
        get() = prefs.getBoolean("scheduler_enabled", false)
        set(v) = prefs.edit().putBoolean("scheduler_enabled", v).apply()

    var schedulerStart: String
        get() = prefs.getString("scheduler_start", "22:00") ?: "22:00"
        set(v) = prefs.edit().putString("scheduler_start", v).apply()

    var schedulerEnd: String
        get() = prefs.getString("scheduler_end", "06:00") ?: "06:00"
        set(v) = prefs.edit().putString("scheduler_end", v).apply()

    /** Link clipboard yang sudah pernah ditawarkan (v0.6.0 — masing-masing sekali saja). */
    var clipboardOfferedLinks: Set<String>
        get() = prefs.getStringSet("clipboard_offered", emptySet()) ?: emptySet()
        set(v) = prefs.edit().putStringSet("clipboard_offered", v).apply()

    /** Bahasa target terjemah halaman (v0.6.0, port iOS; default Indonesia). */
    var translateTargetLang: String
        get() = prefs.getString("translate_target_lang", "id") ?: "id"
        set(v) = prefs.edit().putString("translate_target_lang", v).apply()

    /** Mode agen AI (v0.6.0, port iOS; default mati). */
    var aiAgentEnabled: Boolean
        get() = prefs.getBoolean("ai_agent_enabled", false)
        set(v) = prefs.edit().putBoolean("ai_agent_enabled", v).apply()

    /** Grup tab browser (v0.6.0, port iOS) — JSON tersimpan sebagai string. */
    var tabGroupsJson: String
        get() = prefs.getString("tab_groups", "[]") ?: "[]"
        set(v) = prefs.edit().putString("tab_groups", v).apply()

    /** Penugasan tabId → groupId (v0.6.0) — JSON tersimpan sebagai string. */
    var tabGroupAssignmentsJson: String
        get() = prefs.getString("tab_group_assignments", "{}") ?: "{}"
        set(v) = prefs.edit().putString("tab_group_assignments", v).apply()

    /** Pengaturan per situs (v0.6.0, port iOS): host → setting — JSON tersimpan sebagai string. */
    var siteSettingsJson: String
        get() = prefs.getString("site_settings", "{}") ?: "{}"
        set(v) = prefs.edit().putString("site_settings", v).apply()

    /** Mesin pencari halaman awal (v0.7.0, port iOS SearchEngine; default Google). */
    /** Gestur sentuh (v0.8.2, port iOS gestureEdgeSwipe): geser tepi back/forward + tarik refresh. */
    var gesturesEnabled: Boolean
        get() = prefs.getBoolean("gestures_enabled", true)
        set(v) = prefs.edit().putBoolean("gestures_enabled", v).apply()

    /** Geser pill alamat untuk pindah tab (Batch C, parity iOS; default nyala). */
    var pillSwipeEnabled: Boolean
        get() = prefs.getBoolean("pill_swipe_enabled", true)
        set(v) = prefs.edit().putBoolean("pill_swipe_enabled", v).apply()

    /**
     * HTTPS-Only (ronde 2 F6a, default MATI = perilaku lama): naikkan
     * navigasi frame utama http -> https, kecuali host lokal/LAN dan
     * pengecualian pengguna ([httpsOnlyExceptionsJson]).
     */
    var httpsOnlyEnabled: Boolean
        get() = prefs.getBoolean("https_only_enabled", false)
        set(v) = prefs.edit().putBoolean("https_only_enabled", v).apply()

    /** Pengecualian HTTPS-Only: JSON array host (cocok persis/subdomain). */
    var httpsOnlyExceptionsJson: String
        get() = prefs.getString("https_only_exceptions", "[]") ?: "[]"
        set(v) = prefs.edit().putString("https_only_exceptions", v).apply()

    /**
     * Perlindungan pelacakan Ketat (ronde 2 F6b, default MATI =
     * perilaku lama/Standar): blokir subresource pelacak lewat
     * shouldInterceptRequest + userscript tracking-protection.js +
     * tolak cookie pihak ketiga. Standar tidak mematikan Safe Browsing.
     */
    var trackingProtectionStrict: Boolean
        get() = prefs.getBoolean("tracking_protection_strict", false)
        set(v) = prefs.edit().putBoolean("tracking_protection_strict", v).apply()

    var searchEngine: String
        get() = prefs.getString("search_engine", "Google") ?: "Google"
        set(v) = prefs.edit().putString("search_engine", v).apply()

    /** Zoom per situs (v0.7.0, port iOS siteZoom): host → skala — JSON tersimpan sebagai string. */
    var siteZoomJson: String
        get() = prefs.getString("site_zoom", "{}") ?: "{}"
        set(v) = prefs.edit().putString("site_zoom", v).apply()

    /** Bookmark / favorit halaman awal (v0.7.0, port iOS) — JSON tersimpan sebagai string. */
    var bookmarksJson: String
        get() = prefs.getString("bookmarks", "[]") ?: "[]"
        set(v) = prefs.edit().putString("bookmarks", v).apply()

    /** Seksi halaman awal + visibilitasnya (v0.7.0, port iOS) — JSON tersimpan sebagai string. */
    var startPageSectionsJson: String
        get() = prefs.getString("start_page_sections", "[]") ?: "[]"
        set(v) = prefs.edit().putString("start_page_sections", v).apply()

    /**
     * Proxy + DNS kustom (v0.7.0 Batch C, port iOS Models.swift;
     * Batch B v0.8.4-batch-B: WebView kini memakai proxy ini lewat
     * ProxyController androidx.webkit bila WebView perangkat mendukung
     * PROXY_OVERRIDE — HTTP maupun SOCKS5; bila tidak didukung, browsing
     * tetap langsung dan itu dilaporkan di dialog Tools).
     * Dipakai juga klien HTTP internal (ApiTester, unduhan, AI,
     * Whisper) bila diaktifkan. DNS kustom hanya tersimpan.
     */
    var proxyEnabled: Boolean
        get() = prefs.getBoolean("proxy_enabled", false)
        set(v) = prefs.edit().putBoolean("proxy_enabled", v).apply()

    var proxyHost: String
        get() = prefs.getString("proxy_host", "") ?: ""
        set(v) = prefs.edit().putString("proxy_host", v).apply()

    var proxyPort: Int
        get() = prefs.getInt("proxy_port", 8080)
        set(v) = prefs.edit().putInt("proxy_port", v).apply()

    /** "HTTP" atau "SOCKS5". */
    var proxyType: String
        get() = prefs.getString("proxy_type", "HTTP") ?: "HTTP"
        set(v) = prefs.edit().putString("proxy_type", v).apply()

    var syncTheme: String
        get() = prefs.getString("sync_theme", "system") ?: "system"
        set(v) = prefs.edit().putString("sync_theme", v).apply()

    var proxyProfiles: List<ProxyProfile>
        get() = ProxyProfile.decode(prefs.getString("proxy_profiles", "[]") ?: "[]")
        set(value) = prefs.edit().putString("proxy_profiles", ProxyProfile.encode(value)).apply()

    fun activeProxy(): ProxySettings = ProxySettings(proxyEnabled, proxyHost, proxyPort, proxyType)

    /** Satu transaksi preferensi, supaya klien tidak membaca profil setengah tersimpan. */
    fun selectProxy(profile: ProxyProfile?, enabled: Boolean = profile != null) {
        val edit = prefs.edit().putBoolean("proxy_enabled", enabled && profile != null)
        if (profile != null) edit.putString("proxy_host", profile.host)
            .putInt("proxy_port", profile.port).putString("proxy_type", profile.type)
        edit.apply()
    }

    var customDns: String
        get() = prefs.getString("custom_dns", "") ?: ""
        set(v) = prefs.edit().putString("custom_dns", v).apply()

    /**
     * Ekspor semua pengaturan ke JSON (Batch E v0.7.0, backup).
     * Rahasia (ndus + kunci debrid) ikut di sini — pemanggil backup
     * WAJIB menghapusnya sebelum dimasukkan ke tar (masuk vault).
     */
    fun toJson(): org.json.JSONObject {
        val o = org.json.JSONObject()
        o.put("teraboxNdus", teraboxNdus)
        o.put("cobaltInstance", cobaltInstance)
        val debrid = org.json.JSONObject()
        for (service in DebridService.values()) {
            debridKey(service)?.let { debrid.put(service.name, it) }
        }
        o.put("debridKeys", debrid)
        o.put("connections", connections)
        o.put("aiBaseUrl", aiBaseUrl)
        o.put("aiModel", aiModel)
        o.put("aiProvider", aiProvider)
        o.put("aiModelsJson", aiModelsJson)
        val builtin = org.json.JSONObject()
        for (id in UserscriptManager.builtinIds) builtin.put(id, isBuiltinEnabled(id))
        o.put("builtinScripts", builtin)
        o.put("schedulerEnabled", schedulerEnabled)
        o.put("schedulerStart", schedulerStart)
        o.put("schedulerEnd", schedulerEnd)
        o.put("clipboardOfferedLinks", org.json.JSONArray(clipboardOfferedLinks.toList()))
        o.put("translateTargetLang", translateTargetLang)
        o.put("aiAgentEnabled", aiAgentEnabled)
        o.put("tabGroupsJson", tabGroupsJson)
        o.put("tabGroupAssignmentsJson", tabGroupAssignmentsJson)
        o.put("siteSettingsJson", siteSettingsJson)
        o.put("searchEngine", searchEngine)
        o.put("gesturesEnabled", gesturesEnabled)
        o.put("pillSwipeEnabled", pillSwipeEnabled)
        o.put("httpsOnlyEnabled", httpsOnlyEnabled)
        o.put("httpsOnlyExceptionsJson", httpsOnlyExceptionsJson)
        o.put("trackingProtectionStrict", trackingProtectionStrict)
        o.put("siteZoomJson", siteZoomJson)
        o.put("bookmarksJson", bookmarksJson)
        o.put("startPageSectionsJson", startPageSectionsJson)
        o.put("proxyEnabled", proxyEnabled)
        o.put("proxyHost", proxyHost)
        o.put("proxyPort", proxyPort)
        o.put("proxyType", proxyType)
        o.put("proxyProfiles", org.json.JSONArray(ProxyProfile.encode(proxyProfiles)))
        o.put("customDns", customDns)
        return o
    }

    /**
     * Terapkan JSON hasil backup. Hanya field yang ADA di JSON yang
     * diubah — settings backup tidak membawa rahasia (sudah dibersihkan),
     * jadi ndus/debrid yang sudah ada tidak ikut terhapus; rahasia
     * dipulihkan dari vault sesudah ini.
     */
    fun applyJson(o: org.json.JSONObject) {
        if (o.has("teraboxNdus") && !o.isNull("teraboxNdus")) teraboxNdus = o.optString("teraboxNdus")
        if (o.has("cobaltInstance")) cobaltInstance = o.optString("cobaltInstance")
        o.optJSONObject("debridKeys")?.let { d ->
            val keys = d.keys()
            while (keys.hasNext()) {
                val k = keys.next()
                try {
                    setDebridKey(DebridService.valueOf(k), d.optString(k))
                } catch (e: IllegalArgumentException) {
                }
            }
        }
        if (o.has("connections")) connections = o.optInt("connections")
        if (o.has("aiBaseUrl")) aiBaseUrl = o.optString("aiBaseUrl")
        if (o.has("aiModel")) aiModel = o.optString("aiModel")
        if (o.has("aiProvider")) aiProvider = o.optString("aiProvider")
        if (o.has("aiModelsJson")) aiModelsJson = o.optString("aiModelsJson")
        o.optJSONObject("builtinScripts")?.let { b ->
            val keys = b.keys()
            while (keys.hasNext()) {
                val k = keys.next()
                setBuiltinEnabled(k, b.optBoolean(k))
            }
        }
        if (o.has("schedulerEnabled")) schedulerEnabled = o.optBoolean("schedulerEnabled")
        if (o.has("schedulerStart")) schedulerStart = o.optString("schedulerStart")
        if (o.has("schedulerEnd")) schedulerEnd = o.optString("schedulerEnd")
        o.optJSONArray("clipboardOfferedLinks")?.let { arr ->
            val set = mutableSetOf<String>()
            for (i in 0 until arr.length()) set.add(arr.optString(i))
            clipboardOfferedLinks = set
        }
        if (o.has("translateTargetLang")) translateTargetLang = o.optString("translateTargetLang")
        if (o.has("aiAgentEnabled")) aiAgentEnabled = o.optBoolean("aiAgentEnabled")
        if (o.has("tabGroupsJson")) tabGroupsJson = o.optString("tabGroupsJson")
        if (o.has("tabGroupAssignmentsJson")) tabGroupAssignmentsJson = o.optString("tabGroupAssignmentsJson")
        if (o.has("siteSettingsJson")) siteSettingsJson = o.optString("siteSettingsJson")
        if (o.has("searchEngine")) searchEngine = o.optString("searchEngine")
        if (o.has("gesturesEnabled")) gesturesEnabled = o.optBoolean("gesturesEnabled", true)
        if (o.has("pillSwipeEnabled")) pillSwipeEnabled = o.optBoolean("pillSwipeEnabled", true)
        if (o.has("httpsOnlyEnabled")) httpsOnlyEnabled = o.optBoolean("httpsOnlyEnabled")
        if (o.has("httpsOnlyExceptionsJson")) httpsOnlyExceptionsJson = o.optString("httpsOnlyExceptionsJson")
        if (o.has("trackingProtectionStrict")) trackingProtectionStrict = o.optBoolean("trackingProtectionStrict")
        if (o.has("siteZoomJson")) siteZoomJson = o.optString("siteZoomJson")
        if (o.has("bookmarksJson")) bookmarksJson = o.optString("bookmarksJson")
        if (o.has("startPageSectionsJson")) startPageSectionsJson = o.optString("startPageSectionsJson")
        if (o.has("proxyEnabled")) proxyEnabled = o.optBoolean("proxyEnabled")
        if (o.has("proxyHost")) proxyHost = o.optString("proxyHost")
        if (o.has("proxyPort")) proxyPort = o.optInt("proxyPort")
        if (o.has("proxyType")) proxyType = o.optString("proxyType")
        if (o.has("proxyProfiles")) proxyProfiles = ProxyProfile.decode(o.optJSONArray("proxyProfiles")?.toString() ?: "[]")
        if (o.has("customDns")) customDns = o.optString("customDns")
    }
}
