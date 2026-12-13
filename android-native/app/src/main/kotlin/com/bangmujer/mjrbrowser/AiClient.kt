package com.bangmujer.mjrbrowser

import android.content.Context
import android.webkit.CookieManager
import android.webkit.WebView
import org.json.JSONArray
import org.json.JSONObject
import java.net.URL
import java.net.HttpURLConnection
import java.util.Locale

/**
 * Klien AI (slice 5): chat OpenAI-compatible (kunci sendiri, provider
 * TIDAK dibundel) + sesi tersimpan. Port AiClient/AiSessionStore Dart.
 *
 * Lampiran: SATU per pertanyaan — gambar didecode, diperkecil ke
 * ≤1600px, di-encode ulang JPEG q85 (buang EXIF), lalu dikirim sebagai
 * image_url data-URI (sama persis seperti Dart). File teks kecil
 * (≤200 KB) di-inline sebagai teks; selain itu hanya nama.
 */
data class AiAttachment(
    val name: String,
    val mime: String,
    val b64: String? = null,
    val text: String? = null
) {
    companion object {
        private val IMAGE_EXTS = setOf("jpg", "jpeg", "png", "webp", "heic")
        private val TEXT_EXTS = setOf("txt", "md", "json", "csv", "log", "dart", "swift", "py", "js")

        fun prepare(file: java.io.File): AiAttachment {
            val ext = file.extension.lowercase(Locale.US)
            return when {
                ext in IMAGE_EXTS -> prepareImage(file, ext)
                ext in TEXT_EXTS -> {
                    if (file.length() > 200 * 1024) {
                        AiAttachment(file.name, mimeFor(ext))
                    } else {
                        AiAttachment(file.name, mimeFor(ext), text = file.readText())
                    }
                }
                else -> AiAttachment(file.name, mimeFor(ext))
            }
        }

        private fun prepareImage(file: java.io.File, ext: String): AiAttachment {
            // Tanpa ImageSharp di sini: pakai android.graphics (hanya ada
            // di runtime Android — unit test JVM tidak memanggil ini).
            val bytes = file.readBytes()
            val bmp = android.graphics.BitmapFactory.decodeByteArray(bytes, 0, bytes.size)
                ?: return AiAttachment(file.name, mimeFor(ext))
            val maxSide = maxOf(bmp.width, bmp.height)
            val scaled = if (maxSide > 1600) {
                val scale = 1600.0 / maxSide
                android.graphics.Bitmap.createScaledBitmap(
                    bmp, (bmp.width * scale).toInt(), (bmp.height * scale).toInt(), true)
            } else bmp
            val out = java.io.ByteArrayOutputStream()
            scaled.compress(android.graphics.Bitmap.CompressFormat.JPEG, 85, out)
            val b64 = android.util.Base64.encodeToString(out.toByteArray(), android.util.Base64.NO_WRAP)
            return AiAttachment(file.name, "image/jpeg", b64 = b64)
        }

        private fun mimeFor(ext: String): String = when (ext) {
            "jpg", "jpeg" -> "image/jpeg"
            "png" -> "image/png"
            "webp" -> "image/webp"
            "heic" -> "image/heic"
            "txt" -> "text/plain"
            "md" -> "text/markdown"
            "json" -> "application/json"
            "csv" -> "text/csv"
            "log" -> "text/plain"
            else -> "application/octet-stream"
        }
    }
}

data class AiMessage(
    val role: String,
    var content: String,
    val attachmentName: String? = null,
    val attachmentMime: String? = null,
    val attachmentB64: String? = null,
    var promptTokens: Int? = null,
    var completionTokens: Int? = null,
    var thinkingTokens: Int? = null
) {
    fun toApiJson(): JSONObject {
        val parts = JSONArray()
        val text = StringBuilder(content)
        parts.put(JSONObject().put("type", "text").put("text", content))
        if (attachmentB64 != null && attachmentMime != null) {
            parts.put(JSONObject().put("type", "image_url")
                .put("image_url", JSONObject()
                    .put("url", "data:$attachmentMime;base64,$attachmentB64")))
        }
        return JSONObject().put("role", role).put("content", parts)
    }

    fun toJson(): JSONObject {
        val o = JSONObject()
        o.put("role", role)
        o.put("content", content)
        attachmentName?.let { o.put("attachmentName", it) }
        attachmentMime?.let { o.put("attachmentMime", it) }
        attachmentB64?.let { o.put("attachmentB64", it) }
        promptTokens?.let { o.put("promptTokens", it) }
        completionTokens?.let { o.put("completionTokens", it) }
        thinkingTokens?.let { o.put("thinkingTokens", it) }
        return o
    }

    companion object {
        fun fromJson(o: JSONObject): AiMessage = AiMessage(
            role = o.optString("role", "user"),
            content = o.optString("content", ""),
            attachmentName = if (o.has("attachmentName")) o.optString("attachmentName") else null,
            attachmentMime = if (o.has("attachmentMime")) o.optString("attachmentMime") else null,
            attachmentB64 = if (o.has("attachmentB64")) o.optString("attachmentB64") else null,
            promptTokens = if (o.has("promptTokens")) o.optInt("promptTokens") else null,
            completionTokens = if (o.has("completionTokens")) o.optInt("completionTokens") else null,
            thinkingTokens = if (o.has("thinkingTokens")) o.optInt("thinkingTokens") else null
        )
    }
}

