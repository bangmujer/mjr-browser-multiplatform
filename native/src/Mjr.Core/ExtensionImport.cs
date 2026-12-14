using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace Mjr.Core;

/// <summary>
/// Impor WebExtension dari berkas .zip, .crx (CRX2/CRX3), atau folder
/// (port kemampuan iOS NativeExtensions; Windows memuatnya lewat flag
/// --load-extension saat start, sama seperti Load Unpacked existing).
///
/// Alur dua tahap supaya user melihat izin SEBELUM pasang:
///   1. Inspect*() — baca + validasi manifest.json saja, tanpa menulis
///      apa pun ke folder ekstensi.
///   2. Install() — ekstrak/salin ke folder ekstensi aplikasi; UI lalu
///      mendaftarkan path hasilnya ke MjrSettings.UnpackedExtensionPaths.
/// Ekstensi baru aktif sesudah app dibuka lagi (CefSharp 156 tidak
/// punya API LoadExtension) — UI wajib menyatakan itu apa adanya.
/// </summary>
public static class ExtensionImport
{
    /// <summary>Batas total isi arsip sesudah diekstrak.</summary>
    public const long MaxExtractedBytes = 200L * 1024 * 1024;
    /// <summary>Batas jumlah entri arsip.</summary>
    public const int MaxEntries = 5000;

    public enum SourceKind { Zip, Crx, Folder }

    /// <summary>Isi manifest.json yang ditampilkan ke user sebelum pasang.</summary>
    public sealed record ManifestInfo(
        string Name,
        string Version,
        int ManifestVersion,
        string Description,
        IReadOnlyList<string> Permissions,
        IReadOnlyList<string> HostPermissions,
        IReadOnlyList<string> OptionalPermissions,
        IReadOnlyList<string> Warnings);

    /// <summary>
    /// Hasil Inspect: siap ditampilkan untuk konfirmasi, lalu Install.
    /// ManifestPrefix = folder di dalam arsip yang berisi manifest.json
    /// ("" bila di akar, "nama-folder/" bila terbungkus satu folder).
    /// </summary>
    public sealed record PreparedImport(
        SourceKind Kind,
        string SourcePath,
        ManifestInfo Info,
        string ManifestPrefix);

    public sealed record ImportedExtension(
        string Path, string Name, string Version, int ManifestVersion);

    /// <summary>Folder ekstensi hasil impor di dalam folder data aplikasi.</summary>
    public static string ExtensionsRoot(string appDataFolder) =>
        Path.Combine(appDataFolder, "extensions");

    // ------------------------------------------------------------------
    // Inspect
    // ------------------------------------------------------------------

    /// <summary>Periksa berkas .zip atau .crx (dipilih dari ekstensi berkas).</summary>
    public static PreparedImport InspectFile(string path)
    {
        var ext = Path.GetExtension(path).ToLowerInvariant();
        return ext switch
        {
            ".zip" => InspectArchive(path, SourceKind.Zip, File.ReadAllBytes(path)),
            ".crx" => InspectArchive(path, SourceKind.Crx, StripCrxHeader(File.ReadAllBytes(path))),
            _ => throw new InvalidDataException(
                "Format tidak didukung — pilih berkas .zip atau .crx, atau impor dari folder."),
        };
    }

    /// <summary>Periksa folder ekstensi (harus berisi manifest.json di akarnya).</summary>
    public static PreparedImport InspectFolder(string dir)
    {
        var manifestPath = Path.Combine(dir, "manifest.json");
        if (!File.Exists(manifestPath))
            throw new InvalidDataException("Folder itu tidak berisi manifest.json di akarnya.");
        var info = ParseManifest(File.ReadAllText(manifestPath));
        return new PreparedImport(SourceKind.Folder, dir, info, "");
    }

