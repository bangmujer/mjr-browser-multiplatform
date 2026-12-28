using System.IO;
using System.Text.Json;

namespace Mjr.Core;

/// <summary>
/// Favorit berkas File Saya (port WQFavorites iOS): daftar path
/// persisten JSON di folder data aplikasi. Path yang berkasnya
/// sudah hilang disaring saat dibaca.
/// </summary>
public static class FileFavorites
{
    /// <summary>Folder data; bisa ditimpa harness tes.</summary>
    public static string? BaseDirOverride { get; set; }

    private static string StoreFile => Path.Combine(
        BaseDirOverride ?? DownloadPaths.AppDataFolder,
        "mjr-file-favorites.json");

    private static readonly object Lock = new();
    private static StringComparer PathComparer => OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

    public static List<string> All()
    {
        lock (Lock)
        {
            var list = Load();
            var alive = list.Where(p => File.Exists(p) || Directory.Exists(p)).ToList();
            if (alive.Count != list.Count) Save(alive);
            return alive;
        }
    }

    public static bool Contains(string path)
    {
        lock (Lock) return Load().Contains(path, PathComparer);
    }

    /// <summary>Toggle; mengembalikan keadaan sesudahnya (true = favorit).</summary>
    public static bool Toggle(string path)
    {
        lock (Lock)
        {
            var list = Load();
            var existing = list.FirstOrDefault(
                p => PathComparer.Equals(p, path));
            if (existing != null)
            {
                list.Remove(existing);
                Save(list);
                return false;
            }
            list.Insert(0, path);
            Save(list);
            return true;
        }
    }

    private static List<string> Load()
    {
        try
        {
            if (!File.Exists(StoreFile)) return [];
            return JsonSerializer.Deserialize<List<string>>(
                File.ReadAllText(StoreFile)) ?? [];
        }
        catch
        {
            return [];
        }
    }

    private static void Save(List<string> list)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(StoreFile)!);
            File.WriteAllText(StoreFile, JsonSerializer.Serialize(list));
        }
        catch
        {
            // Favorit gagal disimpan tidak boleh menggagalkan UI.
        }
    }
}

/// <summary>Satu entri Baru Dihapus.</summary>
public sealed record TrashedItem(
    string StoredName, string OriginalPath, DateTime DeletedAt, bool IsDirectory)
{
    public string DisplayName => Path.GetFileName(OriginalPath);
}

/// <summary>
/// Recently Deleted File Saya: hapus = pindah ke folder sampah
/// aplikasi (folder data/RecentlyDeleted) + indeks JSON path asal,
/// bisa dipulihkan atau dihapus permanen. Bukan Recycle Bin Windows.
/// </summary>
public static class RecentlyDeleted
{
    /// <summary>Folder data; bisa ditimpa harness tes.</summary>
    public static string? BaseDirOverride { get; set; }

    private static string BaseDir => BaseDirOverride ?? DownloadPaths.AppDataFolder;
    private static string TrashDir => Path.Combine(BaseDir, "RecentlyDeleted");
    private static string IndexFile => Path.Combine(BaseDir, "mjr-recently-deleted.json");

    private static readonly object Lock = new();

    public static List<TrashedItem> List()
    {
        lock (Lock)
        {
            var items = Load();
            var alive = items
                .Where(i => ValidStoredName(i.StoredName) && (File.Exists(StoredPath(i)) || Directory.Exists(StoredPath(i))))
                .OrderByDescending(i => i.DeletedAt)
                .ToList();
            if (alive.Count != items.Count) Save(alive);
            return alive;
        }
    }

    private static bool ValidStoredName(string name) => !string.IsNullOrWhiteSpace(name)
        && name is not "." and not ".." && name.IndexOfAny(new[] { '/', '\\' }) < 0 && Path.GetFileName(name) == name;
    private static string StoredPath(TrashedItem item)
    {
        if (!ValidStoredName(item.StoredName)) throw new IOException("Indeks Baru Dihapus tidak valid.");
        return Path.Combine(TrashDir, item.StoredName);
    }

    /// <summary>Pindah berkas/folder ke sampah. Null bila berhasil.</summary>
    public static string? MoveToTrash(string path)
    {
        lock (Lock)
        {
            try
            {
                Directory.CreateDirectory(TrashDir);
                var isDir = Directory.Exists(path);
                if (!isDir && !File.Exists(path)) return "Berkas tidak ditemukan.";
                var stored = DateTime.UtcNow.Ticks + "-" + Path.GetFileName(path);
                var dest = Path.Combine(TrashDir, stored);
                var items = Load();
                var record = new TrashedItem(stored, path, DateTime.Now, isDir);
                items.Insert(0, record);
                Save(items);
                try { MoveAny(path, dest); }
                catch { if (!File.Exists(dest) && !Directory.Exists(dest)) { items.Remove(record); Save(items); } throw; }
                return null;
            }
            catch (Exception ex)
            {
                return ex.Message;
            }
        }
    }

