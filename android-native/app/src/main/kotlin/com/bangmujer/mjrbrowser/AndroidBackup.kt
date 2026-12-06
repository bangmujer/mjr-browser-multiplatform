package com.bangmujer.mjrbrowser

import android.content.Context
import org.json.JSONArray
import org.json.JSONObject
import java.io.File
import java.text.SimpleDateFormat
import java.util.Date
import java.util.Locale
import java.util.TimeZone

/** Tab untuk mjr-browser-tabs.json (bukan tab incognito / halaman awal). */
data class BackupTab(val id: String, val title: String, val url: String, val groupId: String?)

data class RestoreApplySummary(
    var jsonRestored: Int = 0,
    var downloadsRestored: Int = 0,
    var loginsRestored: Int = 0,
    var secretsRestored: Int = 0,
    var hadVault: Boolean = false,
    val restoredTabs: MutableList<BackupTab> = mutableListOf()
)

/**
 * Kolektor + penerap backup untuk Android.
 * Nama di dalam tar sama dengan desktop/iOS; pemetaan ke penyimpanan lokal:
 * mjr-browser-settings.json → SharedPreferences "mjr_settings" (lewat
 * MjrSettings.toJson/applyJson; rahasia dibersihkan, masuk vault),
 * mjr-ai-chats.json → filesDir/mjr_ai_sessions.json, sisanya verbatim ke
 * filesDir. Unduhan yang belum selesai (.part) dan antrean unduhan TIDAK
 * ikut di-backup.
 */
object AndroidBackup {
    /** Nama layanan debrid kanonis di vault (sama dengan C# DebridService.ToString()). */
    fun debridVaultName(service: DebridService): String = when (service) {
        DebridService.REAL_DEBRID -> "RealDebrid"
        DebridService.ALL_DEBRID -> "AllDebrid"
        DebridService.PREMIUMIZE -> "Premiumize"
        DebridService.TORBOX -> "TorBox"
        DebridService.MEGA_DEBRID -> "MegaDebrid"
    }

    fun debridFromVaultName(name: String): DebridService? = when (name) {
        "RealDebrid" -> DebridService.REAL_DEBRID
        "AllDebrid" -> DebridService.ALL_DEBRID
        "Premiumize" -> DebridService.PREMIUMIZE
        "TorBox" -> DebridService.TORBOX
        "MegaDebrid" -> DebridService.MEGA_DEBRID
        // Nama enum Kotlin lama / mentah.
        "REAL_DEBRID" -> DebridService.REAL_DEBRID
        "ALL_DEBRID" -> DebridService.ALL_DEBRID
        "PREMIUMIZE" -> DebridService.PREMIUMIZE
        "TORBOX" -> DebridService.TORBOX
        "MEGA_DEBRID" -> DebridService.MEGA_DEBRID
        else -> null
    }

