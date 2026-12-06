# Screenshots — MJR Browser (multiplatform)

No screenshots are bundled in this repository yet. This file lists the screens to capture so the README can show real application screenshots instead of placeholders.

## How to capture

- Capture the real app running on each platform — never mockups, stock images, or screenshots from another app.
- Prefer a clean state: default theme, no personal data (no real passwords, API keys, download history, or browsing history visible).
- Save captures under `docs/screenshots/<platform>/` as PNG, named as listed below.
- Keep each image under ~500 KB (scale or compress; do not crop away the UI chrome that identifies the screen).
- Desktop captures: 1280×800 or wider. Android captures: device screenshot at native resolution, portrait.

## Screens to capture (2–4 for the README)

| # | Screen | File | Why it matters |
|---|---|---|---|
| 1 | Browser tab with collapsing chrome + address pill (desktop, Windows or Linux) | `docs/screenshots/windows/browser.png` or `docs/screenshots/linux/browser.png` | The main screen — browser, tabs, bottom chrome |
| 2 | Downloads table with an active download (desktop) | `docs/screenshots/windows/downloads.png` or `docs/screenshots/linux/downloads.png` | The download manager — the app's core feature |
| 3 | Browser tab on Android (phone) | `docs/screenshots/android/browser.png` | The Android app — tabs, address pill, bottom navigation |
| 4 | Tools workspace card grid (desktop) | `docs/screenshots/windows/tools.png` or `docs/screenshots/linux/tools.png` | The tools surface — passwords, forensics, API Tester, DevTools |

## Optional additional captures

- AI tab with a chat session (`docs/screenshots/<platform>/ai.png`).
- Start page with favorites and search (`docs/screenshots/<platform>/start-page.png`).
- File manager / My Files (`docs/screenshots/<platform>/files.png`).
- Chrome DevTools open on F12 (desktop, `docs/screenshots/<platform>/devtools.png`).

## After capturing

1. Add the files under `docs/screenshots/`.
2. Add a Screenshots section to `README.md` with 2–4 of the images above (desktop browser + downloads, Android browser, Tools workspace), each with descriptive alt text.
3. Remove this note from the README once the images are in place; keep this file as the capture checklist.