    /// <summary>Pulihkan ke path asal (nama unik bila sudah ada). Null bila berhasil.</summary>
    public static string? Restore(TrashedItem item)
    {
        lock (Lock)
        {
            try
            {
                var src = StoredPath(item);
                var dest = item.OriginalPath;
                var parent = Path.GetDirectoryName(dest);
                if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);
                if (File.Exists(dest) || Directory.Exists(dest))
                    dest = UniqueSibling(dest);
                MoveAny(src, dest);
                var items = Load();
                items.RemoveAll(i => i.StoredName == item.StoredName);
                Save(items);
                return null;
            }
            catch (Exception ex)
            {
                return ex.Message;
            }
        }
    }

    public static string? DeletePermanent(TrashedItem item)
    {
        lock (Lock)
        {
            try
            {
                var src = StoredPath(item);
                if (Directory.Exists(src)) Directory.Delete(src, recursive: true);
                else if (File.Exists(src)) File.Delete(src);
                var items = Load();
                items.RemoveAll(i => i.StoredName == item.StoredName);
                Save(items);
                return null;
            }
            catch (Exception ex)
            {
                return ex.Message;
            }
        }
    }

    public static void Empty()
    {
        foreach (var item in List()) DeletePermanent(item);
    }

    internal static void MoveAny(string src, string dest)
    {
        try
        {
            if (Directory.Exists(src)) Directory.Move(src, dest);
            else File.Move(src, dest);
        }
        catch (IOException)
        {
            // Beda volume: salin lalu hapus.
            var temp = dest + ".mjr-copy-" + Guid.NewGuid().ToString("N");
            try
            {
                if (Directory.Exists(src))
                {
                    CopyDirectory(src, temp);
                    Directory.Move(temp, dest);
                    Directory.Delete(src, recursive: true);
                }
                else
                {
                    File.Copy(src, temp);
                    File.Move(temp, dest);
                    File.Delete(src);
                }
            }
            finally
            {
                if (Directory.Exists(temp)) Directory.Delete(temp, recursive: true);
                else if (File.Exists(temp)) File.Delete(temp);
            }
        }
    }

    private static void CopyDirectory(string src, string dest)
    {
        if ((File.GetAttributes(src) & FileAttributes.ReparsePoint) != 0)
            throw new IOException("Tautan simbolik tidak didukung.");
        Directory.CreateDirectory(dest);
        foreach (var file in Directory.GetFiles(src))
        {
            if ((File.GetAttributes(file) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Tautan simbolik tidak didukung.");
            File.Copy(file, Path.Combine(dest, Path.GetFileName(file)));
        }
        foreach (var dir in Directory.GetDirectories(src))
            CopyDirectory(dir, Path.Combine(dest, Path.GetFileName(dir)));
    }

    public static string UniqueSibling(string path)
    {
        var dir = Path.GetDirectoryName(path) ?? "";
        var name = Path.GetFileNameWithoutExtension(path);
        var ext = Path.GetExtension(path);
        var n = 1;
        string candidate;
        do
        {
            candidate = Path.Combine(dir, name + " (" + (++n) + ")" + ext);
        }
        while (File.Exists(candidate) || Directory.Exists(candidate));
        return candidate;
    }

    private static List<TrashedItem> Load()
    {
        try
        {
            if (!File.Exists(IndexFile)) return [];
            return JsonSerializer.Deserialize<List<TrashedItem>>(
                File.ReadAllText(IndexFile)) ?? [];
        }
        catch
        {
            return [];
        }
    }

    private static void Save(List<TrashedItem> items)
    {
        Directory.CreateDirectory(BaseDir);
        var temp = IndexFile + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temp, JsonSerializer.Serialize(items));
            if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(temp, UnixFileMode.UserRead | UnixFileMode.UserWrite);
            File.Move(temp, IndexFile, overwrite: true);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}

/// <summary>Pindah berkas/folder antar folder (File Saya).</summary>
public static class FileMove
{
    /// <summary>
    /// Pindah src ke folder destDir. Nama bentrok → nama unik
    /// "nama (2).ext". Mengembalikan path tujuan, atau null + error.
    /// </summary>
    public static string? Move(string src, string destDir, out string? error)
    {
        error = null;
        try
        {
            var isDir = Directory.Exists(src);
            if (!isDir && !File.Exists(src))
            {
                error = "Berkas tidak ditemukan.";
                return null;
            }
            Directory.CreateDirectory(destDir);
            var destFull = Path.GetFullPath(destDir);
            var srcFull = Path.GetFullPath(src);
            if (isDir && (destFull + Path.DirectorySeparatorChar)
                    .StartsWith(srcFull + Path.DirectorySeparatorChar,
                        StringComparison.OrdinalIgnoreCase))
            {
                error = "Folder tidak bisa dipindah ke dalam dirinya sendiri.";
                return null;
            }
            if (string.Equals(Path.GetDirectoryName(srcFull), destFull,
                    StringComparison.OrdinalIgnoreCase))
            {
                error = "Berkas sudah berada di folder itu.";
                return null;
            }
            var dest = Path.Combine(destDir, Path.GetFileName(src));
            if (File.Exists(dest) || Directory.Exists(dest))
                dest = RecentlyDeleted.UniqueSibling(dest);
            RecentlyDeleted.MoveAny(src, dest);
            return dest;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return null;
        }
    }
}