    fun collect(
        context: Context,
        tabs: List<BackupTab>,
        downloadDir: File,
        includeFiles: Boolean,
        passphrase: String,
        appVersion: String
    ): BackupInput {
        val settings = MjrSettings(context)
        val vaultPasswords = mutableListOf<VaultLogin>()
        for (e in PasswordStore.load()) {
            if (e.password.isNotEmpty()) vaultPasswords.add(VaultLogin(e.id, e.password))
        }
        val debrid = mutableMapOf<String, String>()
        for (service in DebridService.values()) {
            val key = settings.debridKey(service)
            if (!key.isNullOrEmpty()) debrid[debridVaultName(service)] = key
        }
        val apiSecrets = mutableListOf<VaultApiSecret>()
        val apiStore = ApiTesterStore(context.filesDir)
        for (req in apiStore.load()) {
            val pw = SecretStore.get("api-request-${req.id}-password")
            val token = SecretStore.get("api-request-${req.id}-token")
            val key = SecretStore.get("api-request-${req.id}-key")
            if (pw.isNullOrEmpty() && token.isNullOrEmpty() && key.isNullOrEmpty()) continue
            apiSecrets.add(VaultApiSecret(req.id, pw, token, key))
        }
        val vault = VaultPayload(
            vaultPasswords,
            debrid,
            settings.teraboxNdus?.ifEmpty { null },
            SecretStore.get("mjr_ai_key")?.ifEmpty { null },
            apiSecrets
        )

        // mjr-browser-settings.json: settings yang SAMA, tapi rahasia
        // dibersihkan — rahasia pindah ke vault, bukan ke file JSON.
        val settingsJson = settings.toJson()
        settingsJson.remove("teraboxNdus")
        settingsJson.put("debridKeys", JSONObject())

        val state = JSONObject()
            .put("appVersion", appVersion)
            .put("exportedAt", SimpleDateFormat("yyyy-MM-dd'T'HH:mm:ss.SSS'Z'", Locale.US).apply {
                timeZone = TimeZone.getTimeZone("UTC")
            }.format(Date()))
            .put("platform", "android")

        val jsonFiles = mutableMapOf<String, ByteArray>()
        jsonFiles["mjr-state.json"] = state.toString().toByteArray(Charsets.UTF_8)
        jsonFiles["mjr-browser-settings.json"] = settingsJson.toString().toByteArray(Charsets.UTF_8)
        val tabsJson = JSONArray()
        for (t in tabs) {
            val o = JSONObject().put("id", t.id).put("title", t.title).put("url", t.url)
            if (t.groupId != null) o.put("groupId", t.groupId)
            tabsJson.put(o)
        }
        jsonFiles["mjr-browser-tabs.json"] = tabsJson.toString().toByteArray(Charsets.UTF_8)
        val loginsJson = JSONArray()
        for (e in PasswordStore.load()) {
            loginsJson.put(JSONObject().put("id", e.id).put("site", e.site).put("username", e.username))
        }
        jsonFiles["mjr-logins.json"] = loginsJson.toString().toByteArray(Charsets.UTF_8)
        addFileIfExists(jsonFiles, "mjr-browser-history.json", File(context.filesDir, "mjr-browser-history.json"), File(context.filesDir, "mdm-browser-history.json"))
        addFileIfExists(jsonFiles, "mjr-reading-list.json", File(context.filesDir, "mjr-reading-list.json"), File(context.filesDir, "mdm-reading-list.json"))
        addFileIfExists(jsonFiles, "mjr-ai-chats.json", File(context.filesDir, "mjr_ai_sessions.json"), File(context.filesDir, "mdm_ai_sessions.json"))
        addFileIfExists(jsonFiles, "mjr-api-requests.json", File(context.filesDir, "mjr-api-requests.json"), File(context.filesDir, "mdm-api-requests.json"))
        addFileIfExists(jsonFiles, "mjr-intercept-rules.json", File(context.filesDir, "mjr-intercept-rules.json"), File(context.filesDir, "mdm-intercept-rules.json"))

        val downloads = mutableListOf<Pair<String, File>>()
        if (includeFiles && downloadDir.isDirectory) {
            downloadDir.walkTopDown().forEach { file ->
                if (!file.isFile) return@forEach
                if (file.extension.equals("part", ignoreCase = true)) return@forEach
                downloads.add(file.relativeTo(downloadDir).path to file)
            }
        }
        return BackupInput(appVersion, "android", includeFiles, passphrase, jsonFiles, downloads, vault)
    }

    private fun addFileIfExists(
        jsonFiles: MutableMap<String, ByteArray>,
        name: String,
        file: File,
        legacyFile: File? = null
    ) {
        if (file.isFile) {
            jsonFiles[name] = file.readBytes()
            return
        }
        // Data lama v0.8.0 (nama mdm-*) — dibaca bila nama baru belum ada.
        if (legacyFile != null && legacyFile.isFile) jsonFiles[name] = legacyFile.readBytes()
    }

