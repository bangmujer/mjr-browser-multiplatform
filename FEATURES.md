# Features — MJR Browser (multiplatform) v0.8.5 (native)

Every feature below is implemented in the code. Anything not listed here is not in the app. Features marked **not ported yet** exist in the retired Flutter app (v0.3.0) but not in the native apps.

## Browser

- WebView on Android (system WebView), Windows (Chromium via CefSharp 156), Linux (CEF 120 via CefGlue, off-screen rendering) — same 23 shared JS files and the same 4 JS channels (`MjrLog` / `MjrMedia` / `MjrShare` / `MjrDevTools`) on all three: Windows binds them with CefSharp's JavaScript object repository, Linux with a V8 extension + process message (CefGlue has no message router), Android with `addJavascriptInterface`. No loopback bridge anywhere.
- Start page (v0.7.0): favorites grid (8 collapsed / "Lihat Semua"), 6 search engines (Google default), voice search, privacy card (distinct hosts in 7 days + adblock status — no fabricated blocked counts), reading section (first 4), recent (latest per host, top 4, relative day in id-ID), frequent (top 4 by visit count), recommended 8 curated sites. New tab = start page; closing the last tab resets to a fresh start page.
- Reading list (v0.7.0): save the current page (dedupe by URL), mark read, clear read, newest first; stored in `mjr-reading-list.json` (since v0.8.1; old `mdm-*.json` files are migrated automatically on first launch).
- Per-site zoom (v0.7.0): 50–200% in 10% steps, per host (exact → www-insensitive/subdomain match), applied live without reload + pinch-zoom viewport fix script.
- Print (v0.7.0): system print dialog (Windows `Print()`, Linux `CefBrowserHost.Print()`, Android `PrintManager`).
- Translate page in-place (v0.7.0, replaces the v0.6.0 proxy that opened translate.google.com): reads page text via JS, translates via the unofficial Google web endpoint (no key, replaceable), writes back via JS, "Tampilkan asli" restores without reload; 20 languages, auto-detect source.
- Browser tabs (v0.5.0, paritas iOS v1.1.20): one browser per tab (Windows: one `ChromiumWebBrowser` + one `BrowserBridge` per tab; Linux: one `CefBrowserView` per tab; Android: one WebView + `saveState`/`restoreState` per tab). Tab strip + "+" + "↩ reopen" button; Ctrl+T (new tab), Ctrl+W (close tab), Ctrl+Shift+T (reopen closed tab) on desktop; tab switcher dialog on Android. Last 10 closed tabs with a real URL can be reopened; start-page tabs are never recorded; closing the last tab resets it to a fresh start page. Media from a background tab never takes over the "Unduh video" button (active tab only). Android tabs are persisted across process death as id/title/URL/groupId/last-used in versioned `mjr-browser-tabs.json` (Batch C, port iOS saveTabs) and restored with a fresh reload; WebView state bundles are never written to disk and back/forward history is not restored. Incognito tabs are never persisted. Tabs untouched for 21+ days (other than the active tab) appear in an "Inactive" section of the switcher with reopen/close actions.
- Paged browser menu (Batch C, port iOS 1.2.68 pattern): "⋯" button opens a 5 columns × 4 rows grid (20/page, dots, last page borrows from the previous one when under 4 items) with every toolbar/tab action; the toolbar buttons themselves are unchanged.
- Keyboard shortcuts (v0.8.2, parity iOS Cmd+ → Ctrl+): one shared mapping (`Mjr.Core.KeyboardShortcuts` + Kotlin mirror) — Ctrl+T new tab, Ctrl+W close tab, Ctrl+Shift+T reopen closed tab, Ctrl+Shift+N incognito, Ctrl+N new download, Ctrl+R reload, Ctrl+Shift+R hard reload (no cache), Ctrl+L focus address bar, Ctrl+F find, Ctrl+D bookmark, Ctrl+P print, Ctrl+[ / Ctrl+] back/forward (also Alt+Left/Right), Ctrl+J downloads, Ctrl+, settings, Ctrl+-/=/0 zoom, Ctrl+1–5 switch tab, Ctrl+Alt+Left/Right prev/next tab, F12 / Ctrl+Shift+I/C DevTools. Windows catches them via CefSharp `IKeyboardHandler` when the page has focus (WPF `OnKeyDown` alone never sees page-focus keys) + `OnKeyDown` when a WPF control has focus; Linux via the Gtk window `KeyPressEvent` (off-screen rendering: keys arrive through Gtk first, so no `CefKeyboardHandler` — that would double-fire); Android external keyboards via `MainActivity.dispatchKeyEvent`.
- Gestures on Android (v0.8.2, parity iOS): edge swipe from the left/right screen edge for back/forward (48dp edge zone, 100dp swipe, horizontal-dominant), pull-to-refresh (`SwipeRefreshLayout`), reload button (tap = reload, long-press = hard reload), long-press back button = back-history picker, system back button = WebView go-back. Toggle in Tools → Settings → Gestures (default on, port of iOS `gestureEdgeSwipe`, stored in settings + backup). Pill swipe (Batch C, parity iOS): swipe left/right on the address pill switches tabs; only when the address bar is unfocused with no selection, never consuming touches — toggle in Tools → Settings (default on). Desktop has no edge-swipe gesture: touch navigation there is handled by Chromium itself; no sidebar shortcut (Cmd+Shift+B on Mac) — multiplatform desktop has no Floating Chrome sidebar.
- Tab groups + incognito (v0.6.0): named + colored tab groups (right-click / long-press a tab → "Pindah ke grup", "Grup baru…", "Kelola grup…"; Windows/Linux saved in settings, Android in settings JSON). Incognito tabs (desktop: separate request context without a cache path; Android: `LOAD_NO_CACHE` + cache cleared on exit — never recorded in closed tabs, no saved state; honest limit on Android: cookies are still shared with normal tabs because Android has one `CookieManager` per app).
- Reader mode (v0.6.0): extracts the article from the current page (`reader-extract.js`, readability-lite heuristic) into a reading dialog with word count.
- Find in page (v0.6.0): desktop Ctrl+F find bar with match count; Android find bar with `findAllAsync` + `FindListener` count.
- Per-site settings (v0.6.0): User-Agent (Default/Mobile/Desktop/Custom), images, JavaScript — applied on every navigation and after saving; Reset restores defaults.
- Safari-style collapsing bottom chrome: full bar (64px) collapses to a host pill (44px) on scroll down, expands on scroll up / top / address focus.
- Address pill (Via-style): tap the pill to open the address field with the whole URL selected.
- "Unduh link ini" sends the current page URL to the Unduh tab resolver.
- Floating DevTools + Media buttons that hide with the chrome on scroll down (v1.1.8).
- Lift script: keeps bottom bars, dialogs, and drawers reachable above the chrome; docked bottom sheets are never lifted (v1.1.11); MediaFire empty bars are not lifted; general hide guard refuses root containers and real-content containers (v1.1.10); Terabox video/player containers are never hidden (v1.1.12).
- Userscripts: Gallery Unlock (open the gallery instead of the camera for file inputs; optional JPEG ±1600px compression with EXIF stripped; picked files also stashed as `__mjrOriginalFiles` for the future meter reader), Auto Normal v13 (inspection form on 10.128.4.218 only: Normal options, routine values, 24/25 + 0-8 choosers, unbalance panel; "Baca meter" button stays hidden until a native meter bridge exists), AdBlock (element hiding), timer bypass (countdown overlays, Skip/Continue), Terabox cleanup + floating "Unduh di MJR Browser" button on Terabox share pages.
- Meter reading, Stage E1 (Batch E, Android only, honest stage): on the inspection host only, the "Baca meter" button now appears (native `MjrMeterOCR` bridge, attached/detached per page) and opens a native confirmation screen with the 3 phase values + AVG (AVG is shown/checked only, never filled); filling happens only after the user confirms, via `__mjrMeterFill` with exactly 3 format-rule strings (voltage = first 3 digits; current = leading zero stripped, dot accepted, >=3-digit integer part truncated for display/fill only; AVG check on full precision; 3-row displays skip the AVG check). No on-device OCR exists in this build — no RowNet model, no ML Kit text-recognition dependency, no accuracy claim; phase fields start empty for manual typing, with an optional on-tap AI fallback (Batch A AiClient, only a downscaled in-memory copy of the photo is sent). Camera capture is not available yet; the original evidence photo is never modified and the upload flow is untouched.
- Browser AI panel: ask about the current page (page text up to 4000 chars as context).
- Password autofill from the password manager; web forensics sheet (with live network recorder); page-source download; save page offline; WiFi file sharing.

