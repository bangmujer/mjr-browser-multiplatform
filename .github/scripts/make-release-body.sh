#!/usr/bin/env bash
# make-release-body.sh — ringkas (instruksi Ruslim 2026-12-15:
# deskripsi halaman rilis jangan panjang). Body hanya: satu baris
# ringkasan, What's New/Improvements/Bug Fixes/Security dengan
# bullet dipotong kalimat pertama (maks ~160 karakter, maks 8 per
# seksi), Downloads, dan tautan Full Changelog + CHANGELOG.md.
# Detail lengkap tetap di CHANGELOG.md repo.
#
# Usage: make-release-body.sh <tag> <version> <prev_tag|-> <prerelease>
set -euo pipefail

TAG=${1:?tag required}
VERSION=${2:?version required}
PREV_TAG=${3:-"-"}
[ -z "$PREV_TAG" ] && PREV_TAG="-"
PRERELEASE=${4:-false}
REPO="bangmujer/mjr-browser-multiplatform"
BASE_URL="https://github.com/$REPO"

# Bullet satu seksi CHANGELOG versi ini, dipotong ringkas:
# buang penekanan **, ambil sampai titik pertama / 160 karakter.
changelog_bullets() {
  local section="$1"
  [ -f CHANGELOG.md ] || return 0
  awk -v ver="$VERSION" -v section="$section" '
    /^## / { in_ver = ($2 == ver); in_sub = 0; next }
    in_ver && /^### / { in_sub = ($2 == section); next }
    in_ver && in_sub && /^- / {
      line = $0
      gsub(/\*\*/, "", line)
      rest = substr(line, 43)
      dot = index(rest, ". ")
      if (dot > 0) line = substr(line, 1, 41 + dot) "."
      if (length(line) > 170) line = substr(line, 1, 167) "…"
      print line
      count++
      if (count >= 8) exit
    }
  ' CHANGELOG.md
}

release_assets() {
  # CI mengisi RELEASE_ASSETS dari isi dist/ (akurat sebelum rilis
  # dibuat; penting saat runner Windows saja).
  if [ -n "${RELEASE_ASSETS:-}" ]; then
    printf '%s\n' $RELEASE_ASSETS
    return 0
  fi
  if command -v gh >/dev/null 2>&1; then
    local list
    list=$(gh release view "$TAG" --json assets --jq '.assets[].name' 2>/dev/null || true)
    [ -n "$list" ] && { printf '%s\n' "$list"; return 0; }
  fi
  printf '%s\n' MJRBrowser.apk MJRBrowser-Windows-Setup.exe MJRBrowser-linux.deb
}

if [ "$PREV_TAG" != "-" ]; then
  if [ "$TAG" = "latest" ]; then
    COMPARE_URL="$BASE_URL/compare/$PREV_TAG...v$VERSION"
  else
    COMPARE_URL="$BASE_URL/compare/$PREV_TAG...$TAG"
  fi
else
  COMPARE_URL="$BASE_URL/commits/$TAG"
fi

{
  if [ "$TAG" = "latest" ]; then
    echo "Rolling release — build MJR Browser terbaru (saat ini v$VERSION). Rilis berversi: $BASE_URL/releases/tag/v$VERSION"
    echo
  fi
  echo "**MJR Browser v$VERSION** — browser + downloader untuk Android, Windows, dan Linux."
  echo
  if [ "$PRERELEASE" = "true" ]; then
    echo "> Pre-release: belum stabil, laporkan masalah di issue tracker."
    echo
  fi

  for pair in "Added:What's New" "Changed:Improvements" "Fixed:Bug Fixes" "Security:Security"; do
    section="${pair%%:*}"
    title="${pair##*:}"
    bullets=$(changelog_bullets "$section")
    if [ -n "$bullets" ]; then
      echo "## $title"
      echo
      printf '%s\n' "$bullets"
      echo
    fi
  done

  echo "## Downloads"
  echo
  while IFS= read -r asset; do
    case "$asset" in
      MJRBrowser.apk) echo "- Android: [MJRBrowser.apk]($BASE_URL/releases/download/$TAG/MJRBrowser.apk)" ;;
      MJRBrowser-Windows-Setup.exe) echo "- Windows: [MJRBrowser-Windows-Setup.exe]($BASE_URL/releases/download/$TAG/MJRBrowser-Windows-Setup.exe)" ;;
      MJRBrowser-linux.deb) echo "- Linux: [MJRBrowser-linux.deb]($BASE_URL/releases/download/$TAG/MJRBrowser-linux.deb)" ;;
    esac
  done <<EOF
$(release_assets)
EOF
  echo
  echo "Android 7+ • Windows 10+ x64 (installer unsigned) • Linux x64 .deb (GTK 3)."
  echo
  echo "Detail lengkap: [CHANGELOG.md]($BASE_URL/blob/main/CHANGELOG.md) • [Full Changelog]($COMPARE_URL)"
}
