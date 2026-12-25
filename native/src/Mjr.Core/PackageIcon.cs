using System.IO.Compression;

namespace Mjr.Core;

/// Ikon aplikasi asli dari paket IPA/APK (port iOS v1.3.52): cari PNG
/// ikon terbesar di dalam zip. EXE: ikon tertanam tidak diekstrak di
/// Core (butuh API Windows) — pemanggil jatuh ke ikon generik.
public static class PackageIcon
{
    public static byte[]? TryExtractPng(string path)
    {
        var ext = Path.GetExtension(path).ToLowerInvariant();
        if (ext != ".ipa" && ext != ".apk") return null;
        try
        {
            using var zip = ZipFile.OpenRead(path);
            ZipArchiveEntry? best = null;
            foreach (var e in zip.Entries)
            {
                var n = e.FullName.ToLowerInvariant();
                if (!n.EndsWith(".png")) continue;
                var isIcon = n.Contains("appicon") || n.Contains("ic_launcher")
                    || n.Contains("/icon") || n.Contains("icon-") || n.Contains("icon@");
                if (!isIcon) continue;
                if (best == null || e.Length > best.Length) best = e;
            }
            if (best == null || best.Length == 0 || best.Length > 4_000_000) return null;
            using var ms = new MemoryStream();
            using var s = best.Open();
            s.CopyTo(ms);
            return ms.ToArray();
        }
        catch { return null; }
    }
}