## Downloads

- Link resolver: short links followed to the final URL, then the media resolved per service.
- YouTube: search (Video | Music), muxed streams (≤720p), audio-only; PoToken/BotGuard failures shown as a friendly error. Video-only streams (>720p) are offered as "Unduh + Gabung" — video + audio merged into one .mp4 (v0.6.0; desktop via ffmpeg, Android via MediaMuxer).
- Download categories (v0.6.0): Video/Music/Documents/Compressed/Programs/Images/Torrents/Other — filter in the Downloads table + shown in the detail pane/dialog.
- Checksum verification (v0.6.0): MD5/SHA-1/SHA-256 on the Tempel Link row (algorithm guessed from hex length); mismatch fails the job with a clear message.
- Download scheduler (v0.6.0): time window (including across midnight, e.g. 22:00–06:00); outside the window the queue waits, noted in the summary.
- Clipboard link watcher (v0.6.0): each detected link is offered once — fills the link box + status.
- Temp cleaner (v0.6.0): removes orphan `.part`/`.enc`/`.tmp`/`.segments` files, protecting live downloads.
- Archives: extract ZIP, TAR, TAR.GZ into a same-named subfolder (v0.6.0; hand-written TAR parser, zip-slip guard; TAR.BZ2 rejected with a clear message).
- MEGA: public file links + folder browsing (share-key decryption), AES-128-CTR decrypt, resume by restart.
- Terabox: share links, folder navigation, `ndus` login cookie for listing.
- Social (via Cobalt): Facebook, Instagram, Threads, X, TikTok.
- Cloud: Dropbox, Google Drive, MediaFire, PixelDrain, GoFile.
- Torrents: .torrent files + magnet links (DHT metadata on desktop via MonoTorrent; Android uses a hand-written client — magnets without trackers fail with a clear message, no DHT), peer download, pause/resume/stop.
- Debrid: Real-Debrid, AllDebrid, Premiumize, TorBox, Mega-Debrid (keys in secure storage).
- Archives: extract ZIP, TAR, TAR.GZ into a same-named subfolder (v0.6.0; hand-written TAR parser, zip-slip guard; TAR.BZ2 rejected with a clear message).
- Queue: max 3 concurrent downloads, pause/resume (HTTP Range), persistence across restarts, per-job progress + speed, clear completed.
- Downloads table (v0.5.0, paritas iOS v1.1.20; category filter added v0.6.0): filter Semua/Aktif/Antre/Jeda/Selesai/Gagal + category, search (title/URL/platform), sort Terbaru/Terlama/Nama A–Z/Terbesar; row (status icon, title + host•size, % + speed/status, progress bar); detail pane (desktop) or detail dialog (Android, tap a row); right-click / long-press menu (Pause, Resume, Retry, Open File, Show in Folder, Delete, "Ekstrak di sini" for archives); Pause All + Resume All. No "Verifying" status (Active = Downloading only); "Show in Folder" has no Android equivalent and is not shown there.
- Multi-connection: 8–60 parallel connections per file (default 32), empty segments retried once, falls back to 1 connection when the server ignores Range.
- Android foreground service: notification with progress + speed while downloading.