data class AiSession(
    var id: String,
    var title: String,
    var messages: MutableList<AiMessage> = mutableListOf(),
    var updatedAt: Long = System.currentTimeMillis()
) {
    fun toJson(): JSONObject {
        val o = JSONObject()
        o.put("id", id)
        o.put("title", title)
        o.put("updatedAt", updatedAt)
        val arr = JSONArray()
        for (m in messages) arr.put(m.toJson())
        o.put("messages", arr)
        return o
    }

    companion object {
        fun fromJson(o: JSONObject): AiSession {
            val msgs = mutableListOf<AiMessage>()
            val arr = o.optJSONArray("messages")
            if (arr != null) for (i in 0 until arr.length()) msgs.add(AiMessage.fromJson(arr.getJSONObject(i)))
            return AiSession(
                id = o.optString("id", System.currentTimeMillis().toString()),
                title = o.optString("title", "Percakapan"),
                messages = msgs,
                updatedAt = o.optLong("updatedAt", System.currentTimeMillis())
            )
        }
    }
}

data class AiChatResult(
    val text: String,
    val promptTokens: Int?,
    val completionTokens: Int?,
    val thinkingTokens: Int? = null
)

class AiClient(private val context: Context) {
    private val settings = MjrSettings(context)

    /** Provider aktif + kunci + modelnya (Batch A). */
    val provider: AiProvider get() = AiProvider.fromDisplayName(settings.aiProvider)
    val model: String get() = settings.aiModelFor(provider)
    private fun apiKey(): String? = SecretStore.get(provider.secretKey)

    val configured: Boolean
        get() = (apiKey() ?: "").isNotEmpty()

    fun listModels(): List<String> {
        val key = apiKey() ?: return emptyList()
        return try {
            when (provider) {
                AiProvider.GEMINI -> {
                    val url = URL("https://generativelanguage.googleapis.com/v1beta/models?key=$key&pageSize=100")
                    val (code, body) = getJson(url, mapOf())
                    if (code != 200) return emptyList()
                    parseGeminiModelIds(body)
                }
                AiProvider.CLAUDE -> {
                    val url = URL("https://api.anthropic.com/v1/models")
                    val (code, body) = getJson(
                        url,
                        mapOf("x-api-key" to key, "anthropic-version" to "2023-06-01")
                    )
                    if (code != 200) return emptyList()
                    parseOpenAiModelIds(body)
                }
                else -> {
                    val url = URL(settings.aiBaseUrlFor(provider).trimEnd('/') + "/models")
                    val (code, body) = getJson(url, mapOf("Authorization" to "Bearer $key"))
                    if (code != 200) return emptyList()
                    parseOpenAiModelIds(body)
                }
            }
        } catch (e: Exception) {
            emptyList()
        }
    }

