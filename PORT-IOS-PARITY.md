# iOS feature parity — Android candidate

Base: multiplatform c4cb7c3; iOS b033d48. Integrated music/video players are excluded.

- Android: separate WebView private profiles, origin/site data removal, webpage-only PiP, AI welcome/project/image UI, package icon previews, proxy profiles, manual encrypted bookmark/reading-list/history sync. Sync requires encrypted secret storage and explicit user confirmation; no clipboard token export.
- Windows and Linux parity changes and automated CI workflow updates are deferred.

This is a candidate requiring Android device testing and full builds. Private profile and site deletion features require supported WebView versions; webpage PiP depends on platform and site support. Sync is additive (no deletion/background/settings/password sync); use a trusted endpoint and test data. AI image generation uses the configured provider, which may charge fees. APK/IPA icon previews fall back to generic icons. No production network tests were performed.
