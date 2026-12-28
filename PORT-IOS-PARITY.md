# iOS browser parity — draft candidate

Base: multiplatform c4cb7c3; iOS b033d48. No integrated music or video player changes.

| Feature | Windows | Android | Linux |
|---|---|---|---|
| Proxy profiles / quick switch | CEF restart required | WebView override | CEF restart required |
| AI welcome, projects, image generation | Available | Available | Added |
| Site-specific data clearing | CDP active context | WebStorageCompat active profile | CDP active context |
| Encrypted MJR Sync | Version-aware bookmarks, reading list, history, theme | Same | Same |
| Separate private profile | Existing | WebView MULTI_PROFILE | Existing |
| Web-page PiP | Existing | Native Activity | CDP Chromium |
| APK/IPA icon | Existing | Added | Added |
| Advanced File Manager | Rename, folder favorites, safer editor/moves/trash | Favorites, create/rename/move, recoverable trash, image/text preview and ZIP | Same plus import and largest-file list |

## Verification and limits

- Candidate only. CI compile and unit tests must pass, then manual testing on each platform. No release/version bump or publish workflow changes.
- Android WebView profile and site deletion require a supported engine; actual OPFS isolation remains a device test. PiP depends on web page and CEF/WebView runtime.
- Manual sync requires explicit confirmation, a trusted HTTPS endpoint and passphrase. First sync merges; once a version is known, a newer remote version wins (iOS conflict semantics); otherwise local edits/deletions upload. Unknown server versions retain merge behavior; no background sync/password sync. Theme maps iOS camelCase identifiers to desktop variants. No token clipboard export. Linux secret storage is file-key encryption, not an OS vault. Production Worker interoperability remains to be tested against a temporary trusted account.
- File operations stay inside selected download root. No new media player. Platform-specific specialized editors, file locations, archive extraction, bulk operations and full iOS File Manager equivalence still require testing/work. Android moves are same-volume. Never overwrite another file silently; restored items receive unique names. Text editor limits UTF-8 size to 1 MiB.
- AI images call the configured provider (possible fees). Icons are best effort.