    /** Terapkan hasil restore ke filesDir + SharedPreferences + SecretStore. */
    fun apply(context: Context, data: RestoreData, downloadDir: File): RestoreApplySummary {
        val summary = RestoreApplySummary(hadVault = data.manifest.hasVault)
        val settings = MjrSettings(context)
        for ((name, bytes) in data.jsonFiles) {
            when (name) {
                "mjr-state.json" -> {
                    // Info saja, tidak diterapkan.
                }
                "mjr-browser-settings.json" -> {
                    try {
                        settings.applyJson(JSONObject(String(bytes, Charsets.UTF_8)))
                        summary.jsonRestored++
                    } catch (e: Exception) {
                    }
                }
                "mjr-browser-history.json",
                "mjr-reading-list.json",
                "mjr-ai-chats.json",
                "mjr-api-requests.json",
                "mjr-intercept-rules.json" -> {
                    val destName = if (name == "mjr-ai-chats.json") "mjr_ai_sessions.json" else name
                    try {
                        File(context.filesDir, destName).writeBytes(bytes)
                        summary.jsonRestored++
                    } catch (e: Exception) {
                    }
                }
                "mjr-browser-tabs.json" -> {
                    try {
                        val arr = JSONArray(String(bytes, Charsets.UTF_8))
                        for (i in 0 until arr.length()) {
                            val o = arr.getJSONObject(i)
                            val url = o.optString("url")
                            if (url.isEmpty()) continue
                            summary.restoredTabs.add(
                                BackupTab(
                                    o.optString("id"),
                                    o.optString("title"),
                                    url,
                                    o.optString("groupId").ifEmpty { null }
                                )
                            )
                        }
                        summary.jsonRestored++
                    } catch (e: Exception) {
                    }
                }
                "mjr-logins.json" -> {
                    applyLogins(bytes, data.vault, summary)
                    summary.jsonRestored++
                }
            }
        }
        val vault = data.vault
        if (vault != null) {
            if (!vault.teraboxNdus.isNullOrEmpty()) {
                settings.teraboxNdus = vault.teraboxNdus
                summary.secretsRestored++
            }
            for ((k, v) in vault.debrid) {
                debridFromVaultName(k)?.let {
                    settings.setDebridKey(it, v)
                    summary.secretsRestored++
                }
            }
            if (!vault.aiKey.isNullOrEmpty()) {
                SecretStore.set("mjr_ai_key", vault.aiKey)
                summary.secretsRestored++
            }
            for (s in vault.apiSecrets) {
                if (!s.password.isNullOrEmpty()) SecretStore.set("api-request-${s.requestId}-password", s.password)
                if (!s.token.isNullOrEmpty()) SecretStore.set("api-request-${s.requestId}-token", s.token)
                if (!s.key.isNullOrEmpty()) SecretStore.set("api-request-${s.requestId}-key", s.key)
                summary.secretsRestored++
            }
        }
        val extractedDownloads = File(data.stagingDir, "extracted/Downloads")
        for (relative in data.downloadNames) {
            val src = File(extractedDownloads, relative.replace('/', File.separatorChar))
            if (!src.isFile) continue
            val dest = File(downloadDir, relative.replace('/', File.separatorChar))
            try {
                dest.parentFile?.mkdirs()
                src.copyTo(dest, overwrite = true)
                summary.downloadsRestored++
            } catch (e: Exception) {
            }
        }
        return summary
    }

    private fun applyLogins(bytes: ByteArray, vault: VaultPayload?, summary: RestoreApplySummary) {
        try {
            val arr = JSONArray(String(bytes, Charsets.UTF_8))
            val passwords = vault?.passwords?.associate { it.id to it.value } ?: emptyMap()
            val current = PasswordStore.load().associateBy { it.id }.toMutableMap()
            for (i in 0 until arr.length()) {
                val o = arr.getJSONObject(i)
                val id = o.optString("id")
                if (id.isEmpty()) continue
                current[id] = PasswordEntry(
                    id,
                    o.optString("site"),
                    o.optString("username"),
                    passwords[id] ?: current[id]?.password ?: ""
                )
                summary.loginsRestored++
            }
            for ((id, pw) in passwords) {
                if (current.containsKey(id)) continue
                current[id] = PasswordEntry(id, "", "", pw)
                summary.loginsRestored++
            }
            PasswordStore.save(current.values.toList())
        } catch (e: Exception) {
        }
    }
}
