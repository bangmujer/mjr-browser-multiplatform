package com.bangmujer.mjrbrowser

import android.content.Context
import org.json.JSONObject
import java.net.URL
import java.io.ByteArrayOutputStream

/** OpenAI-shaped Images API, matching the desktop implementation. No provider fallback. */
object AiImageClient {
    val sizes = listOf("1024x1024", "1536x1024", "1024x1536")
    const val defaultModel = "gpt-image-2.6-sunburst"
    private const val maxBytes = 32 * 1024 * 1024
    private fun read(input: java.io.InputStream): ByteArray = input.use { source ->
        val out = ByteArrayOutputStream()
        val buffer = ByteArray(8192)
        while (true) {
            val n = source.read(buffer)
            if (n == -1) break
            require(out.size() + n <= maxBytes) { "Respons gambar terlalu besar." }
            out.write(buffer, 0, n)
        }
        out.toByteArray()
    }
    fun generate(context: Context, prompt: String, model: String, size: String): ByteArray {
        val settings = MjrSettings(context)
        val provider = AiProvider.fromDisplayName(settings.aiProvider)
        require(provider.isOpenAiShape) { "Provider ini tidak mendukung Images API OpenAI-compatible." }
        val key = SecretStore.get(provider.secretKey)?.takeIf { it.isNotBlank() }
            ?: error("Isi API key terlebih dahulu.")
        require(prompt.isNotBlank() && model.isNotBlank() && size in sizes)
        val base = (provider.fixedBaseUrl ?: settings.aiBaseUrl).trimEnd('/')
        val proxy = MjrProxy.resolve(settings.activeProxy())
        val url = URL(base + "/images/generations")
        require(url.protocol == "https" || url.protocol == "http")
        val conn = MjrProxy.openConnection(url, proxy)
        val response = try {
            conn.requestMethod = "POST"
            conn.connectTimeout = 20000; conn.readTimeout = 180000
            conn.instanceFollowRedirects = false
            conn.setRequestProperty("Authorization", "Bearer $key")
            conn.setRequestProperty("Content-Type", "application/json")
            conn.doOutput = true
            val body = JSONObject().put("model", model).put("prompt", prompt).put("size", size)
                .put("n", 1).put("response_format", "b64_json")
            conn.outputStream.use { it.write(body.toString().toByteArray(Charsets.UTF_8)) }
            require(conn.responseCode in 200..299) { "Images API: HTTP ${conn.responseCode}" }
            JSONObject(String(read(conn.inputStream), Charsets.UTF_8))
        } finally { conn.disconnect() }
        val item = response.getJSONArray("data").getJSONObject(0)
        val b64 = item.optString("b64_json")
        val bytes = if (b64.isNotBlank()) android.util.Base64.decode(b64, android.util.Base64.DEFAULT) else {
            val imageUrl = URL(item.getString("url"))
            require(imageUrl.protocol == "https") { "URL gambar harus HTTPS." }
            val image = MjrProxy.openConnection(imageUrl, proxy)
            try {
                image.connectTimeout = 20000; image.readTimeout = 120000
                image.instanceFollowRedirects = false
                require(image.responseCode in 200..299) { "Gagal mengambil gambar." }
                read(image.inputStream)
            } finally { image.disconnect() }
        }
        require(bytes.size <= maxBytes)
        return bytes
    }
}