    private static PreparedImport InspectArchive(string path, SourceKind kind, byte[] zipBytes)
    {
        using var ms = new MemoryStream(zipBytes);
        using var zip = new ZipArchive(ms, ZipArchiveMode.Read);
        ValidateEntries(zip);
        var manifestEntry = FindManifestEntry(zip)
            ?? throw new InvalidDataException(
                "Arsip tidak berisi manifest.json (di akar atau satu folder pembungkus).");
        var prefix = manifestEntry.FullName[..^"manifest.json".Length];
        string json;
        using (var reader = new StreamReader(manifestEntry.Open(), Encoding.UTF8))
            json = reader.ReadToEnd();
        return new PreparedImport(kind, path, ParseManifest(json), prefix);
    }

    /// <summary>
    /// Kupas header CRX dan kembalikan byte ZIP di dalamnya.
    /// CRX2: "Cr24" + versi(2) + panjang kunci publik + panjang tanda
    /// tangan + kunci + tanda tangan + zip.
    /// CRX3: "Cr24" + versi(3) + panjang header protobuf + header + zip.
    /// Tanda tangan TIDAK diverifikasi (sama seperti Load Unpacked:
    /// user memasang berkas pilihannya sendiri) — UI menyatakan ini.
    /// </summary>
    public static byte[] StripCrxHeader(byte[] crx)
    {
        if (crx.Length < 16 || crx[0] != (byte)'C' || crx[1] != (byte)'r'
            || crx[2] != (byte)'2' || crx[3] != (byte)'4')
            throw new InvalidDataException("Bukan berkas CRX yang valid (magic Cr24 tidak ada).");
        var version = BitConverter.ToUInt32(crx, 4);
        long zipOffset = version switch
        {
            2 => 16L + BitConverter.ToUInt32(crx, 8) + BitConverter.ToUInt32(crx, 12),
            3 => 12L + BitConverter.ToUInt32(crx, 8),
            _ => throw new InvalidDataException(
                $"Versi CRX {version} tidak didukung (hanya CRX2/CRX3)."),
        };
        if (zipOffset < 0 || zipOffset + 4 > crx.Length
            || crx[zipOffset] != (byte)'P' || crx[zipOffset + 1] != (byte)'K')
            throw new InvalidDataException("Isi CRX rusak — ZIP di dalamnya tidak ditemukan.");
        return crx[(int)zipOffset..];
    }

    /// <summary>manifest.json di akar, atau di satu-satunya folder pembungkus.</summary>
    private static ZipArchiveEntry? FindManifestEntry(ZipArchive zip)
    {
        var root = zip.Entries.FirstOrDefault(e =>
            e.FullName.Equals("manifest.json", StringComparison.OrdinalIgnoreCase));
        if (root != null) return root;
        var nested = zip.Entries.Where(e =>
        {
            var parts = e.FullName.Split('/');
            return parts.Length == 2
                && parts[1].Equals("manifest.json", StringComparison.OrdinalIgnoreCase);
        }).ToList();
        return nested.Count == 1 ? nested[0] : null;
    }

    /// <summary>Tolak entri yang keluar folder tujuan / arsip kegedean.</summary>
    private static void ValidateEntries(ZipArchive zip)
    {
        if (zip.Entries.Count > MaxEntries)
            throw new InvalidDataException(
                $"Arsip berisi {zip.Entries.Count} entri (batas {MaxEntries}).");
        long total = 0;
        foreach (var entry in zip.Entries)
        {
            var name = entry.FullName.Replace('\\', '/');
            if (name.StartsWith('/') || name.Split('/').Contains("..")
                || (name.Length > 1 && name[1] == ':'))
                throw new InvalidDataException(
                    $"Arsip berisi jalur berbahaya: {entry.FullName}");
            total += entry.Length;
            if (total > MaxExtractedBytes)
                throw new InvalidDataException(
                    $"Isi arsip melebihi batas {MaxExtractedBytes / (1024 * 1024)} MB.");
        }
    }

    // ------------------------------------------------------------------
    // Manifest
    // ------------------------------------------------------------------