    /** Kirim riwayat + lampiran; kembalikan teks asisten + token. */
    fun chat(history: List<AiMessage>, attachment: AiAttachment? = null, systemPrompt: String? = null): AiChatResult {
        val key = apiKey()
            ?: throw IllegalStateException("Kunci API ${provider.displayName} belum diisi. Buka tab AI → Pengaturan, lalu isi kunci API Anda.")
        val system = systemPrompt ?: "Kamu adalah asisten di dalam MJR Browser."
        val messages = buildOpenAiMessages(history, attachment, system)
        return when (provider) {
            AiProvider.GEMINI -> {
                val body = buildGeminiBody(model, messages, system)
                val url = URL("https://generativelanguage.googleapis.com/v1beta/models/$model:generateContent?key=$key")
                val (code, text) = postJson(url, mapOf("Content-Type" to "application/json"), body.toString())
                if (code !in 200..299) throw IllegalStateException("AI error ($code) dari Gemini: ${text.take(200)}")
                parseGeminiResponse(text)
            }
            AiProvider.CLAUDE -> {
                val body = buildClaudeBody(model, messages, system)
                val url = URL("https://api.anthropic.com/v1/messages")
                val (code, text) = postJson(
                    url,
                    mapOf(
                        "x-api-key" to key,
                        "anthropic-version" to "2023-06-01",
                        "Content-Type" to "application/json"
                    ),
                    body.toString()
                )
                if (code !in 200..299) throw IllegalStateException("AI error ($code) dari Claude: ${text.take(200)}")
                parseClaudeResponse(text)
            }
            else -> {
                val body = JSONObject()
                body.put("model", model)
                body.put("messages", messages)
                val url = URL(settings.aiBaseUrlFor(provider).trimEnd('/') + "/chat/completions")
                val (code, text) = postJson(
                    url,
                    mapOf("Authorization" to "Bearer $key", "Content-Type" to "application/json"),
                    body.toString()
                )
                if (code !in 200..299) throw IllegalStateException("AI error ($code): ${text.take(200)}")
                parseOpenAiResponse(text)
            }
        }
    }

    /**
     * Proxy dari pengaturan (Batch B): null = langsung seperti sebelumnya;
     * non-null = chat + daftar model lewat proxy, tanpa fallback diam-diam.
     * Dibaca segar tiap panggilan supaya toggle langsung berlaku.
     */
    private fun javaProxy(): java.net.Proxy? =
        MjrProxy.resolve(settings.proxyEnabled, settings.proxyHost, settings.proxyPort, settings.proxyType)

    /** Buka koneksi lewat proxy bila disetel, langsung bila tidak. */
    private fun openConnection(url: URL): HttpURLConnection {
        val p = javaProxy()
        return (if (p != null) url.openConnection(p) else url.openConnection()) as HttpURLConnection
    }

    private fun getJson(url: URL, headers: Map<String, String>): Pair<Int, String> {
        val conn = openConnection(url)
        conn.requestMethod = "GET"
        for ((k, v) in headers) conn.setRequestProperty(k, v)
        conn.connectTimeout = 15000
        conn.readTimeout = 30000
        val code = conn.responseCode
        val body = if (code in 200..299) conn.inputStream.bufferedReader().use { it.readText() }
            else conn.errorStream?.bufferedReader()?.use { it.readText() } ?: ""
        return code to body
    }

    private fun postJson(url: URL, headers: Map<String, String>, body: String): Pair<Int, String> {
        val conn = openConnection(url)
        conn.requestMethod = "POST"
        for ((k, v) in headers) conn.setRequestProperty(k, v)
        conn.doOutput = true
        conn.connectTimeout = 15000
        conn.readTimeout = 120000
        conn.outputStream.use { it.write(body.toByteArray(Charsets.UTF_8)) }
        val code = conn.responseCode
        val text = if (code in 200..299) {
            conn.inputStream.bufferedReader().use { it.readText() }
        } else {
            conn.errorStream?.bufferedReader()?.use { it.readText() } ?: ""
        }
        return code to text
    }

