# Shared browser JS — MJR Browser native (Windows / Linux / Android)

These scripts are the browser power of MJR Browser, ported from the iOS implementation (`Sources/Browser/` in `mjr-browser-ios-macos`). They are plain JavaScript, so all three native apps inject the SAME files — no per-platform rewrite. These files are the source of truth: Windows and Linux copy them into the build output, Android copies them into generated assets at build time.

- **Windows (WPF + CefSharp):** inject via `ChromiumWebBrowser` +
  `EvaluateScriptAsync` / `ExecuteScriptAsync`, messages via
  `CefSharp.PostMessage` / `JavascriptObjectRepository`.
- **Linux (GtkSharp + CefGlue, off-screen rendering):** inject via
  `CefBrowserHost.ExecuteJavaScript`, messages via a V8 extension +
  process messages (CefGlue has no message router).
- **Android (Kotlin + WebView):** inject via `evaluateJavascript`,
  messages via `addJavascriptInterface` (`MjrLog`, `MjrMedia`, …).

## Files

22 files. All pass `node --check`.

| File | What it does |
|---|---|
| `lift.js` | Lifts bottom bars / dialogs above MJR Browser's chrome, collapses empty gaps, Liquid Glass 92vh dialogs. Placeholder `__CHROME_HEIGHT__`. |
| `gallery-unlock.js` | Forces `accept="image/*"` on file inputs so the gallery picker opens. Placeholder `__COMPRESS__`. |
| `media-detector.js` | Reports `<video>` / `<audio>` / media links via `MjrMedia`. |
| `hide-guard.js` | Shared guard helpers (`__mjrTextOf`, …) — also inlined at the top of `adblock.js` and `terabox-cleanup.js`. |
| `adblock.js` | Hides ads/promos, never hides real content (root / video / forms / >500 chars). |
| `timer-bypass.js` | Virtual clock / resolver / both + auto-click "Get Link". Placeholders `__TIMER_MODE__`, `__AUTO_GET_LINK__`. |
| `terabox-cleanup.js` | Cleans Terabox promos (Terabox hosts only). |
| `terabox-share-button.js` | Floating "Unduh di MJR Browser" button on Terabox share pages. |
| `terabox-stream.js` | Terabox stream without login (`__INITIAL_STATE__` + HMAC-SHA1). |
| `generic-stream.js` | Generic `.m3u8` / `.mp4` stream detection + inline player. |
| `forensic-recorder.js` | Records fetch/XHR/WebSocket/crypto/EME events. |
| `storage-snapshot.js` | Storage snapshot helper for forensics. |
| `collect-offline-page.js` | Collects the current page for offline saving. |
| `devtools-bridge.js` | DevTools bridge: wraps console + fetch/XHR and reports them via the `MjrDevTools` channel. |
| `devtools-inspect-start.js` | Tap-to-inspect: hover underlines an element, click reports it via `MjrDevTools`, then stops itself. Called on demand via eval. |
| `devtools-inspect-stop.js` | Stops inspect mode. |
| `devtools-pageinfo.js` | Page info: user agent, viewport, device pixel ratio, charset, title, navigation timing. |
| `devtools-resources.js` | Resource timing: last 200 resource entries. |
| `devtools-storage.js` | Storage dump: cookie + local/session storage (values truncated to 300 chars). |
| `intercept.js` | Intercept & breakpoint rules for fetch/XHR (block / replace URL / set header / replace body / replace response; breakpoints pause up to 60 s). Installed before `forensic-recorder.js`. |
| `pinch-zoom.js` | Pinch-zoom viewport fix: strips `user-scalable` / `maximum-scale` / `minimum-scale` from viewport meta tags. |
| `reader-extract.js` | Article extraction for reader mode (readability-lite heuristic); returns `{ title, text }` as JSON. |

## Editing

Edit the `.js` files directly — they are the source of truth. The old extraction script (`tools/extract-shared-js.py`, which pulled the scripts out of the Flutter Dart sources) was deleted with Flutter in v0.4.0; there is no regeneration step anymore.

## Placeholders

`__CHROME_HEIGHT__`, `__COMPRESS__`, `__TIMER_MODE__`,
`__AUTO_GET_LINK__` are replaced by the native bridge at injection time.
