using System.Text.Json;

namespace Mjr.Core;

/// <summary>Satu model dalam katalog provider (id + nama tampil).</summary>
public sealed record AiCatalogModel(string Id, string Name);

/// <summary>
/// Provider AI bernama (port Android AiProvider.kt Batch A, port iOS
/// BrowserAI.swift). Satu instance per provider: nama tampil (yang
/// disimpan di pengaturan), kunci SecretStore-nya sendiri, endpoint
/// tetapnya (null = Custom, base URL buatan pengguna), model default,
/// katalog model, dan catatan UI. "Muse" (web hand-off ke meta.ai di
/// iOS) TIDAK ada di sini: itu bukan API.
/// Katalog disalin dari katalog iOS (diverifikasi 2026-11-24 di iOS;
/// Ember/Wonder 2026-12-08) — pilihan awal saja, model apa pun tetap
/// bisa diketik manual.
/// </summary>
public sealed record AiProvider(
    string DisplayName,
    string SecretKey,
    string? FixedBaseUrl,
    string DefaultModel,
    IReadOnlyList<AiCatalogModel> Catalog,
    string Note)
{
    /// <summary>Bentuk OpenAI chat/completions (Custom/ChatGPT/Balitech/Meta API).</summary>
    public bool IsOpenAiShape =>
        DisplayName is "Custom" or "ChatGPT" or "Balitech" or "Meta API";
}

/// <summary>Katalog provider AI bernama (satu-satunya sumber daftar provider).</summary>
public static class AiProviders
{
    public static readonly AiProvider Custom = new(
        "Custom", "mjr_ai_key", null, "gpt-4o-mini", Array.Empty<AiCatalogModel>(),
        "Endpoint OpenAI-compatible buatan Anda (proxy/gateway sendiri).");

    public static readonly AiProvider Gemini = new(
        "Gemini", "mjr_ai_key_gemini",
        "https://generativelanguage.googleapis.com/v1beta",
        "gemini-3.6-flash",
        new[]
        {
            new AiCatalogModel("gemini-4-carbon", "Gemini 4 Carbon"),
            new AiCatalogModel("gemini-4-neon", "Gemini 4 Neon"),
            new AiCatalogModel("gemini-4-hydrogen", "Gemini 4 Hydrogen"),
            new AiCatalogModel("gemini-4-argon", "Gemini 4 Argon"),
            new AiCatalogModel("gemini-3.8-flash", "Gemini 3.8 Flash"),
            new AiCatalogModel("gemini-3.6-flash", "Gemini 3.6 Flash"),
            new AiCatalogModel("gemini-3.5-flash-lite", "Gemini 3.5 Flash-Lite"),
            new AiCatalogModel("gemini-3.1-flash-lite", "Gemini 3.1 Flash-Lite"),
            new AiCatalogModel("gemini-3.1-pro-preview", "Gemini 3.1 Pro"),
            new AiCatalogModel("gemini-3-flash-preview", "Gemini 3 Flash"),
            new AiCatalogModel("gemini-2.5-flash-lite", "Gemini 2.5 Flash-Lite"),
        },
        "API publik Google (generateContent). Kunci sendiri dari Google AI Studio.");

    public static readonly AiProvider ChatGpt = new(
        "ChatGPT", "mjr_ai_key_chatgpt", "https://api.openai.com/v1",
        "gpt-6.2-astra",
        new[]
        {
            new AiCatalogModel("gpt-6.2-astra", "GPT-6.2 Astra"),
            new AiCatalogModel("gpt-6.2-sol", "GPT-6.2 Sol"),
            new AiCatalogModel("gpt-6.1-terra", "GPT-6.1 Terra"),
            new AiCatalogModel("gpt-6-luna", "GPT-6 Luna"),
            new AiCatalogModel("gpt-6-astra", "GPT-6 Astra"),
            new AiCatalogModel("gpt-6.1-sol", "GPT-6.1 Sol"),
            new AiCatalogModel("gpt-6-sol", "GPT-6 Sol"),
            new AiCatalogModel("gpt-5.6-sol", "GPT-5.6 Sol"),
            new AiCatalogModel("gpt-5.6-terra", "GPT-5.6 Terra"),
            new AiCatalogModel("gpt-5.6-luna", "GPT-5.6 Luna"),
            new AiCatalogModel("gpt-5.5", "GPT-5.5"),
            new AiCatalogModel("gpt-5.5-pro", "GPT-5.5 Pro"),
            new AiCatalogModel("gpt-5.4", "GPT-5.4"),
            new AiCatalogModel("gpt-5.4-pro", "GPT-5.4 Pro"),
            new AiCatalogModel("gpt-5.4-mini", "GPT-5.4 Mini"),
            new AiCatalogModel("gpt-5.2", "GPT-5.2"),
            new AiCatalogModel("gpt-5.2-pro", "GPT-5.2 Pro"),
        },
        "API publik OpenAI (chat/completions). Kunci sendiri.");

