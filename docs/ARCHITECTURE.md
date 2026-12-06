# Architecture — MJR Browser (multiplatform)

How the three native apps are put together. For build instructions see [BUILDING.md](../BUILDING.md); for what the apps can do see [FEATURES.md](../FEATURES.md).

## At a glance

| | Android | Windows | Linux |
|---|---|---|---|
| Language | Kotlin | C# (.NET 8) | C# (.NET 8) |
| UI | Android Views + Material 3 | WPF (Fluent approximation) | GtkSharp, GTK 3 (Adwaita approximation) |
| Web engine | System WebView | Chromium 156 (CefSharp 156.0.300) | CEF 120 (CefGlue 120.6099.215, off-screen rendering) |
| Entry point | `android-native/app/src/main/kotlin/com/bangmujer/mjrbrowser/MainActivity.kt` | `native/src/Mjr.Windows/` | `native/src/Mjr.Linux/` |
| Core library | Kotlin port (same package) | `native/src/Mjr.Core/` | `native/src/Mjr.Core/` (shared with Windows) |

Windows and Linux share one C# core library (`Mjr.Core`). Android is a Kotlin port of the same feature set — same JSON file formats, same behavior where the platform allows it. iOS and macOS are a separate Swift app and are not built from this repository: [MJR Browser for iOS & macOS](https://github.com/bangmujer/mjr-browser-ios-macos).

Flutter was retired in v0.4.0 and removed from this repository. There is no shared Dart/Flutter code anymore.

## Shared browser JavaScript

All three apps inject the same 22 plain-JavaScript files from `native/shared-js/` into every page: collapsing chrome, lift script, media detection, AdBlock, timer bypass, Terabox helpers, userscripts, the forensic recorder, intercept rules, and the DevTools bridge. See [native/shared-js/README.md](../native/shared-js/README.md) for the file list.

The JS-to-native bridge has the same 4 channels on all three platforms — `MjrLog`, `MjrMedia`, `MjrShare`, `MjrDevTools` — bound differently per engine:

- **Windows:** CefSharp JavaScript object repository.
- **Linux:** CefGlue V8 extension + process messages (CefGlue has no message router).
- **Android:** `addJavascriptInterface`.

There is no loopback HTTP bridge anywhere.

## Download engine

- Queue: max 3 concurrent downloads, pause/resume via HTTP Range, persisted to `mjr_download_queue.json`.
- Multi-connection: 8–60 parallel connections per file (default 32), 1 MB segments, one retry per empty segment, single-connection fallback when the server ignores Range.
- History: `finallink_history.json` (max 200 entries).
- Resolvers (shared design, implemented per platform): YouTube (YoutubeExplode on .NET, Innertube HTTP on Kotlin), MEGA (hand-written AES-128-CTR), Terabox, torrents (MonoTorrent 2.0.7 on desktop; hand-written BitTorrent client on Android — no DHT), debrid (Real-Debrid, AllDebrid, Premiumize, TorBox, Mega-Debrid), Cobalt social links, cloud hosts, short-link unshortener (max 12 hops).
- Merge: video-only + audio → one .mp4 (desktop via system ffmpeg, not bundled; Android via MediaMuxer).

## Data files

All data files are local JSON in the app data folder (desktop) or app storage (Android). Since v0.8.1 they are named `mjr-*.json`; old `mdm-*.json` files are migrated automatically on first launch (contents unchanged).

| File | Contents |
|---|---|
| `mjr_download_queue.json` | Download queue (completed jobs are dropped on reload) |
| `finallink_history.json` | Download history |
| `mjr_settings.json` / SharedPreferences | Settings (connections, `ndus` cookie, Cobalt instance, toggles) |
| `mjr_ai_sessions.json` | AI chat sessions |
| `mjr-reading-list.json` | Reading list |
| `mjr-browser-tabs.json` | Tabs (desktop; Android tabs are in-memory only) |
| `mjr-intercept-rules.json` | Intercept rules |
| `mjr-api-requests.json` | Saved API Tester requests (secrets live in SecretStore, never in this file) |

Secrets (passwords, debrid keys, AI keys, API secrets) live in encrypted on-device storage, never in the JSON files: DPAPI on Windows, AES-256-GCM + local key file on Linux, EncryptedSharedPreferences on Android.

Backup & Restore packs a manifest + an encrypted vault (PBKDF2-HMAC-SHA256, 100k iterations + AES-GCM) + the JSON data files + Downloads files (except `*.part`) into one passphrase-encrypted `.tgz`. The format is compatible with the iOS app's v1.1.22 backup format.

## AI

OpenAI-compatible chat client (`AiClient`), sessions in `mjr_ai_sessions.json`, model list from `/v1/models`. Agent mode (`AiTools`, 26 tools, names aligned with iOS) runs up to 5 rounds; every tool call asks the user first. Cookie values are never sent to the model (names/domain/path/expiry only); API secrets are masked. Voice input transcribes via the same Whisper provider as chat (desktop: system ffmpeg mic capture; Android: system `SpeechRecognizer`).

## Tools

`PasswordStore` (encrypted, autofill), `QrCode` (QRCoder + ZXing on desktop; CameraX + ML Kit on Android), `ForensicStore` (live recorder + HAR/cURL/JSON/HTML export), `InterceptRule` (fetch/XHR intercept + breakpoints), `ApiTester`, `FileSharingServer` (raw TCP/ServerSocket HTTP, token-gated, traversal guard), `RemoteControl` (LAN `/add`, `/pause/<id>`, `/resume/<id>`), `ChromeExtensions` + `WidevineStatus` (desktop only), `UserscriptManager` (11 built-in toggles + custom `.js` import).

## Release pipeline

Every push to `main` runs `.github/workflows/build.yml`: three build jobs (Windows, Linux, Android) plus a publish job that reads the version from the `VERSION` file, builds the release body from `CHANGELOG.md` via `.github/scripts/make-release-body.sh`, and publishes the `v<version>` release and updates the rolling `latest` release. The three assets are always `MJRBrowser.apk`, `MJRBrowser-Windows-Setup.exe`, and `MJRBrowser-linux.deb`.

## What is not here

- **No media player.** Slice 4 is parked: the Music tab is a placeholder and My Files opens media with the system app.
- **No Chrome extensions on Android.** WebView has no extension API.
- **No Chrome Sync.** Google closed Sync access for third-party Chromium browsers in 2021.
- **Custom DNS is stored only**, not applied.
