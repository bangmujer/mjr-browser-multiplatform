package com.bangmujer.mjrbrowser

/**
 * Provider AI bernama (Batch A, port iOS BrowserAI.swift).
 *
 * Sebelum Batch A, Android hanya punya SATU endpoint OpenAI-compatible
 * (base URL + model + kunci generik). Sekarang tiap provider punya
 * kunci sendiri di SecretStore (EncryptedSharedPreferences), model
 * sendiri per provider, dan endpoint tetapnya sendiri — persis seperti
 * iOS: Gemini / ChatGPT / Claude lewat API publik masing-masing,
 * Balitech lewat gateway tetapnya, Meta API lewat api.meta.ai/v1,
 * Custom lewat base URL buatan pengguna.
 *
 * "Muse" (web hand-off ke meta.ai di iOS) TIDAK ada di sini: itu bukan
 * API, dan Android tidak memalsukannya sebagai jawaban AI.
 *
 * Katalog model disalin dari katalog iOS (diverifikasi 2026-11-24 di
 * iOS; Ember/Wonder 2026-12-08). Katalog adalah pilihan awal saja —
 * model apa pun tetap bisa diketik manual, dan "Muat daftar model"
 * membaca daftar live dari provider bila tersedia.
 */
data class AiCatalogModel(val id: String, val name: String)

