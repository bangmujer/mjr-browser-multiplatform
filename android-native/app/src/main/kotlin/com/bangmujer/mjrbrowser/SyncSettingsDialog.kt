package com.bangmujer.mjrbrowser

import android.app.Activity
import android.app.AlertDialog
import android.content.Context
import android.text.InputType
import android.widget.EditText
import android.widget.LinearLayout
import android.widget.ScrollView
import android.widget.TextView

/** Manual opt-in sync. Never display or copy the saved token. */
object SyncSettingsDialog {
    fun show(activity: Activity) {
        val app = activity.applicationContext
        if (!SecretStore.encrypted) {
            AlertDialog.Builder(activity).setTitle("MJR Sync")
                .setMessage("Penyimpanan aman perangkat belum tersedia. Sync dinonaktifkan agar token tidak disimpan tanpa enkripsi.")
                .setPositiveButton("Tutup", null).show()
            return
        }
        val panel = LinearLayout(activity).apply {
            orientation = LinearLayout.VERTICAL
            setPadding(32, 16, 32, 16)
        }
        val prefs = app.getSharedPreferences("mjr_sync", Context.MODE_PRIVATE)
        val endpoint = EditText(activity).apply {
            hint = "Endpoint HTTPS milikmu"
            setText(prefs.getString("endpoint", MjrSync.defaultEndpoint))
            inputType = InputType.TYPE_CLASS_TEXT or InputType.TYPE_TEXT_VARIATION_URI
        }
        fun secret(label: String) = EditText(activity).apply {
            hint = label
            inputType = InputType.TYPE_CLASS_TEXT or InputType.TYPE_TEXT_VARIATION_PASSWORD
        }
        val token = secret("Token pairing (opsional)")
        val pass = secret("Passphrase, minimal 8 karakter")
        val status = TextView(activity).apply {
            text = "Sync manual mengirim bookmark, daftar bacaan, riwayat dan tema terenkripsi ke endpoint di atas. Sync pertama menggabungkan data; berikutnya versi remote terbaru menang. Masukkan token akun dari perangkat tepercaya."
        }
        panel.addView(status); panel.addView(endpoint); panel.addView(token); panel.addView(pass)
        val dialog = AlertDialog.Builder(activity)
            .setTitle("MJR Sync")
            .setView(ScrollView(activity).apply { addView(panel) })
            .setPositiveButton("Setuju & sync sekarang", null)
            .setNegativeButton("Tutup", null).create()
        dialog.setOnShowListener {
            val button = dialog.getButton(AlertDialog.BUTTON_POSITIVE)
            button.setOnClickListener {
                val ep = endpoint.text.toString()
                val tk = token.text.toString().trim()
                val pw = pass.text.toString()
                if (pw.length < 8) {
                    status.text = "Passphrase minimal 8 karakter."
                    return@setOnClickListener
                }
                button.isEnabled = false
                status.text = "Menyinkronkan data terenkripsi…"
                Thread {
                    val result = runCatching { MjrSync.run(app, ep, tk, pw) }
                    activity.runOnUiThread {
                        if (dialog.isShowing && !activity.isFinishing) {
                            button.isEnabled = true
                            status.text = if (result.isSuccess) "Sync selesai." else "Sync gagal. Periksa endpoint, token, passphrase, dan koneksi."
                            if (result.isSuccess) { token.setText(""); pass.setText(""); MjrSync.applyTheme(app) }
                        }
                    }
                }.start()
            }
        }
        dialog.show()
    }
}