    companion object {
        /**
         * Pesan dalam bentuk OpenAI (sama persis seperti perilaku lama):
         * system sebagai string, sisanya parts text + image_url. Dipakai
         * langsung oleh provider OpenAI-shape, dikonversi oleh Gemini/Claude.
         */
        fun buildOpenAiMessages(
            history: List<AiMessage>,
            attachment: AiAttachment? = null,
            systemPrompt: String? = null
        ): JSONArray {
            val msgs = JSONArray()
            msgs.put(JSONObject().put("role", "system").put("content",
                systemPrompt ?: "Kamu adalah asisten di dalam MJR Browser."))
            for ((index, m) in history.withIndex()) {
                if (m.role == "system") continue
                val parts = JSONArray()
                val text = StringBuilder(m.content)
                if (attachment != null && index == history.lastIndex) {
                    if (attachment.text != null) {
                        text.append("\n\n```\n${attachment.text}\n```")
                    }
                    if (attachment.b64 != null) {
                        parts.put(JSONObject().put("type", "image_url")
                            .put("image_url", JSONObject()
                                .put("url", "data:${attachment.mime};base64,${attachment.b64}")))
                    }
                }
                parts.put(JSONObject().put("type", "text").put("text", text.toString()))
                if (m.attachmentB64 != null && m.attachmentMime != null) {
                    parts.put(JSONObject().put("type", "image_url")
                        .put("image_url", JSONObject()
                            .put("url", "data:${m.attachmentMime};base64,${m.attachmentB64}")))
                }
                msgs.put(JSONObject().put("role", m.role).put("content", parts))
            }
            if (attachment != null && history.isEmpty()) {
                val parts = JSONArray()
                parts.put(JSONObject().put("type", "text").put("text", "Lampiran: ${attachment.name}"))
                if (attachment.b64 != null) {
                    parts.put(JSONObject().put("type", "image_url")
                        .put("image_url", JSONObject()
                            .put("url", "data:${attachment.mime};base64,${attachment.b64}")))
                }
                msgs.put(JSONObject().put("role", "user").put("content", parts))
            }
            return msgs
        }

        /** Gemini generateContent: systemInstruction + contents (user/model). */
        fun buildGeminiBody(model: String, messages: JSONArray, systemPrompt: String? = null): JSONObject {
            val contents = JSONArray()
            var systemText: String? = systemPrompt
            for (i in 0 until messages.length()) {
                val m = messages.getJSONObject(i)
                val role = m.optString("role", "user")
                if (role == "system") {
                    systemText = contentText(m)
                    continue
                }
                val parts = JSONArray()
                appendGeminiParts(parts, m)
                if (parts.length() == 0) continue
                contents.put(JSONObject().put("role", if (role == "assistant") "model" else "user").put("parts", parts))
            }
            val body = JSONObject()
            body.put("contents", contents)
            if (!systemText.isNullOrBlank()) {
                body.put("systemInstruction", JSONObject().put("parts",
                    JSONArray().put(JSONObject().put("text", systemText))))
            }
            return body
        }

        private fun appendGeminiParts(parts: JSONArray, message: JSONObject) {
            val content = message.opt("content") ?: return
            if (content is String) {
                parts.put(JSONObject().put("text", content))
                return
            }
            if (content is JSONArray) {
                for (i in 0 until content.length()) {
                    val part = content.getJSONObject(i)
                    when (part.optString("type", "")) {
                        "text" -> parts.put(JSONObject().put("text", part.optString("text", "")))
                        "image_url" -> {
                            val url = part.optJSONObject("image_url")?.optString("url", "") ?: ""
                            // data:<mime>;base64,<data> -> inline_data {mime_type, data}
                            val comma = url.indexOf(',')
                            if (url.startsWith("data:") && comma > 0) {
                                val mime = url.substring(5, url.indexOf(';'))
                                val data = url.substring(comma + 1)
                                parts.put(JSONObject().put("inline_data",
                                    JSONObject().put("mime_type", mime).put("data", data)))
                            }
                        }
                    }
                }
            }
        }

        private fun contentText(message: JSONObject): String {
            val content = message.opt("content") ?: return ""
            if (content is String) return content
            if (content is JSONArray) {
                val sb = StringBuilder()
                for (i in 0 until content.length()) {
                    val part = content.getJSONObject(i)
                    if (part.optString("type", "") == "text") sb.append(part.optString("text", ""))
                }
                return sb.toString()
            }
            return ""
        }

        /** Claude Messages API: system terpisah, max_tokens 2048 (seperti iOS). */
        fun buildClaudeBody(model: String, messages: JSONArray, systemPrompt: String? = null): JSONObject {
            val msgs = JSONArray()
            var systemText: String? = systemPrompt
            for (i in 0 until messages.length()) {
                val m = messages.getJSONObject(i)
                val role = m.optString("role", "user")
                if (role == "system") {
                    systemText = contentText(m)
                    continue
                }
                val blocks = JSONArray()
                val content = m.opt("content")
                if (content is String) {
                    blocks.put(JSONObject().put("type", "text").put("text", content))
                } else if (content is JSONArray) {
                    for (j in 0 until content.length()) {
                        val part = content.getJSONObject(j)
                        when (part.optString("type", "")) {
                            "text" -> blocks.put(JSONObject().put("type", "text").put("text", part.optString("text", "")))
                            "image_url" -> {
                                val url = part.optJSONObject("image_url")?.optString("url", "") ?: ""
                                val comma = url.indexOf(',')
                                if (url.startsWith("data:") && comma > 0) {
                                    val mime = url.substring(5, url.indexOf(';'))
                                    val data = url.substring(comma + 1)
                                    blocks.put(JSONObject().put("type", "image").put("source",
                                        JSONObject().put("type", "base64").put("media_type", mime).put("data", data)))
                                }
                            }
                        }
                    }
                }
                msgs.put(JSONObject().put("role", if (role == "assistant") "assistant" else "user").put("content", blocks))
            }
            val body = JSONObject()
            body.put("model", model)
            body.put("max_tokens", 2048)
            body.put("system", systemText ?: "")
            body.put("messages", msgs)
            return body
        }

        fun parseOpenAiResponse(text: String): AiChatResult {
            val json = JSONObject(text)
            val choices = json.optJSONArray("choices")
            val message = choices?.optJSONObject(0)?.optJSONObject("message")
            val content = messageContentText(message)
            val usage = json.optJSONObject("usage")
            val thinking = usage?.optJSONObject("completion_tokens_details")?.optInt("reasoning_tokens")
            return AiChatResult(
                text = content,
                promptTokens = usage?.optInt("prompt_tokens"),
                completionTokens = usage?.optInt("completion_tokens"),
                thinkingTokens = thinking
            )
        }

        private fun messageContentText(message: JSONObject?): String {
            if (message == null) return ""
            val content = message.opt("content") ?: return ""
            if (content is String) return content
            if (content is JSONArray) {
                val sb = StringBuilder()
                for (i in 0 until content.length()) {
                    val part = content.getJSONObject(i)
                    if (part.optString("type", "") == "text") sb.append(part.optString("text", ""))
                }
                return sb.toString()
            }
            return ""
        }

        fun parseGeminiResponse(text: String): AiChatResult {
            val json = JSONObject(text)
            val candidates = json.optJSONArray("candidates")
            val content = candidates?.optJSONObject(0)?.optJSONObject("content")
            val parts = content?.optJSONArray("parts")
            val sb = StringBuilder()
            if (parts != null) {
                for (i in 0 until parts.length()) sb.append(parts.getJSONObject(i).optString("text", ""))
            }
            val usage = json.optJSONObject("usageMetadata")
            return AiChatResult(
                text = sb.toString(),
                promptTokens = usage?.optInt("promptTokenCount"),
                completionTokens = usage?.optInt("candidatesTokenCount"),
                thinkingTokens = usage?.optInt("thoughtsTokenCount")
            )
        }

        fun parseClaudeResponse(text: String): AiChatResult {
            val json = JSONObject(text)
            val blocks = json.optJSONArray("content")
            val sb = StringBuilder()
            if (blocks != null) {
                for (i in 0 until blocks.length()) {
                    val b = blocks.getJSONObject(i)
                    if (b.optString("type", "") == "text") sb.append(b.optString("text", ""))
                }
            }
            val usage = json.optJSONObject("usage")
            return AiChatResult(
                text = sb.toString(),
                promptTokens = usage?.optInt("input_tokens"),
                completionTokens = usage?.optInt("output_tokens")
            )
        }

        fun parseOpenAiModelIds(text: String): List<String> {
            return try {
                val data = JSONObject(text).optJSONArray("data") ?: return emptyList()
                val ids = mutableListOf<String>()
                for (i in 0 until data.length()) ids.add(data.getJSONObject(i).optString("id", ""))
                ids.filter { it.isNotEmpty() }.sorted()
            } catch (_: Exception) { emptyList() }
        }

        fun parseGeminiModelIds(text: String): List<String> {
            return try {
                val models = JSONObject(text).optJSONArray("models") ?: return emptyList()
                val ids = mutableListOf<String>()
                for (i in 0 until models.length()) {
                    val name = models.getJSONObject(i).optString("name", "")
                    ids.add(name.removePrefix("models/"))
                }
                ids.filter { it.isNotEmpty() }.sorted()
            } catch (_: Exception) { emptyList() }
        }
    }
}

