package com.bangmujer.mjrbrowser

import android.content.Context
import org.json.JSONArray
import org.json.JSONObject
import java.net.URL
import java.net.URI
import java.security.SecureRandom
import javax.crypto.Cipher
import javax.crypto.spec.GCMParameterSpec
import javax.crypto.spec.SecretKeySpec
import java.util.UUID

/** Production Worker wire: salt16 + nonce12 + AES-GCM ciphertext/tag16. */
object SyncCrypto {
    private fun key(passphrase: String, salt: ByteArray): SecretKeySpec {
        // Explicit UTF-8 PBKDF2, matching Swift/.NET on API 24 as well.
        val mac = javax.crypto.Mac.getInstance("HmacSHA256")
        mac.init(SecretKeySpec(passphrase.toByteArray(Charsets.UTF_8), "HmacSHA256"))
        var u = mac.doFinal(salt + byteArrayOf(0, 0, 0, 1))
        val result = u.copyOf()
        repeat(209999) {
            u = mac.doFinal(u)
            for (i in result.indices) result[i] = (result[i].toInt() xor u[i].toInt()).toByte()
        }
        return SecretKeySpec(result, "AES")
    }
    fun encrypt(plain: ByteArray, passphrase: String): ByteArray {
        val salt = ByteArray(16).also(SecureRandom()::nextBytes)
        val nonce = ByteArray(12).also(SecureRandom()::nextBytes)
        val cipher = Cipher.getInstance("AES/GCM/NoPadding")
        cipher.init(Cipher.ENCRYPT_MODE, key(passphrase, salt), GCMParameterSpec(128, nonce))
        return salt + nonce + cipher.doFinal(plain)
    }
    fun decrypt(blob: ByteArray, passphrase: String): ByteArray {
        require(blob.size >= 44) { "Payload sync rusak." }
        val cipher = Cipher.getInstance("AES/GCM/NoPadding")
        cipher.init(Cipher.DECRYPT_MODE, key(passphrase, blob.copyOfRange(0, 16)), GCMParameterSpec(128, blob.copyOfRange(16, 28)))
        return cipher.doFinal(blob.copyOfRange(28, blob.size))
    }
}

