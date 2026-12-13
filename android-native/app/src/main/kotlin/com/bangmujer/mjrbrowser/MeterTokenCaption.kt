package com.bangmujer.mjrbrowser

/**
 * Baris Token AI di layar konfirmasi meter (port caption iOS
 * `aiUsageCaption`, bentuk Android mengikuti pola baris token yang
 * sudah ada di AiFragment).
 *
 * HANYA angka yang dilaporkan provider yang ditampilkan, tidak pernah
 * ditebak: sisi yang tidak dilaporkan tampil "?", total hanya tampil
 * kalau masuk + keluar keduanya dilaporkan, dan token berpikir hanya
 * tampil kalau provider melaporkannya (> 0). Null kalau tidak ada satu
 * pun angka yang dilaporkan — pemanggil menyembunyikan barisnya.
 */
object MeterTokenCaption {

    /**
     * Contoh: "Token AI: 120 token (↑ 100 · ↓ 20) · berpikir 15".
     * Kalau satu sisi tidak dilaporkan: "Token AI: ↑ ? · ↓ 20".
     */
    fun caption(promptTokens: Int?, completionTokens: Int?, thinkingTokens: Int?): String? {
        val prompt = promptTokens
        val completion = completionTokens
        val thinking = thinkingTokens
        val hasData = (prompt != null && prompt > 0) ||
            (completion != null && completion > 0) ||
            (thinking != null && thinking > 0)
        if (!hasData) return null
        val body = "↑ ${prompt?.toString() ?: "?"} · ↓ ${completion?.toString() ?: "?"}"
        val total = if (prompt != null && completion != null) {
            "${prompt + completion} token ($body)"
        } else {
            body
        }
        val thinkingPart = if (thinking != null && thinking > 0) " · berpikir $thinking" else ""
        return "Token AI: $total$thinkingPart"
    }
}
