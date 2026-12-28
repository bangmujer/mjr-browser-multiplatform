package com.bangmujer.mjrbrowser

import android.app.AlertDialog
import android.content.Context
import android.widget.Toast

/** Jalur bersama Tools dan menu browser: reload hanya setelah override selesai. */
object ProxyProfileActions {
    fun apply(context: Context, onApplied: () -> Unit) {
        val s = MjrSettings(context)
        ApiTesterSender.proxy = MjrProxy.resolveApiProxy(s.proxyEnabled, s.proxyHost, s.proxyPort, s.proxyType)
        WebViewProxy.apply(context) { applied, error ->
            if (applied) {
                Toast.makeText(context, "Proxy tersimpan dan diterapkan ke WebView.", Toast.LENGTH_SHORT).show()
                onApplied()
            } else {
                Toast.makeText(context, "Pengaturan tersimpan, tetapi proxy WebView gagal diterapkan: $error", Toast.LENGTH_LONG).show()
            }
        }
    }

    fun showQuickSwitch(context: Context, onApplied: () -> Unit) {
        val settings = MjrSettings(context)
        val profiles = settings.proxyProfiles
        val active = settings.activeProxy()
        val labels = listOf("Tanpa proxy MJR (pakai proxy sistem)") + profiles.map { it.label }
        val selected = if (!active.enabled) 0 else profiles.indexOfFirst { it.matches(active) }.let { if (it < 0) -1 else it + 1 }
        AlertDialog.Builder(context)
            .setTitle("Ganti proxy")
            .setSingleChoiceItems(labels.toTypedArray(), selected) { dialog, which ->
                settings.selectProxy(if (which == 0) null else profiles[which - 1])
                dialog.dismiss()
                apply(context, onApplied)
            }
            .setNeutralButton("Kelola profil") { _, _ -> manage(context, onApplied) }
            .setNegativeButton("Batal", null)
            .show()
    }

    private fun manage(context: Context, onApplied: () -> Unit) {
        val settings = MjrSettings(context)
        val active = settings.activeProxy()
        val panel = android.widget.LinearLayout(context).apply {
            orientation = android.widget.LinearLayout.VERTICAL
            setPadding(32, 16, 32, 16)
        }
        val host = android.widget.EditText(context).apply {
            hint = "Host proxy"; setText(active.host)
        }
        val port = android.widget.EditText(context).apply {
            hint = "Port"; inputType = android.text.InputType.TYPE_CLASS_NUMBER
            setText(active.port.toString())
        }
        val type = android.widget.Spinner(context).apply {
            adapter = android.widget.ArrayAdapter(context, android.R.layout.simple_spinner_dropdown_item, listOf("HTTP", "SOCKS5"))
            setSelection(if (active.type.equals("SOCKS5", true)) 1 else 0)
        }
        panel.addView(host); panel.addView(port); panel.addView(type)
        val saved = android.widget.Spinner(context)
        panel.addView(saved)
        fun refresh() {
            saved.adapter = android.widget.ArrayAdapter(context, android.R.layout.simple_spinner_dropdown_item, settings.proxyProfiles.map { it.label })
        }
        refresh()
        panel.addView(android.widget.Button(context).apply {
            text = "Hapus profil terpilih"
            setOnClickListener {
                val profile = settings.proxyProfiles.getOrNull(saved.selectedItemPosition) ?: return@setOnClickListener
                settings.proxyProfiles = settings.proxyProfiles.filterNot { it == profile }
                refresh()
            }
        })
        val dialog = AlertDialog.Builder(context)
            .setTitle("Kelola profil proxy")
            .setView(panel).setPositiveButton("Simpan profil", null)
            .setNegativeButton("Tutup", null).create()
        dialog.setOnShowListener {
            dialog.getButton(AlertDialog.BUTTON_POSITIVE).setOnClickListener {
                val p = ProxyProfile.create(host.text.toString(), port.text.toString().toIntOrNull() ?: 0,
                    if (type.selectedItemPosition == 1) "SOCKS5" else "HTTP")
                if (p == null) Toast.makeText(context, "Host/port tidak valid.", Toast.LENGTH_SHORT).show()
                else {
                    settings.proxyProfiles = settings.proxyProfiles + p
                    dialog.dismiss()
                    showQuickSwitch(context, onApplied)
                }
            }
        }
        dialog.show()
    }
}