    public static readonly AiProvider Claude = new(
        "Claude", "mjr_ai_key_claude", null,
        "claude-sonnet-5-5",
        new[]
        {
            new AiCatalogModel("claude-opus-5-5", "Claude Opus 5.5"),
            new AiCatalogModel("claude-sonnet-5-5", "Claude Sonnet 5.5"),
            new AiCatalogModel("claude-haiku-5-5", "Claude Haiku 5.5"),
            new AiCatalogModel("claude-fable-5-2", "Claude Fable 5.2"),
            new AiCatalogModel("claude-mythos-5-2", "Claude Mythos 5.2"),
            new AiCatalogModel("claude-fable-5-1", "Claude Fable 5.1"),
            new AiCatalogModel("claude-mythos-5-1", "Claude Mythos 5.1"),
            new AiCatalogModel("claude-fable-5", "Claude Fable 5"),
            new AiCatalogModel("claude-mythos-5", "Claude Mythos 5"),
            new AiCatalogModel("claude-opus-5", "Claude Opus 5"),
            new AiCatalogModel("claude-opus-4-8", "Claude Opus 4.8"),
            new AiCatalogModel("claude-opus-4-7", "Claude Opus 4.7"),
            new AiCatalogModel("claude-opus-4-6", "Claude Opus 4.6"),
            new AiCatalogModel("claude-sonnet-5", "Claude Sonnet 5"),
            new AiCatalogModel("claude-sonnet-4-6", "Claude Sonnet 4.6"),
            new AiCatalogModel("claude-haiku-4-5", "Claude Haiku 4.5"),
        },
        "API publik Anthropic (Messages API, max 2048 token). Kunci sendiri.");

    public static readonly AiProvider Balitech = new(
        "Balitech", "mjr_ai_key_balitech", "https://balitechsolution.com/v3",
        "bt/gemini-3.8-flash",
        new[]
        {
            new AiCatalogModel("bt/deepseek-v4-flash", "DeepSeek V4 Flash"),
            new AiCatalogModel("bt/deepseek-v4-pro", "DeepSeek V4 Pro"),
            new AiCatalogModel("bt/deepseek-v4.1-flash", "DeepSeek V4.1 Flash"),
            new AiCatalogModel("bt/ernie-5.5-flash-preview", "ERNIE 5.5 Flash Preview"),
            new AiCatalogModel("bt/exaone-v2.5", "EXAONE v2.5"),
            new AiCatalogModel("bt/gemini-3.8-flash", "Gemini 3.8 Flash"),
            new AiCatalogModel("bt/glm-5.3-flash", "GLM-5.3 Flash"),
            new AiCatalogModel("bt/gpt-5.6-luna", "GPT 5.6 Luna"),
            new AiCatalogModel("bt/gpt-5.6-sol", "GPT 5.6 Sol"),
            new AiCatalogModel("bt/gpt-5.6-terra", "GPT 5.6 Terra"),
            new AiCatalogModel("bt/gpt-6-astra", "GPT 6 Astra"),
            new AiCatalogModel("bt/gpt-6-luna", "GPT 6 Luna"),
            new AiCatalogModel("bt/gpt-6-sol", "GPT 6 Sol"),
            new AiCatalogModel("bt/grok-4.7", "Grok 4.7"),
            new AiCatalogModel("bt/hy4-flash", "Hunyuan 4 Flash"),
            new AiCatalogModel("bt/kimi-k2.5", "Kimi K2.5"),
            new AiCatalogModel("bt/kimi-k3", "Kimi K3"),
            new AiCatalogModel("bt/ling-3.2-flash", "Ling 3.2 Flash"),
            new AiCatalogModel("bt/longcat-2.5", "LongCat 2.5"),
            new AiCatalogModel("bt/mercury-3", "Mercury 3"),
            new AiCatalogModel("bt/minimax-m3", "Minimax M3"),
            new AiCatalogModel("bt/minimax-m3.1-flash", "MiniMax M3.1 Flash"),
            new AiCatalogModel("bt/nemotron-3.5-super-vl", "Nemotron 3.5 Super VL"),
            new AiCatalogModel("bt/nex-n2.6", "Nex N2.6"),
            new AiCatalogModel("bt/qwen3.8-flash", "Qwen 3.8 Flash"),
            new AiCatalogModel("bt/qwen3.8-max", "Qwen 3.8 Max"),
            new AiCatalogModel("bt/qwen-4-max", "Qwen 4 Max"),
            new AiCatalogModel("bt/qwen3.8-27b", "Qwen3.8 27B"),
            new AiCatalogModel("bt/sensenova-6.8-flash", "SenseNova 6.8 Flash"),
            new AiCatalogModel("bt/step-5-preview", "Step 5 Preview"),
        },
        "Gateway tetap balitechsolution.com/v3 (OpenAI-compatible). Kunci sendiri.");

    public static readonly AiProvider MetaApi = new(
        "Meta API", "mjr_ai_key_meta", "https://api.meta.ai/v1",
        "muse-ember-1.1",
        new[]
        {
            new AiCatalogModel("muse-ember-1.1", "Muse Ember 1.1"),
            new AiCatalogModel("muse-ember-1.0", "Muse Ember 1.0"),
            new AiCatalogModel("muse-wonder-1.0", "Muse Wonder 1.0"),
        },
        "Endpoint tetap api.meta.ai/v1, kunci sendiri. Ember 1.1 gratis di Model API sampai 15 Des 2026 23:59 PT, sesudahnya berbayar per token.");

    public static readonly IReadOnlyList<AiProvider> All = new[]
    {
        Custom, Gemini, ChatGpt, Claude, Balitech, MetaApi,
    };

    /// <summary>Cari provider dari nama tampil yang tersimpan; tidak dikenal = Custom (perilaku lama dipertahankan).</summary>
    public static AiProvider FromDisplayName(string? name) =>
        All.FirstOrDefault(p => p.DisplayName == name) ?? Custom;
}