## History & Files

- History: title, service, size, date; share or delete (deletes the file too).
- My Files: browse the download folder (subfolders, search, sort by name/date/size), share, delete, open with the system app — via the "File Saya" section inside the History tab on Android; on desktop, "play" opens the file with the system app (no built-in player yet on desktop).

## Media & Music


- Player (mpv via media_kit): full-screen video or audio, seek slider, volume, previous/next, auto-advance, shuffle + repeat (off/all/one).
- Mini player bar above the tab bar while something plays.
- Music tab: audio files from history + the download folder, Spotify-style list, now-playing card, MP3 artwork (ID3v2 APIC).

## AI

- OpenAI-compatible chat (bring your own key + base URL + model; model list from `/v1/models`).
- Named AI providers (v0.8.3, Android only — desktop still uses the single OpenAI-compatible endpoint): Gemini (native `generateContent` API), ChatGPT, Claude (native Messages API, max 2048 tokens), Balitech (fixed `balitechsolution.com/v3` gateway), Meta API (fixed `api.meta.ai/v1`: Muse Ember 1.1/1.0, Wonder 1.0), and Custom (user base URL). Each provider has its own key in SecretStore and its own model; catalogs are copied from the iOS catalogs, any model id can still be typed manually, and "Muat daftar model" falls back to the catalog when the live list fails. Token usage (in/out + thinking tokens when the provider reports them) is shown per assistant message. Whisper video transcription still uses the Custom endpoint/key only.
- Sessions saved locally; one image/file attachment per question (photos downscaled to JPEG ≤1600px, EXIF stripped when compression is on; small text files included as text). On desktop the native apps send image attachments as-is (no resize); Android resizes to ≤1600px JPEG q85.
- Voice input (v0.6.0): desktop records the mic via ffmpeg (dshow on Windows, pulse then alsa on Linux) and transcribes via the same Whisper provider as chat — ffmpeg is not bundled, the UI refuses with an install message when it is missing; Android uses the system `SpeechRecognizer` (id-ID, needs microphone permission).
- Markdown answers (v0.6.0): assistant replies render as Markdown (headings, bold/italic/code/links, code blocks, lists, quotes, rules) — WPF inlines on Windows, Pango markup on Linux, `Html.fromHtml` on Android.
- Agent mode (v0.7.0, 26 tools — names aligned with iOS): toggle in the AI tab; the model may call tools for up to 5 rounds, each tool call asks the user first (Yes/No dialog). Tools: list_files, read_file, write_file, list_downloads, manage_download, add_download, list_tabs, open_url, get_page_text, fetch_url, app_info, close_tab, switch_tab, search_downloads, list_bookmarks, list_history, run_javascript, get_page_html, get_console_logs, get_network_requests, get_cookies, get_storage, get_page_info, list_api_requests, read_api_request, send_api_request. Cookie values are never sent to the model (names/domain/path/expiry only); API secrets are masked.
- Video + ZIP attachments (v0.6.0): video gives 3 key frames (0/30/60s) + a transcript of the first 90 seconds via Whisper; ZIP gives the text of its entries (max 100 KB/file, 500 KB total). One attachment per message; the first video frame is sent as the image, the transcript always as text.

