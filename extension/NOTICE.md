# NOTICE — Attribution

This folder (`extension/`) is a modified copy of the browser extension
from the upstream project:

- Upstream project: Mister Download Manager
- Upstream repository: https://github.com/anefzaoui/misterdownloadmanager
- Upstream folder copied: `extension/` (branch `main`, copied 2026-12-13)
- Upstream licence: GNU General Public License v3 (GPLv3).
  The upstream `LICENSE` file contains the full licence text; see
  https://github.com/anefzaoui/misterdownloadmanager/blob/main/LICENSE

## What was changed (rebrand only)

Only the following string-level changes were made to the copied files;
no other behaviour of the extension's JavaScript was changed:

- Native-messaging host name:
  `com.misterdownloadmanager.host` → `com.mjrbrowser.host`.
- Extension name/description in the `en` and `id` locales:
  "Mister Download Manager" → "MJR Browser".
- Manifests (`manifest.json`, `manifest.firefox.json`,
  `manifest.safari.json`): `version` → `0.1.0` and `homepage_url` →
  https://github.com/bangmujer/mjr-browser-multiplatform
  (added to the Safari variant, which had none).
- The upstream public key field (`key`) was REMOVED from
  `manifest.json`. It must never be carried over: it belongs to the
  upstream extension.
- Help / download / store URLs that pointed at
  misterdownloadmanager.com, addons.mozilla.org (the upstream listing)
  or the Chrome Web Store (the upstream listing) now point at the
  MJR Browser repository README instead. No store listing is claimed.
- A small number of user-visible fallback strings in `video.js`
  (shown only when no locale string is available) were renamed from
  "Mister Download Manager"/"MDM" to "MJR Browser".

## What was NOT changed

All other files are byte-identical copies of the upstream files,
including the other 50 locales (which still use the upstream wording
and fall back to `en` for the extension name/description), the icons,
the comments in the JavaScript sources, and the upstream author's
GitHub Sponsors link in `popup.js` (left untouched; see README.md).

## Licence of this modified copy

This modified copy is likewise distributed under the GNU General
Public License v3 (GPLv3), as required for a work based on the
upstream program. The full GPLv3 text is in the upstream repository's
`LICENSE` file linked above. Modified-version notices required by
GPLv3 section 5 are in this file and in `README.md` in this folder.
