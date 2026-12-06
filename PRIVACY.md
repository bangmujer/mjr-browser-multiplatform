# Privacy & Security — MJR Browser (multiplatform)

## What stays on your device

- **Download history** — a local JSON file in the app documents folder (`finallink_history.json`). Never uploaded.
- **Settings** — desktop: a local JSON file (`mjr_settings.json` in the app data folder); Android: SharedPreferences. Connection count, Terabox `ndus` cookie, Cobalt instance, browser toggles, userscript toggles.
- **Download queue** — a local JSON file (`mjr_download_queue.json`); completed jobs are dropped on reload.
- **AI sessions** — a local JSON file (`mjr_ai_sessions.json`).
- **File rename (v0.8.1)** — data files are now named `mjr-*.json`; old `mdm-*.json` files are migrated automatically on first launch (contents unchanged).
- **Passwords** — encrypted on-device (desktop: DPAPI on Windows, AES-256-GCM + local key file on Linux; Android: EncryptedSharedPreferences). Never sent anywhere except to the website you autofill, in your own browser.
- **API keys** (AI, debrid) — same encrypted store as passwords. Sent only to the provider you configured, for your own requests.
- **Downloaded files** — local, in the download folder. The app never uploads them.

## Network

- The app only contacts services you download from (YouTube, MEGA, Terabox, Cobalt instance, cloud hosts, torrent trackers/peers, debrid services) — plus your own AI provider, if you configure one.
- No analytics, no tracking, no ads SDK, no crash reporting.

## Permissions

- **Android** (see `android-native/app/src/main/AndroidManifest.xml`): internet, network state, foreground service (download notification), post notifications, camera (QR scan; camera hardware is optional), microphone (voice input, requested at first use), storage (Android 9 and older only, `WRITE_EXTERNAL_STORAGE` max SDK 28).
- **Desktop:** internet only (plus file access to the download folder).

## Notes

- The Terabox `ndus` cookie is a session credential for your own Terabox account. Treat it like a password; it is stored locally and sent only to Terabox.
- Debrid and AI keys are yours; the app never shares them with anyone else.
