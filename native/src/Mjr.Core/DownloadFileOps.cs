using System.Text;

namespace Mjr.Core;

/// <summary>Guard user-selected local file operations; never follow symbolic links or traverse outside the chosen root.</summary>
public static class DownloadFileOps
{
    private static StringComparison Comparison => OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    public static bool IsInside(string root, string path, bool allowRoot = false)
    {
        try { RequireInside(root, path, allowRoot); return true; }
        catch { return false; }
    }

    public static string RequireInside(string root, string path, bool allowRoot = false)
    {
        var basePath = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        var full = Path.GetFullPath(path);
        var prefix = Path.EndsInDirectorySeparator(basePath) ? basePath : basePath + Path.DirectorySeparatorChar;
        if (string.Equals(full, basePath, Comparison))
        {
            if (!allowRoot) throw new IOException("Folder root tidak dapat diubah.");
            return full;
        }
        if (!full.StartsWith(prefix, Comparison)) throw new IOException("Path di luar folder unduhan.");
        for (var current = full; !string.Equals(current, basePath, Comparison); current = Path.GetDirectoryName(current)!)
        {
            try
            {
                if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("Tautan simbolik tidak didukung.");
            }
            catch (FileNotFoundException) { }
            catch (DirectoryNotFoundException) { }
        }
        return full;
    }

    public static string Child(string root, string parent, string name)
    {
        name = name.Trim();
        if (name.Length == 0 || name is "." or ".." || name.Contains('/') || name.Contains('\\') ||
            name.Any(c => char.IsControl(c) || Path.GetInvalidFileNameChars().Contains(c)))
            throw new IOException("Nama file tidak valid.");
        return RequireInside(root, Path.Combine(RequireInside(root, parent, true), name));
    }

    public static void Rename(string root, string path, string name)
    {
        var source = RequireInside(root, path);
        var destination = Child(root, Path.GetDirectoryName(source)!, name);
        if (File.Exists(destination) || Directory.Exists(destination)) throw new IOException("Nama sudah digunakan.");
        bool wasFavorite = FileFavorites.Contains(source);
        if (Directory.Exists(source)) Directory.Move(source, destination);
        else File.Move(source, destination);
        if (wasFavorite) { FileFavorites.Toggle(source); if (!FileFavorites.Contains(destination)) FileFavorites.Toggle(destination); }
    }

    public static void Move(string root, string path, string folder)
    {
        var source = RequireInside(root, path);
        var dest = RequireInside(root, folder, true);
        if (string.Equals(source, dest, Comparison) || dest.StartsWith(source + Path.DirectorySeparatorChar, Comparison))
            throw new IOException("Folder tidak bisa dipindah ke dirinya sendiri.");
        // Existing FileMove supports cross-volume moves; reject symbolic links anywhere in subtree first.
        EnsureTreeSafe(root, source);
        var wasFavorite = FileFavorites.Contains(source);
        var moved = FileMove.Move(source, dest, out var error);
        if (moved == null) throw new IOException(error ?? "Pindah gagal.");
        if (wasFavorite) { FileFavorites.Toggle(source); if (!FileFavorites.Contains(moved)) FileFavorites.Toggle(moved); }
    }

    public static void EnsureTreeSafe(string root, string path)
    {
        var checkedPath = RequireInside(root, path);
        if (!Directory.Exists(checkedPath)) return;
        foreach (var child in Directory.EnumerateFileSystemEntries(checkedPath))
            EnsureTreeSafe(root, child);
    }

    public static void Trash(string root, string path)
    {
        EnsureTreeSafe(root, path);
        var error = RecentlyDeleted.MoveToTrash(RequireInside(root, path));
        if (error != null) throw new IOException(error);
    }

    public static string ReadText(string root, string path)
    {
        path = RequireInside(root, path);
        if (new FileInfo(path).Length > 1024 * 1024) throw new IOException("Editor hanya untuk teks UTF-8 hingga 1 MB.");
        var text = new UTF8Encoding(false, true).GetString(File.ReadAllBytes(path));
        if (text.Contains('\0')) throw new IOException("Bukan file teks.");
        return text;
    }

