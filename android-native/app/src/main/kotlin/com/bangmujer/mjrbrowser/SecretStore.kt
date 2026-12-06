package com.bangmujer.mjrbrowser

import android.content.Context
import android.content.SharedPreferences
import java.io.File
import androidx.security.crypto.EncryptedSharedPreferences
import androidx.security.crypto.MasterKeys

/**
 * Penyimpanan rahasia (slice 5): kata sandi + kunci API AI di
 * EncryptedSharedPreferences (AES-256-GCM, kunci di AndroidKeyStore).
 * Kalau init terenkripsi gagal (mis. KeyStore rusak), jatuh ke
 * SharedPreferences biasa — rahasia tetap tersimpan, tapi tidak
 * terenkripsi (ditandai lewat [encrypted] = false).
 */
object SecretStore {
    private var prefs: SharedPreferences? = null
    private var ready = false
    var encrypted: Boolean = false
        private set

    /** Nama kunci lama v0.8.0 → baru (dipakai saat migrasi sekali jalan). */
    private val LEGACY_KEY_NAMES = mapOf(
        "mdm_ai_key" to "mjr_ai_key",
        "mdm_passwords_v1" to "mjr_passwords_v1"
    )

    @Synchronized
    fun init(context: Context) {
        if (ready) return
        prefs = try {
            // security-crypto 1.0.0 (stabil): MasterKeys + alias string.
            // MasterKey.Builder baru ada di 1.1.0-alpha — sengaja tidak
            // dipakai (alpha di manajer kata sandi).
            val masterKeyAlias = MasterKeys.getOrCreate(MasterKeys.AES256_GCM_SPEC)
            val p = EncryptedSharedPreferences.create(
                "mjr_secrets", masterKeyAlias, context,
                EncryptedSharedPreferences.PrefKeyEncryptionScheme.AES256_SIV,
                EncryptedSharedPreferences.PrefValueEncryptionScheme.AES256_GCM)
            encrypted = true
            migrateLegacySecrets(context, p)
            p
        } catch (e: Exception) {
            encrypted = false
            val p = context.getSharedPreferences("mjr_secrets_plain", Context.MODE_PRIVATE)
            migrateLegacySecrets(context, p)
            p
        }
        ready = true
    }

    /**
     * Migrasi sekali jalan dari SecretStore v0.8.0 (file "mdm_secrets" /
     * "mdm_secrets_plain"): salin semua entri ke file baru (nama kunci
     * lama dipetakan ke nama baru), lalu hapus file lama. Idempotent —
     * nilai yang sudah ada di file baru tidak ditimpa.
     */
    private fun migrateLegacySecrets(context: Context, target: SharedPreferences) {
        copyLegacySecretsFile(context, target, "mdm_secrets", encrypted = true)
        copyLegacySecretsFile(context, target, "mdm_secrets_plain", encrypted = false)
    }

    private fun copyLegacySecretsFile(
        context: Context,
        target: SharedPreferences,
        legacyName: String,
        encrypted: Boolean
    ) {
        try {
            val legacyXml = File(context.applicationInfo.dataDir, "shared_prefs/$legacyName.xml")
            if (!legacyXml.exists()) return
            val legacy: SharedPreferences = if (encrypted) {
                val masterKeyAlias = MasterKeys.getOrCreate(MasterKeys.AES256_GCM_SPEC)
                EncryptedSharedPreferences.create(
                    legacyName, masterKeyAlias, context,
                    EncryptedSharedPreferences.PrefKeyEncryptionScheme.AES256_SIV,
                    EncryptedSharedPreferences.PrefValueEncryptionScheme.AES256_GCM)
            } else {
                context.getSharedPreferences(legacyName, Context.MODE_PRIVATE)
            }
            val edit = target.edit()
            var moved = false
            for ((k, v) in legacy.all) {
                if (v !is String) continue
                val newKey = LEGACY_KEY_NAMES[k] ?: k
                if (target.contains(newKey)) continue
                edit.putString(newKey, v)
                moved = true
            }
            if (moved) edit.apply()
            try { context.deleteSharedPreferences(legacyName) } catch (_: Exception) { }
        } catch (_: Exception) { }
    }

    fun get(key: String): String? = try { prefs?.getString(key, null) } catch (e: Exception) { null }

    fun set(key: String, value: String) {
        try { prefs?.edit()?.putString(key, value)?.apply() } catch (e: Exception) { }
    }

    fun delete(key: String) {
        try { prefs?.edit()?.remove(key)?.apply() } catch (e: Exception) { }
    }
}