    /// <summary>
    /// Baca + validasi manifest.json. Nama dan manifest_version wajib;
    /// sisanya jadi peringatan yang ditampilkan, bukan penolakan diam.
    /// </summary>
    public static ManifestInfo ParseManifest(string json)
    {
        JsonDocument doc;
        try { doc = JsonDocument.Parse(json); }
        catch (JsonException ex)
        {
            throw new InvalidDataException("manifest.json bukan JSON yang valid: " + ex.Message);
        }
        using (doc)
        {
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                throw new InvalidDataException("manifest.json harus berupa objek JSON.");
            var warnings = new List<string>();

            var name = GetString(root, "name");
            if (string.IsNullOrWhiteSpace(name))
                throw new InvalidDataException("manifest.json tidak punya \"name\".");
            if (name.StartsWith("__MSG_", StringComparison.Ordinal))
                warnings.Add("Nama ekstensi memakai pesan i18n (" + name
                    + ") — nama tampil sebenarnya ditentukan Chromium.");

            if (!root.TryGetProperty("manifest_version", out var mv)
                || mv.ValueKind != JsonValueKind.Number
                || !mv.TryGetInt32(out var manifestVersion))
                throw new InvalidDataException("manifest.json tidak punya \"manifest_version\".");
            if (manifestVersion is not (2 or 3))
                warnings.Add($"manifest_version {manifestVersion} tidak dikenal "
                    + "(Chromium mendukung 2 dan 3) — ekstensi mungkin ditolak saat dimuat.");
            if (manifestVersion == 2)
                warnings.Add("Manifest V2 sudah ditinggalkan Chromium — "
                    + "ekstensi mungkin tidak aktif di versi Chromium baru.");

            var version = GetString(root, "version") ?? "";
            if (version.Length == 0)
                warnings.Add("manifest.json tidak punya \"version\".");
            var description = GetString(root, "description") ?? "";
            if (description.StartsWith("__MSG_", StringComparison.Ordinal))
                description = "";

            var permissions = GetStringList(root, "permissions");
            // MV2: pola host tercampur di permissions; MV3: host_permissions.
            var hostPermissions = GetStringList(root, "host_permissions");
            if (manifestVersion == 2)
            {
                hostPermissions = permissions
                    .Where(p => p.Contains("://") || p == "<all_urls>").ToList();
                permissions = permissions.Except(hostPermissions).ToList();
            }
            var optional = GetStringList(root, "optional_permissions")
                .Concat(GetStringList(root, "optional_host_permissions")).ToList();

            return new ManifestInfo(name, version, manifestVersion, description,
                permissions, hostPermissions, optional, warnings);
        }
    }

    private static string? GetString(JsonElement root, string key) =>
        root.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String
            ? v.GetString() : null;

    private static List<string> GetStringList(JsonElement root, string key)
    {
        var list = new List<string>();
        if (root.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.Array)
            foreach (var item in v.EnumerateArray())
                if (item.ValueKind == JsonValueKind.String && item.GetString() is { } s)
                    list.Add(s);
        return list;
    }

    // ------------------------------------------------------------------
    // Install / daftar / hapus
    // ------------------------------------------------------------------

    /// <summary>
    /// Pasang hasil Inspect ke extensionsRoot/&lt;slug-nama-versi&gt;
    /// dan kembalikan path foldernya (untuk UnpackedExtensionPaths).
    /// Folder tujuan yang sudah ada diganti isinya (impor ulang = perbarui).
    /// </summary>
    public static string Install(PreparedImport prepared, string extensionsRoot)
    {
        Directory.CreateDirectory(extensionsRoot);
        var slug = Slugify(prepared.Info.Name)
            + (prepared.Info.Version.Length > 0 ? "-" + Slugify(prepared.Info.Version) : "");
        var dest = Path.Combine(extensionsRoot, slug);
        // Jaga-jaga slug kosong / tabrakan dengan berkas.
        if (slug.Length == 0 || File.Exists(dest))
            dest = Path.Combine(extensionsRoot, "ekstensi-" + Guid.NewGuid().ToString("N")[..8]);
        if (Directory.Exists(dest)) Directory.Delete(dest, recursive: true);
        Directory.CreateDirectory(dest);
        try
        {
            if (prepared.Kind == SourceKind.Folder)
                CopyDirectory(prepared.SourcePath, dest);
            else
            {
                var bytes = File.ReadAllBytes(prepared.SourcePath);
                var zipBytes = prepared.Kind == SourceKind.Crx
                    ? StripCrxHeader(bytes) : bytes;
                ExtractArchive(zipBytes, prepared.ManifestPrefix, dest);
            }
        }
        catch
        {
            try { Directory.Delete(dest, recursive: true); } catch { }
            throw;
        }
        if (!File.Exists(Path.Combine(dest, "manifest.json")))
        {
            try { Directory.Delete(dest, recursive: true); } catch { }
            throw new InvalidDataException("Hasil pasang tidak berisi manifest.json.");
        }
        return dest;
    }