enum class AiProvider(
    val displayName: String,
    val secretKey: String,
    val fixedBaseUrl: String?,
    val defaultModel: String,
    val catalog: List<AiCatalogModel>
) {
    CUSTOM(
        "Custom", "mjr_ai_key", null, "gpt-4o-mini", emptyList()
    ),
    GEMINI(
        "Gemini", "mjr_ai_key_gemini", "https://generativelanguage.googleapis.com/v1beta",
        "gemini-3.6-flash",
        listOf(
            AiCatalogModel("gemini-4-carbon", "Gemini 4 Carbon"),
            AiCatalogModel("gemini-4-neon", "Gemini 4 Neon"),
            AiCatalogModel("gemini-4-hydrogen", "Gemini 4 Hydrogen"),
            AiCatalogModel("gemini-4-argon", "Gemini 4 Argon"),
            AiCatalogModel("gemini-3.8-flash", "Gemini 3.8 Flash"),
            AiCatalogModel("gemini-3.6-flash", "Gemini 3.6 Flash"),
            AiCatalogModel("gemini-3.5-flash-lite", "Gemini 3.5 Flash-Lite"),
            AiCatalogModel("gemini-3.1-flash-lite", "Gemini 3.1 Flash-Lite"),
            AiCatalogModel("gemini-3.1-pro-preview", "Gemini 3.1 Pro"),
            AiCatalogModel("gemini-3-flash-preview", "Gemini 3 Flash"),
            AiCatalogModel("gemini-2.5-flash-lite", "Gemini 2.5 Flash-Lite")
        )
    ),
    CHATGPT(
        "ChatGPT", "mjr_ai_key_chatgpt", "https://api.openai.com/v1",
        "gpt-6.2-astra",
        listOf(
            AiCatalogModel("gpt-6.2-astra", "GPT-6.2 Astra"),
            AiCatalogModel("gpt-6.2-sol", "GPT-6.2 Sol"),
            AiCatalogModel("gpt-6.1-terra", "GPT-6.1 Terra"),
            AiCatalogModel("gpt-6-luna", "GPT-6 Luna"),
            AiCatalogModel("gpt-6-astra", "GPT-6 Astra"),
            AiCatalogModel("gpt-6.1-sol", "GPT-6.1 Sol"),
            AiCatalogModel("gpt-6-sol", "GPT-6 Sol"),
            AiCatalogModel("gpt-5.6-sol", "GPT-5.6 Sol"),
            AiCatalogModel("gpt-5.6-terra", "GPT-5.6 Terra"),
            AiCatalogModel("gpt-5.6-luna", "GPT-5.6 Luna"),
            AiCatalogModel("gpt-5.5", "GPT-5.5"),
            AiCatalogModel("gpt-5.5-pro", "GPT-5.5 Pro"),
            AiCatalogModel("gpt-5.4", "GPT-5.4"),
            AiCatalogModel("gpt-5.4-pro", "GPT-5.4 Pro"),
            AiCatalogModel("gpt-5.4-mini", "GPT-5.4 Mini"),
            AiCatalogModel("gpt-5.2", "GPT-5.2"),
            AiCatalogModel("gpt-5.2-pro", "GPT-5.2 Pro")
        )
    ),
    CLAUDE(
        "Claude", "mjr_ai_key_claude", null,
        "claude-sonnet-5-5",
        listOf(
            AiCatalogModel("claude-opus-5-5", "Claude Opus 5.5"),
            AiCatalogModel("claude-sonnet-5-5", "Claude Sonnet 5.5"),
            AiCatalogModel("claude-haiku-5-5", "Claude Haiku 5.5"),
            AiCatalogModel("claude-fable-5-2", "Claude Fable 5.2"),
            AiCatalogModel("claude-mythos-5-2", "Claude Mythos 5.2"),
            AiCatalogModel("claude-fable-5-1", "Claude Fable 5.1"),
            AiCatalogModel("claude-mythos-5-1", "Claude Mythos 5.1"),
            AiCatalogModel("claude-fable-5", "Claude Fable 5"),
            AiCatalogModel("claude-mythos-5", "Claude Mythos 5"),
            AiCatalogModel("claude-opus-5", "Claude Opus 5"),
            AiCatalogModel("claude-opus-4-8", "Claude Opus 4.8"),
            AiCatalogModel("claude-opus-4-7", "Claude Opus 4.7"),
            AiCatalogModel("claude-opus-4-6", "Claude Opus 4.6"),
            AiCatalogModel("claude-sonnet-5", "Claude Sonnet 5"),
            AiCatalogModel("claude-sonnet-4-6", "Claude Sonnet 4.6"),
            AiCatalogModel("claude-haiku-4-5", "Claude Haiku 4.5")
        )
    ),
    BALITECH(
        "Balitech", "mjr_ai_key_balitech", "https://balitechsolution.com/v3",
        "bt/gemini-3.8-flash",
        listOf(
            AiCatalogModel("bt/deepseek-v4-flash", "DeepSeek V4 Flash"),
            AiCatalogModel("bt/deepseek-v4-pro", "DeepSeek V4 Pro"),
            AiCatalogModel("bt/deepseek-v4.1-flash", "DeepSeek V4.1 Flash"),
            AiCatalogModel("bt/ernie-5.5-flash-preview", "ERNIE 5.5 Flash Preview"),
            AiCatalogModel("bt/exaone-v2.5", "EXAONE v2.5"),
            AiCatalogModel("bt/gemini-3.8-flash", "Gemini 3.8 Flash"),
            AiCatalogModel("bt/glm-5.3-flash", "GLM-5.3 Flash"),
            AiCatalogModel("bt/gpt-5.6-luna", "GPT 5.6 Luna"),
            AiCatalogModel("bt/gpt-5.6-sol", "GPT 5.6 Sol"),
            AiCatalogModel("bt/gpt-5.6-terra", "GPT 5.6 Terra"),
            AiCatalogModel("bt/gpt-6-astra", "GPT 6 Astra"),
            AiCatalogModel("bt/gpt-6-luna", "GPT 6 Luna"),
            AiCatalogModel("bt/gpt-6-sol", "GPT 6 Sol"),
            AiCatalogModel("bt/grok-4.7", "Grok 4.7"),
            AiCatalogModel("bt/hy4-flash", "Hunyuan 4 Flash"),
            AiCatalogModel("bt/kimi-k2.5", "Kimi K2.5"),
            AiCatalogModel("bt/kimi-k3", "Kimi K3"),
            AiCatalogModel("bt/ling-3.2-flash", "Ling 3.2 Flash"),
            AiCatalogModel("bt/longcat-2.5", "LongCat 2.5"),
            AiCatalogModel("bt/mercury-3", "Mercury 3"),
            AiCatalogModel("bt/minimax-m3", "Minimax M3"),
            AiCatalogModel("bt/minimax-m3.1-flash", "MiniMax M3.1 Flash"),
            AiCatalogModel("bt/nemotron-3.5-super-vl", "Nemotron 3.5 Super VL"),
            AiCatalogModel("bt/nex-n2.6", "Nex N2.6"),
            AiCatalogModel("bt/qwen3.8-flash", "Qwen 3.8 Flash"),
            AiCatalogModel("bt/qwen3.8-max", "Qwen 3.8 Max"),
            AiCatalogModel("bt/qwen-4-max", "Qwen 4 Max"),
            AiCatalogModel("bt/qwen3.8-27b", "Qwen3.8 27B"),
            AiCatalogModel("bt/sensenova-6.8-flash", "SenseNova 6.8 Flash"),
            AiCatalogModel("bt/step-5-preview", "Step 5 Preview")
        )
    ),
    META_API(
        "Meta API", "mjr_ai_key_meta", "https://api.meta.ai/v1",
        "muse-ember-1.1",
        listOf(
            AiCatalogModel("muse-ember-1.1", "Muse Ember 1.1"),
            AiCatalogModel("muse-ember-1.0", "Muse Ember 1.0"),
            AiCatalogModel("muse-wonder-1.0", "Muse Wonder 1.0")
        )
    );

    /** Bentuk OpenAI chat/completions (Custom/ChatGPT/Balitech/Meta API). */
    val isOpenAiShape: Boolean get() = this == CUSTOM || this == CHATGPT || this == BALITECH || this == META_API

    companion object {
        fun fromDisplayName(name: String?): AiProvider =
            values().firstOrNull { it.displayName == name } ?: CUSTOM
    }
}