object MjrSync {
    const val defaultEndpoint = "https://mjr-sync.bangmujer20.workers.dev"
    const val tokenKey = "mjr_sync_token"
    private val collections = listOf("bookmarks", "reading-list", "history")
    data class Item(val id: String, val title: String, val url: String, val date: Long = 0, val read: Boolean = false)
    private val appleEpoch = 978307200000L
    fun endpoint(raw: String): String {
        val value = raw.trim().trimEnd('/')
        val uri = URI(value)
        require(uri.scheme.equals("https", true) && uri.host != null && uri.userInfo == null && uri.query == null && uri.fragment == null) {
            "Endpoint sync harus HTTPS tanpa kredensial, query, atau fragment."
        }
        return value
    }
    private fun field(o: JSONObject, vararg keys: String) = keys.firstNotNullOfOrNull { key ->
        (o.opt(key) as? String)?.takeIf { it.isNotBlank() }
    } ?: ""
    private fun safeUrl(url: String): Boolean = runCatching {
        val u = URI(url); u.isAbsolute && u.host != null && u.scheme.lowercase() in listOf("http", "https")
    }.getOrDefault(false)
    fun parse(json: String): List<Item> {
        val array = JSONArray(json)
        return (0 until array.length()).mapNotNull { i ->
            val o = array.getJSONObject(i)
            val url = field(o, "Url", "url", "urlString")
            if (!safeUrl(url)) return@mapNotNull null
            val id = runCatching { UUID.fromString(field(o, "Id", "id")).toString() }.getOrElse { UUID.randomUUID().toString() }
            val date = when {
                o.opt("VisitedAtUnixMs") is Number -> o.optLong("VisitedAtUnixMs")
                o.opt("Date") is Number -> o.optLong("Date")
                o.opt("date") is Number -> appleEpoch + (o.optDouble("date") * 1000).toLong()
                o.opt("Date") is String -> runCatching { java.text.SimpleDateFormat("yyyy-MM-dd'T'HH:mm:ss", java.util.Locale.US).apply {
                    timeZone = java.util.TimeZone.getTimeZone("UTC")
                }.parse(o.optString("Date"))?.time ?: 0 }.getOrDefault(0)
                else -> 0L
            }
            Item(id, field(o, "Title", "title"), url, date, o.optBoolean("Read", o.optBoolean("read")))
        }
    }
    fun encode(collection: String, list: List<Item>): String = JSONArray().apply {
        list.forEach { i ->
            put(if (collection == "reading-list") JSONObject().put("id", i.id).put("title", i.title)
                .put("urlString", i.url).put("date", (i.date - appleEpoch) / 1000.0).put("read", i.read)
            else JSONObject().put("Id", i.id).put("Title", i.title).put("Url", i.url).apply {
                if (collection == "history") put("VisitedAtUnixMs", i.date)
            })
        }
    }.toString()
    fun merge(name: String, remote: List<Item>, local: List<Item>): List<Item> {
        val combined = remote + local
        return if (name == "history") combined.distinctBy { it.id }.sortedBy { it.date }.takeLast(500)
            else combined.distinctBy { it.url }
    }
    private fun local(ctx: Context, name: String): List<Item> = when (name) {
        "bookmarks" -> parse(MjrSettings(ctx).bookmarksJson)
        "reading-list" -> ReadingListStore.load(ctx).map { Item(it.id, it.title, it.url, it.date, it.read) }
        "history" -> BrowserHistoryStore.load(ctx).map { Item(it.id, it.title, it.url, it.date) }
        else -> error("Unknown collection")
    }
    private fun apply(ctx: Context, name: String, items: List<Item>) {
        when (name) {
            "bookmarks" -> MjrSettings(ctx).bookmarksJson = JSONArray().apply { items.forEach {
                put(JSONObject().put("id", it.id).put("title", it.title).put("url", it.url))
            } }.toString()
            "reading-list" -> ReadingListStore.save(ctx, items.map { ReadingListItem(it.id,it.title,it.url,it.date,it.read) })
            "history" -> BrowserHistoryStore.save(ctx, items.map { BrowserHistoryEntry(it.id,it.title,it.url,it.date) })
        }
    }
    private data class Response(val status: Int, val data: ByteArray, val version: Long)
    private class Client(val ctx: Context, val base: String, var token: String, val pass: String) {
        private fun req(method: String, path: String, body: ByteArray? = null, version: Long? = null, pair: Boolean = false): Response {
            val conn = MjrProxy.openConnection(URL(base + path), MjrProxy.resolve(MjrSettings(ctx).activeProxy()))
            try {
                conn.requestMethod = method; conn.connectTimeout = 20000; conn.readTimeout = 60000
                conn.instanceFollowRedirects = false
                if (!pair) conn.setRequestProperty("Authorization", "Bearer $token")
                if (body != null) {
                    conn.doOutput = true
                    conn.setRequestProperty("Content-Type", if (pair) "application/json" else "application/octet-stream")
                    if (version != null) conn.setRequestProperty("X-MJR-Base-Version", version.toString())
                    conn.outputStream.use { it.write(body) }
                }
                val code = conn.responseCode
                val data = if (code in 200..299) conn.inputStream.use { input ->
                    val out = java.io.ByteArrayOutputStream(); val buffer = ByteArray(8192)
                    while (true) {
                        val n = input.read(buffer); if (n == -1) break
                        require(out.size() + n <= 25 * 1024 * 1024) { "Payload sync terlalu besar." }
                        out.write(buffer, 0, n)
                    }; out.toByteArray()
                } else ByteArray(0)
                return Response(code, data, conn.getHeaderField("X-MJR-Version")?.toLongOrNull() ?: 0)
            } finally { conn.disconnect() }
        }
        fun pair() {
            val body = JSONObject().put("deviceName", "MJR Android " + android.os.Build.MODEL).toString().toByteArray()
            val r = req("POST", "/pair", body, pair = true)
            require(r.status == 200) { "Pairing gagal (HTTP ${r.status})." }
            token = JSONObject(String(r.data, Charsets.UTF_8)).getString("token")
            require(token.isNotBlank())
        }
        fun pull(name: String): Pair<List<Item>, Long> {
            val r = req("GET", "/sync/$name")
            if (r.status == 404) return emptyList<Item>() to 0L
            require(r.status == 200) { "Sync gagal (HTTP ${r.status})." }
            return parse(String(SyncCrypto.decrypt(r.data, pass), Charsets.UTF_8)) to r.version
        }
        fun pullSettings(): Pair<JSONObject, Long> {
            val r = req("GET", "/sync/settings")
            if (r.status == 404) return JSONObject() to 0L
            require(r.status == 200) { "Sync pengaturan gagal (HTTP ${r.status})." }
            return JSONObject(String(SyncCrypto.decrypt(r.data, pass), Charsets.UTF_8)) to r.version
        }
        fun push(name: String, json: String, version: Long): Long {
            val r = req("PUT", "/sync/$name", SyncCrypto.encrypt(json.toByteArray(Charsets.UTF_8), pass), version)
            require(r.status == 200) { if (r.status == 409) "Konflik sync $name — ulangi." else "Upload sync gagal (HTTP ${r.status})." }
            return if (r.version > 0) r.version else runCatching { JSONObject(String(r.data, Charsets.UTF_8)).optLong("version") }.getOrDefault(0)
        }
    }
    fun normalizeTheme(theme: String): String = when (theme) {
        "premiumDark", "premium-dark" -> "premiumDark"
        "premiumLight", "premium-light" -> "premiumLight"
        else -> "system"
    }
    fun applyTheme(context: Context) {
        val mode = when (MjrSettings(context).syncTheme) {
            "premiumDark" -> androidx.appcompat.app.AppCompatDelegate.MODE_NIGHT_YES
            "premiumLight" -> androidx.appcompat.app.AppCompatDelegate.MODE_NIGHT_NO
            else -> androidx.appcompat.app.AppCompatDelegate.MODE_NIGHT_FOLLOW_SYSTEM
        }
        androidx.appcompat.app.AppCompatDelegate.setDefaultNightMode(mode)
    }
    @Synchronized
    fun run(ctx: Context, endpoint: String, newToken: String, pass: String) {
        require(pass.length >= 8) { "Passphrase minimal 8 karakter." }
        val base = MjrSync.endpoint(endpoint)
        val prefs = ctx.getSharedPreferences("mjr_sync", Context.MODE_PRIVATE)
        val saved = if (prefs.getString("endpoint", defaultEndpoint) == base) SecretStore.get(tokenKey).orEmpty() else ""
        val client = Client(ctx, base, newToken.ifBlank { saved }, pass)
        require(SecretStore.encrypted) { "Penyimpanan token terenkripsi diperlukan." }
        if (client.token.isBlank()) client.pair()
        val account = java.security.MessageDigest.getInstance("SHA-256").digest((base + "\n" + client.token).toByteArray())
            .joinToString("") { "%02x".format(it.toInt() and 255) }
        val versionsKey = "mjr_sync_versions_" + account
        val known = runCatching { JSONObject(SecretStore.get(versionsKey) ?: "{}") }.getOrElse { JSONObject() }
        fun remember(name: String, version: Long) {
            if (version > 0) { known.put(name, version); SecretStore.set(versionsKey, known.toString()) }
        }
        // Every collection is authenticated before any upload.
        val remote = collections.associateWith { client.pull(it) }
        val (remoteSettings, settingsVersion) = client.pullSettings()
        for (name in collections) {
            val (items, version) = remote.getValue(name)
            val current = local(ctx, name)
            val previous = known.optLong(name)
            if (previous > 0 && version > previous) {
                apply(ctx, name, items); remember(name, version)
                continue
            }
            val merged = if (previous > 0 && previous == version) current else merge(name, items, current)
            val pushed = client.push(name, encode(name, merged), version)
            if (local(ctx, name) == current) apply(ctx, name, merged)
            remember(name, pushed)
        }
        val localSettings = MjrSettings(ctx)
        if (settingsVersion > known.optLong("settings") && remoteSettings.opt("ThemeVariant") is String) {
            localSettings.syncTheme = normalizeTheme(remoteSettings.getString("ThemeVariant"))
            remember("settings", settingsVersion)
        } else {
            remoteSettings.put("ThemeVariant", normalizeTheme(localSettings.syncTheme))
            remember("settings", client.push("settings", remoteSettings.toString(), settingsVersion))
        }
        SecretStore.set(tokenKey, client.token)
        prefs.edit().putString("endpoint", base).putLong("last", System.currentTimeMillis()).apply()
    }
}