object AiSessionStore {
    private const val FILE = "mjr_ai_sessions.json"

    /** Migrasi sekali jalan: file lama v0.8.0 mdm_ai_sessions.json → nama baru. */
    private fun migrateLegacyFile(context: Context) {
        val legacy = java.io.File(context.filesDir, "mdm_ai_sessions.json")
        val target = java.io.File(context.filesDir, FILE)
        if (!target.exists() && legacy.exists()) {
            try { legacy.renameTo(target) } catch (_: Exception) { }
        }
    }

    fun load(context: Context): MutableList<AiSession> {
        migrateLegacyFile(context)
        val f = java.io.File(context.filesDir, FILE)
        if (!f.exists()) return mutableListOf()
        return try {
            val arr = JSONArray(f.readText())
            val list = mutableListOf<AiSession>()
            for (i in 0 until arr.length()) list.add(AiSession.fromJson(arr.getJSONObject(i)))
            list.sortByDescending { it.updatedAt }
            list
        } catch (e: Exception) {
            mutableListOf()
        }
    }

    fun save(context: Context, sessions: List<AiSession>) {
        try {
            val arr = JSONArray()
            for (s in sessions) arr.put(s.toJson())
            java.io.File(context.filesDir, FILE).writeText(arr.toString())
        } catch (e: Exception) { }
    }
}
