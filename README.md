<p align="center">
  <img src="native/installer/linux/mjr-browser.png" width="128" alt="MJR Browser icon">
</p>

<h1 align="center">MJR Browser</h1>

<p align="center">A browser and download manager for Android, Windows, and Linux.<br>Native apps, one shared core — the multiplatform counterpart to <a href="https://github.com/bangmujer/mjr-browser-ios-macos">MJR Browser for iOS &amp; macOS</a>.</p>

<p align="center">
  <a href="https://github.com/bangmujer/mjr-browser-multiplatform/actions/workflows/build.yml"><img src="https://github.com/bangmujer/mjr-browser-multiplatform/actions/workflows/build.yml/badge.svg" alt="Build status"></a>
  <a href="LICENSE"><img src="https://img.shields.io/badge/license-GPL--3.0-blue" alt="License: GPL-3.0"></a>
</p>

## Overview

MJR Browser is a browser with a download manager, built natively for each platform: **Android** (Kotlin + system WebView), **Windows** (C# WPF + Chromium via CefSharp), and **Linux** (C# GtkSharp + CEF via CefGlue). Windows and Linux share one C# core library; Android is a Kotlin port of the same features. iOS and macOS are not built here — they have their own Swift app in [MJR Browser for iOS & macOS](https://github.com/bangmujer/mjr-browser-ios-macos).

Paste a link and download it: YouTube, MEGA, Terabox, Facebook / Instagram / Threads / X / TikTok (via Cobalt), Dropbox, Google Drive, MediaFire, PixelDrain, GoFile, short links, torrents, debrid services, and direct files. Downloads run in a queue with pause and resume, up to 3 at once, each split into 8–60 parallel connections.

The Flutter port was retired in v0.4.0 and removed from this repository. The native apps are the release now.

## Screenshots

No screenshots are bundled in this repository yet. The screens to capture, with target sizes, are listed in [docs/SCREENSHOTS.md](docs/SCREENSHOTS.md).

## Features

### Browser

- Full web browser on every platform: system WebView on Android, Chromium 156 on Windows, CEF 120 on Linux (off-screen rendering).
- Tabs with reopen-closed-tab, tab groups, and incognito tabs; a native start page with favorites, search engines, reading list, recent and frequent sites.
- Reader mode, find in page, per-site zoom (50–200%), per-site settings (User-Agent, images, JavaScript), in-place page translation (20 languages), print.
- Userscripts: Gallery Unlock, AdBlock (element hiding), timer bypass, Terabox cleanup and share button. The same 22 shared scripts run on all three platforms (`native/shared-js/`).
- Safari-style collapsing bottom chrome, address pill, floating DevTools and media buttons.

### Downloads

- Link resolver for YouTube, MEGA (files and folders), Terabox, torrents (.torrent and magnet), 5 debrid services, Cobalt social links, cloud hosts, short links, and direct files.
- Queue with pause/resume and persistence, multi-connection downloads, download categories, MD5/SHA-1/SHA-256 checksum verification, download scheduler, clipboard link watcher, ZIP/TAR extraction.
- YouTube search (Video | Music) with muxed streams (≤720p) and audio-only; video-only streams above 720p are offered as "Download + Merge" into one .mp4 (desktop needs ffmpeg installed; Android merges with MediaMuxer).
- Downloads table with filter, search, sort, detail view, and Pause All / Resume All.

### History & Files

- Download history with share and delete; a full file manager for the download folder (subfolders, search, sort, open, share, delete, WiFi share).
- No built-in media player yet: files open with the system app. The Music tab is a placeholder.

### AI

- OpenAI-compatible chat (bring your own key, base URL, and model), saved sessions, one attachment per question, voice input, Markdown replies, and an agent mode with 26 tools. Each tool call asks first.
- No AI provider is bundled; the AI tab needs your own OpenAI-compatible base URL and API key.

### Tools

- Password manager (encrypted on-device, browser autofill), QR scanner, web forensics (headers, cookies, scripts, localStorage, fingerprint probes, live network recorder, HAR / cURL / JSON / HTML export), page-source download, userscript manager, save page offline, WiFi file sharing.
- API Tester, request intercept and breakpoints, Remote Control over LAN, HTTP/SOCKS5 proxy, Backup & Restore (passphrase-encrypted `.tgz`, cross-platform compatible with the iOS app), Chrome extensions and Widevine on desktop.
- Custom MJR Browser DevTools (Console, inspect element, network, storage, page info) on all three platforms, plus real Chromium DevTools on F12 / Ctrl+Shift+I (Windows and Linux only).

See [FEATURES.md](FEATURES.md) for the full list, and [LIMITATIONS.md](LIMITATIONS.md) for honest limits.

## Platform Compatibility

| Platform | Engine | Minimum version | Install |
|---|---|---|---|
| Android | System WebView | Android 7.0 (API 24) | APK (`MJRBrowser.apk`, debug-signed) |
| Windows | Chromium 156 (CefSharp) | Windows 10, 64-bit (x64) | Setup (`MJRBrowser-Windows-Setup.exe`, unsigned) |
| Linux | CEF 120 (CefGlue) | 64-bit (x64), Debian/Ubuntu | `.deb` (`MJRBrowser-linux.deb`) |

Platform differences that matter:

- **Chrome extensions** work on desktop only (Web Store install + Load Unpacked). Android WebView cannot run them — use userscripts (`.js`) there instead.
- **Widevine DRM** works on desktop (software L3; Verified Media Path services may refuse or cap quality). Android WebView supports EME/Widevine natively.
- **Chrome Sync / Google account login** is not possible on any platform (Google closed Sync access for third-party Chromium browsers in 2021).
- **Custom DNS** is stored only, not applied yet. The HTTP/SOCKS5 proxy works on desktop (applies at CEF start; restart the app).
- **Android tabs** are in-memory only (not persisted across process death). Android incognito tabs share cookies with normal tabs (one `CookieManager` per app).

## Installation

Download from the [Releases page](https://github.com/bangmujer/mjr-browser-multiplatform/releases). Every push to `main` publishes the same three files in the versioned release (for example `v0.8.0`) and in the rolling [`latest` release](https://github.com/bangmujer/mjr-browser-multiplatform/releases/tag/latest).

- **Android:** download the APK, allow install from unknown sources, install.
- **Windows:** run the installer and follow the wizard. SmartScreen may warn because the installer is unsigned.
- **Linux:** `sudo dpkg -i MJRBrowser-linux.deb` (Debian/Ubuntu). GTK 3 and the CEF system libraries are pulled in automatically by the package.

Upgrade notes:

- **Android does not upgrade in place from v0.7.0 or earlier.** The application ID changed in v0.8.0 (`com.bangmujer.mjrbrowser`), so Android treats it as a different app. Move your data with Backup &amp; Restore (create a `.tgz` in v0.7.0, restore it in v0.8.0), then remove the old app.
- **Windows upgrades in place** (the installer ID is unchanged).
- **Linux:** the new `mjr-browser` package can sit alongside the old `misterdownloadmanager` package. Remove the old one with `sudo apt remove misterdownloadmanager` after moving over. Desktop data folders keep their old names on purpose, so settings, downloads, and extensions carry over.

## Releases

Each version is published twice: a **versioned release** (for example `v0.8.0`) that never changes, and a rolling **`latest`** release that always holds the newest build. Both carry the same three files: Android APK, Windows Setup, and Linux `.deb`. See [CHANGELOG.md](CHANGELOG.md) for what changed in each version.

## Development

Prerequisites: .NET SDK 8.0, JDK 17 + Android SDK (platform-tools, android-35/36, build-tools 35/36). No Flutter.

```sh
dotnet build native/Mjr.sln -c Release

# Windows publish (self-contained win-x64) + installer
dotnet publish native/src/Mjr.Windows/Mjr.Windows.csproj -c Release -r win-x64 --self-contained true -o publish-windows-native
iscc native/installer/windows/installer.iss   # needs Inno Setup

# Linux publish (self-contained linux-x64) + .deb
dotnet publish native/src/Mjr.Linux/Mjr.Linux.csproj -c Release -r linux-x64 --self-contained true -o publish-linux-native
bash native/installer/linux/build-deb.sh publish-linux-native "$(cat VERSION | tr -d '[:space:]')"

# Android (run one Gradle build at a time)
cd android-native && bash gradlew assembleDebug   # app/build/outputs/apk/debug/app-debug.apk
```

Full instructions, including tests and the release process, are in [BUILDING.md](BUILDING.md). CI builds all three native apps on every push to `main` and publishes the `v<version>` and `latest` releases (version from the `VERSION` file).

## Privacy & Security

Download history, settings, the download queue, and AI sessions live in local JSON files on your device and are never uploaded. Passwords, debrid keys, and API keys live in encrypted on-device storage (DPAPI on Windows, AES-256-GCM + local key file on Linux, EncryptedSharedPreferences on Android) and are sent only to the provider you configured, for your own requests.

The app contacts only the services you download from (plus your own AI provider, if you configure one). No analytics, no tracking, no ads SDK, no crash reporting. Details: [PRIVACY.md](PRIVACY.md).

## Documentation

- [CHANGELOG.md](CHANGELOG.md) — what changed in each version
- [FEATURES.md](FEATURES.md) — full feature list
- [BUILDING.md](BUILDING.md) — build instructions
- [ARCHITECTURE.md](docs/ARCHITECTURE.md) — how the three apps are put together
- [LIMITATIONS.md](LIMITATIONS.md) — known limits
- [PRIVACY.md](PRIVACY.md) — privacy and security
- [SCREENSHOTS.md](docs/SCREENSHOTS.md) — screens to capture

## License & Credits

GPL-3.0 — see [LICENSE](LICENSE). A port of [MJR Browser for iOS & macOS](https://github.com/bangmujer/mjr-browser-ios-macos) by Bang Mujer, itself a reimplementation of the GPL-3.0 [Mister Download Manager](https://github.com/anefzaoui/misterdownloadmanager).

YouTube via [YoutubeExplode](https://github.com/Tyrrrz/YoutubeExplode) (.NET) + Innertube HTTP (Kotlin), torrents via [MonoTorrent](https://github.com/mono/MonoTorrent) (C#) + a hand-written BitTorrent client (Kotlin), social downloads via [Cobalt](https://cobalt.tools/).

---

Maintained by Bang Mujer — MJR LABS.
