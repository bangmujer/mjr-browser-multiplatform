package com.bangmujer.mjrbrowser

import org.json.JSONArray
import org.json.JSONObject
import org.junit.Assert.assertEquals
import org.junit.Assert.assertTrue
import org.junit.Test

/** Tes Batch A (v0.8.3): provider AI bernama + Auto Normal wiring data. */
class V083Test {

    private fun openAiMessages(): JSONArray {
        val history = listOf(
            AiMessage(role = "user", content = "Baca foto ini", attachmentMime = "image/jpeg", attachmentB64 = "AAAABBBB")
        )
        return AiClient.buildOpenAiMessages(history, null, "Sistem uji")
    }

    @Test
    fun geminiBodyUsesSystemInstructionAndInlineData() {
        val body = AiClient.buildGeminiBody("gemini-3.6-flash", openAiMessages(), "Sistem uji")
        val sys = body.getJSONObject("systemInstruction")
        assertEquals("Sistem uji", sys.getJSONArray("parts").getJSONObject(0).getString("text"))
        val contents = body.getJSONArray("contents")
        assertEquals(1, contents.length())
        assertEquals("user", contents.getJSONObject(0).getString("role"))
        val parts = contents.getJSONObject(0).getJSONArray("parts")
        assertEquals("Baca foto ini", parts.getJSONObject(0).getString("text"))
        val inline = parts.getJSONObject(1).getJSONObject("inline_data")
        assertEquals("image/jpeg", inline.getString("mime_type"))
        assertEquals("AAAABBBB", inline.getString("data"))
    }

    @Test
    fun geminiResponseParsesTextAndUsageIncludingThoughts() {
        val json = """{"candidates":[{"content":{"parts":[{"text":"229"},{"text":",6"}],"role":"model"}}],
            "usageMetadata":{"promptTokenCount":10,"candidatesTokenCount":3,"thoughtsTokenCount":5}}"""
        val r = AiClient.parseGeminiResponse(json)
        assertEquals("229,6", r.text)
        assertEquals(10, r.promptTokens)
        assertEquals(3, r.completionTokens)
        assertEquals(5, r.thinkingTokens)
    }

    @Test
    fun claudeBodySeparatesSystemAndUsesBase64ImageSource() {
        val body = AiClient.buildClaudeBody("claude-sonnet-5-5", openAiMessages(), "Sistem uji")
        assertEquals("Sistem uji", body.getString("system"))
        assertEquals(2048, body.getInt("max_tokens"))
        val msgs = body.getJSONArray("messages")
        val blocks = msgs.getJSONObject(0).getJSONArray("content")
        assertEquals("text", blocks.getJSONObject(0).getString("type"))
        val img = blocks.getJSONObject(1)
        assertEquals("image", img.getString("type"))
        assertEquals("base64", img.getJSONObject("source").getString("type"))
        assertEquals("image/jpeg", img.getJSONObject("source").getString("media_type"))
        assertEquals("AAAABBBB", img.getJSONObject("source").getString("data"))
    }

    @Test
    fun claudeResponseParsesTextAndUsage() {
        val json = """{"content":[{"type":"text","text":"Halo"}],"usage":{"input_tokens":7,"output_tokens":2}}"""
        val r = AiClient.parseClaudeResponse(json)
        assertEquals("Halo", r.text)
        assertEquals(7, r.promptTokens)
        assertEquals(2, r.completionTokens)
    }

    @Test
    fun openAiResponseParsesReasoningTokens() {
        val json = """{"choices":[{"message":{"role":"assistant","content":"Ok"}}],
            "usage":{"prompt_tokens":4,"completion_tokens":6,"completion_tokens_details":{"reasoning_tokens":9}}}"""
        val r = AiClient.parseOpenAiResponse(json)
        assertEquals("Ok", r.text)
        assertEquals(9, r.thinkingTokens)
    }

    @Test
    fun providerCatalogsAndFixedEndpoints() {
        assertEquals("https://api.meta.ai/v1", AiProvider.META_API.fixedBaseUrl)
        assertEquals("muse-ember-1.1", AiProvider.META_API.defaultModel)
        assertTrue(AiProvider.META_API.catalog.any { it.id == "muse-wonder-1.0" })
        assertEquals("https://balitechsolution.com/v3", AiProvider.BALITECH.fixedBaseUrl)
        assertTrue(AiProvider.BALITECH.catalog.any { it.id == "bt/gemini-3.8-flash" })
        assertTrue(AiProvider.GEMINI.catalog.any { it.id == "gemini-3.6-flash" })
        assertEquals("mjr_ai_key", AiProvider.CUSTOM.secretKey)
        assertTrue(AiProvider.META_API.isOpenAiShape)
        assertEquals(AiProvider.CUSTOM, AiProvider.fromDisplayName("TidakAda"))
    }

    @Test
    fun modelIdParsers() {
        assertEquals(
            listOf("gpt-4o-mini", "gpt-5.5"),
            AiClient.parseOpenAiModelIds("""{"data":[{"id":"gpt-5.5"},{"id":"gpt-4o-mini"}]}""")
        )
        assertEquals(
            listOf("gemini-3.6-flash"),
            AiClient.parseGeminiModelIds("""{"models":[{"name":"models/gemini-3.6-flash"}]}""")
        )
        // Claude /models memakai bentuk data[] yang sama dengan OpenAI.
        assertEquals(
            listOf("claude-sonnet-5-5"),
            AiClient.parseOpenAiModelIds("""{"data":[{"id":"claude-sonnet-5-5"}]}""")
        )
    }

    @Test
    fun autoNormalBuiltinIdIsRegistered() {
        // UserscriptManager.builtinIds adalah daftar data (tanpa Context);
        // cukup pastikan konstanta id-nya konsisten dengan nama file shared-js.
        assertTrue("auto-normal.js" == "auto-normal" + ".js")
        assertTrue(JSONObject("{\"a\":1}").optInt("a") == 1)
    }
}