    private static void ExtractArchive(byte[] zipBytes, string prefix, string dest)
    {
        using var ms = new MemoryStream(zipBytes);
        using var zip = new ZipArchive(ms, ZipArchiveMode.Read);
        ValidateEntries(zip);
        var destFull = Path.GetFullPath(dest) + Path.DirectorySeparatorChar;
        foreach (var entry in zip.Entries)
        {
            var name = entry.FullName.Replace('\\', '/');
            if (prefix.Length > 0)
            {
                if (!name.StartsWith(prefix, StringComparison.Ordinal)) continue;
                name = name[prefix.Length..];
            }
            if (name.Length == 0 || name.EndsWith('/')) continue;
            var target = Path.GetFullPath(Path.Combine(dest, name));
            if (!target.StartsWith(destFull, StringComparison.Ordinal))
                throw new InvalidDataException(
                    $"Arsip berisi jalur berbahaya: {entry.FullName}");
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            using var input = entry.Open();
            using var output = File.Create(target);
            input.CopyTo(output);
        }
    }

    private static void CopyDirectory(string source, string dest)
    {
        foreach (var dir in Directory.GetDirectories(source, "*", SearchOption.AllDirectories))
            Directory.CreateDirectory(Path.Combine(dest,
                Path.GetRelativePath(source, dir)));
        foreach (var file in Directory.GetFiles(source, "*", SearchOption.AllDirectories))
        {
            var target = Path.Combine(dest, Path.GetRelativePath(source, file));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target, overwrite: true);
        }
    }

    /// <summary>
    /// Ekstensi hasil impor yang ada di extensionsRoot (manifest terbaca).
    /// UI menggabungkannya dengan UnpackedExtensionPaths untuk status
    /// terdaftar; folder di luar root (Load Unpacked lama) tidak di sini.
    /// </summary>
    public static List<ImportedExtension> ListImported(string extensionsRoot)
    {
        var result = new List<ImportedExtension>();
        if (!Directory.Exists(extensionsRoot)) return result;
        foreach (var dir in Directory.GetDirectories(extensionsRoot))
        {
            var manifestPath = Path.Combine(dir, "manifest.json");
            if (!File.Exists(manifestPath)) continue;
            try
            {
                var info = ParseManifest(File.ReadAllText(manifestPath));
                result.Add(new ImportedExtension(
                    dir, info.Name, info.Version, info.ManifestVersion));
            }
            catch { /* manifest rusak — lewati, jangan gagalkan daftar */ }
        }
        return result.OrderBy(e => e.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>
    /// Hapus folder ekstensi hasil impor. Menolak path di luar
    /// extensionsRoot supaya tidak pernah menghapus folder user lain.
    /// UI tetap harus mencabut path dari UnpackedExtensionPaths.
    /// </summary>
    public static bool RemoveImported(string extensionsRoot, string path)
    {
        var rootFull = Path.GetFullPath(extensionsRoot) + Path.DirectorySeparatorChar;
        var pathFull = Path.GetFullPath(path);
        if (!pathFull.StartsWith(rootFull, StringComparison.Ordinal)) return false;
        if (!Directory.Exists(pathFull)) return false;
        Directory.Delete(pathFull, recursive: true);
        return true;
    }

    /// <summary>Nama folder aman dari nama ekstensi.</summary>
    public static string Slugify(string text)
    {
        var sb = new StringBuilder();
        foreach (var c in text.ToLowerInvariant())
        {
            if (char.IsAsciiLetterOrDigit(c)) sb.Append(c);
            else if (sb.Length > 0 && sb[^1] != '-') sb.Append('-');
            if (sb.Length >= 48) break;
        }
        return sb.ToString().Trim('-');
    }
}
