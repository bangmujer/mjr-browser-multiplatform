# MJR Browser — Sistem Desain

Redesain profesional per platform (arahan Ruslim 2026-12-15). Prinsip:
human-crafted, native per platform, fungsional sebelum dekoratif,
tanpa pola AI generik (glassmorphism berlebihan, gradien acak,
kartu di dalam kartu, bayangan glow, emoji sebagai ikon).

## Ikon
- Ikon vektor (Path/SVG) di lingkaran pastel, gaya halaman Perkakas
  iOS: latar pastel lembut + glyph berwarna satu aksen.
- Palet terbatas: biru #2563EB/#DBEAFE, teal #0D9488/#CCFBF1,
  merah #DC2626/#FEE2E2, amber #D97706/#FEF3C7, hijau #16A34A/#DCFCE7,
  indigo #4F46E5/#E0E7FF, ungu #7C3AED/#EDE9FE, netral #374151/#E5E7EB.
- Windows: `MjrDesign.PastelIcon` (Mjr.Windows/MjrDesign.cs).

## Per platform
- **Windows (desktop)**: sidebar navigasi, toolbar pil H1, tabel rapat
  untuk Unduhan/Riwayat, panel berdampingan Musik/AI, grid Tools
  ikon pastel. Tipografi Segoe UI, permukaan netral, aksen teal
  hanya untuk interaksi bermakna.
- **Linux (desktop)**: headerbar Adwaita/GTK, sidebar sempit, list
  rows native, ikon pastel yang sama. Bukan tampilan mobile.
- **Android (mobile)**: bottom navigation, FAB, kartu sentuh besar,
  artwork penuh Musik, grid Tools ikon pastel 3 kolom.

## Token
- Spasi kelipatan 4 (4/8/12/16/24). Radius selektif: kartu 14,
  lingkaran ikon penuh, tombol 8 (desktop) / pil (mobile).
- Bayangan hanya untuk kedalaman nyata. Separator tipis 1px.
- Light/dark mengikuti sistem di semua platform.
