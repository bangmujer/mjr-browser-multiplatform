# iOS browser parity — draft candidate

Base: multiplatform c4cb7c3; iOS b033d48. Integrated music/video players are excluded.

| Feature | Windows | Android | Linux |
|---|---|---|---|
| Proxy profiles / quick switch | CEF restart required | WebView override | CEF restart required |
| AI welcome, projects, image generation | Available | Available | Added |
| Site-specific data deletion | CDP active context | WebStorageCompat active profile | CDP active context |
| Encrypted MJR Sync | Version-aware bookmarks, reading list, history, theme | Same | Same |
| Separate private profile | Existing | WebView MULTI_PROFILE | Existing |
| Web-page PiP | Existing | Native Activity | CDP Chromium |
| APK/IPA icon | Existing | Added | Added |
| Advanced File Manager | File rename/duplicate/ZIP extraction, folder favorites; existing read-only file viewers | Favorites, create/rename/move/duplicate, recoverable trash, preview/editor, import, search, largest, hex, read-only SQLite, ZIP | Same with read-only plist; GTK UI |

## Limits and verification
- Candidate; do not release until builds and manual device tests pass. No version bump or release-workflow modifications.
- Android WebView isolation and site deletion require supported APIs; OPFS, privacy lifetime and CEF/web PiP need device verification.
- Manual sync: explicit confirmation with trusted HTTPS endpoint/passphrase. First sync merges; later newer remote versions win (iOS conflict semantics); otherwise local edits/deletions upload. Unknown versions use merge. No background/password sync. Theme identifier mapping only; Linux uses GTK theme, not the full iOS palette. No token clipboard export. Linux secret storage is file-key encryption, not an OS vault. Test against non-production data before production use.
- File ops are scoped to the download root; symlinks are skipped. ZIP entry count and output limits; no traversal or silent overwrites. Android moves require same filesystem. File editing is UTF-8, up to 1 MiB. Specialized editors are read-only, Android binary plist and full iOS DB editing, backups, bulk actions and other system file locations are not yet equivalent. Android recursive search scans up to 15,000 entries. No integrated media playback.
- AI images use configured provider and may cost money. Package icons are best-effort.
- CI: compile + targeted unit tests across all three platforms. Runtime UI/device tests still pending.