## Tools

- Password manager: encrypted on-device, add/edit/delete/search, copy, generate 16-char passwords, browser autofill.
- QR scanner: camera (mobile) or image file (all platforms), URLs open in the browser. On desktop the native QR decode reads PNG files only (JPEG scan is Android-only).
- Web forensics: page info, HTTP headers, cookies, scripts, localStorage keys, fingerprint probes (canvas, WebGL, plugins, hardware) — plus a live recorder (fetch/XHR, WebSocket, crypto.subtle, EME/DRM, JWT, m3u8 keys), API endpoint grouping, storage snapshot + diff, secret scanning, HAR / cURL / JSON / HTML export.
- Intercept & breakpoint (v0.7.0): rules match page requests (intercept or breakpoint) — block, replace URL, set header, replace body, replace response; breakpoints pause fetch/XHR in a dialog where URL/headers/body can be edited (auto-continues after 60 s). Diff rekaman vs baseline (endpoints/tokens/cookies/crypto baru); laporan DRM (HTML) per host.
- API Tester (v0.7.0): saved HTTP requests (query/header pairs, Basic/Bearer/API-key auth, body, cookies on/off), send with 30 s timeout, pretty-printed JSON responses (sorted keys); secrets live in SecretStore, never in the JSON file.
- Remote Control LAN (v0.7.0): the file-sharing server also serves `/add?url=`, `/pause/<id>`, `/resume/<id>` (token or `Authorization: Bearer <token>`), so another device on the same WiFi can add and control downloads; dual-stack listener.
- Proxy & DNS (v0.7.0; Android WebView + internal clients v0.8.4-batch-B): HTTP/SOCKS5 proxy for CEF (applies at CEF start — restart the app); on Android the same setting is applied to WebView via ProxyController (HTTP and SOCKS5; no silent direct fallback if the proxy is unreachable) and to downloads, AI chat/model listing, Whisper, and API Tester; custom DNS field is stored only, not applied yet. Other internal clients (YouTube/Terabox/MEGA/cloud/Cobalt/debrid/torrent/link-resolver/translate/agent tools) still connect directly — next stage.
- DevTools (v0.7.0): custom MJR Browser DevTools (Console + REPL, inspect element, network, storage, page info) on all three platforms; plus the real Chromium DevTools on F12 / Ctrl+Shift+I (Windows/Linux only).
- Backup & Restore (v0.7.0): one passphrase-encrypted `.tgz` (same format as iOS v1.1.22, cross-platform compatible) — manifest + encrypted vault (passwords, debrid keys, Terabox `ndus`, AI key, API secrets) + 8 JSON data files + Downloads files (except `*.part`); restore always asks for the passphrase and reopens the backed-up tabs.
- WiFi file sharing: serve the Downloads folder over LAN (QR + URL, per-start pairing token).
- Save page offline: full page + resources as index.html + ZIP.
- Userscript manager: toggle built-in scripts, import .js files.
- Tools workspace (v0.5.0, paritas iOS v1.1.20; cards added v0.7.0): category sidebar (All/Downloads/Developer/Privacy/Network) + search + card grid — Video Grabber, Terabox, YouTube, MEGA, Debrid (pill "N/5 Key"), Diagnostic Log, QR Scan, AdBlock & Extensions, Passwords, File Sharing, API Tester, DevTools, Intercept, Remote Control, Proxy & DNS, Backup & Restore, Chrome Extensions, Widevine (DRM). Cards only link to destinations that exist (Music and Add Torrent have no destination here and are not shown). "Torrent dan Debrid masih eksperimental."
- Settings: connection count, Terabox `ndus` cookie, Cobalt instance, Debrid keys (5 services, v0.5.0), clear history.

## Desktop (Windows/Linux)

- Sidebar navigation (6 tabs: Browser, Unduhan, Riwayat, Musik, AI, Tools).
- Downloads / History / AI / Tools as full pages; the browser is the default tab.
- Per-platform themes: Android Material 3, Windows Fluent (approximation), Linux Adwaita (approximation).
- Chrome extensions (v0.7.0, desktop only): paste a Chrome Web Store URL or 32-letter ID — Chromium downloads and installs it in the background, auto-updates, active on next launch; Load Unpacked works immediately on Linux (via CefGlue) and on next launch on Windows (via `--load-extension`); manage enable/disable/uninstall in-app. Android WebView cannot run Chrome extensions at all.
- Widevine DRM (v0.7.0, desktop): Chromium downloads the CDM via the component updater; status view + "Pasang sekarang" (opens the EME test page). CDM is software (L3) on an unverified host — Verified Media Path services may refuse or cap quality. Android WebView already supports EME/Widevine natively.