    public static void SaveText(string root, string path, string original, string updated)
    {
        path = RequireInside(root, path);
        if (ReadText(root, path) != original) throw new IOException("File berubah; buka ulang editor.");
        var encoding = new UTF8Encoding(false, true);
        if (updated.Contains('\0') || encoding.GetByteCount(updated) > 1024 * 1024)
            throw new IOException("Teks tidak valid atau terlalu besar.");
        var temp = Child(root, Path.GetDirectoryName(path)!, ".mjr-edit-" + Guid.NewGuid().ToString("N"));
        try
        {
            File.WriteAllText(temp, updated, encoding);
            // Preserve the original file's local access mode before atomic replacement.
            if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(temp, File.GetUnixFileMode(path));
            File.Move(temp, path, overwrite: true);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    public static string Duplicate(string root, string path)
    {
        var source = RequireInside(root, path);
        EnsureTreeSafe(root, source);
        var dest = RecentlyDeleted.UniqueSibling(source);
        RequireInside(root, dest);
        var temp = Child(root, Path.GetDirectoryName(dest)!, ".mjr-copy-" + Guid.NewGuid().ToString("N"));
        try
        {
            if (File.Exists(source)) { File.Copy(source, temp); File.Move(temp, dest); }
            else
            {
                Directory.CreateDirectory(temp);
                void CopyTree(string from, string to)
                {
                    foreach (var child in Directory.EnumerateFileSystemEntries(from))
                    {
                        RequireInside(root, child);
                        var next = Path.Combine(to, Path.GetFileName(child));
                        if (Directory.Exists(child)) { Directory.CreateDirectory(next); CopyTree(child, next); }
                        else File.Copy(child, next);
                    }
                }
                CopyTree(source, temp);
                Directory.Move(temp, dest);
            }
            return dest;
        }
        finally
        {
            if (Directory.Exists(temp)) Directory.Delete(temp, true);
            else if (File.Exists(temp)) File.Delete(temp);
        }
    }

    public static string ExtractZip(string root, string path)
    {
        path = RequireInside(root, path);
        var parent = Path.GetDirectoryName(path)!;
        var name = Path.GetFileNameWithoutExtension(path) + " - extracted";
        var destination = Child(root, parent, name);
        if (Directory.Exists(destination) || File.Exists(destination)) destination = RecentlyDeleted.UniqueSibling(destination);
        var temp = Child(root, parent, ".mjr-extract-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temp);
        try
        {
            using var zip = System.IO.Compression.ZipFile.OpenRead(path);
            if (zip.Entries.Count > 10000) throw new IOException("Arsip memiliki terlalu banyak entri.");
            long written = 0;
            var buffer = new byte[65536];
            foreach (var entry in zip.Entries)
            {
                var relative = entry.FullName.Replace('\\', '/');
                if (string.IsNullOrWhiteSpace(relative) || relative.StartsWith('/') ||
                    relative.Contains(':') || relative.Split('/').Any(p => p is "." or ".."))
                    throw new IOException("Arsip berisi path yang tidak aman.");
                var target = RequireInside(temp, Path.Combine(temp, relative));
                if (relative.EndsWith('/')) { Directory.CreateDirectory(target); continue; }
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                using var input = entry.Open();
                using var output = new FileStream(target, FileMode.CreateNew);
                int count;
                while ((count = input.Read(buffer, 0, buffer.Length)) != 0)
                {
                    written += count;
                    if (written > 1024L * 1024 * 1024) throw new IOException("Batas ekstraksi 1 GB tercapai.");
                    output.Write(buffer, 0, count);
                }
            }
            Directory.Move(temp, destination);
            return destination;
        }
        finally { if (Directory.Exists(temp)) Directory.Delete(temp, true); }
    }

    public static IEnumerable<FileInfo> WalkFiles(string root)
    {
        var stack = new Stack<string>();
        stack.Push(RequireInside(root, root, true));
        while (stack.TryPop(out var dir))
        {
            FileSystemInfo[] children;
            try { children = new DirectoryInfo(dir).GetFileSystemInfos(); }
            catch { continue; }
            foreach (var item in children)
            {
                if (!IsInside(root, item.FullName)) continue;
                if (item is FileInfo file) yield return file;
                else if (item is DirectoryInfo) stack.Push(item.FullName);
            }
        }
    }
}
