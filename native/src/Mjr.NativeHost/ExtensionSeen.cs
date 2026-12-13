namespace Mjr.NativeHost;

/// <summary>
/// Penanda "ekstensi sudah menjangkau host": file <c>extension-seen</c>
/// berisi satu baris per browser, "browser\tversi". Port mark_seen /
/// seen / seen_browsers upstream (crates/ipc/src/extension.rs), dengan
/// lokasi file MJR (<see cref="HostConstants.SeenFilePath"/>).
///
/// Semantik upstream dipertahankan persis, termasuk dua kekhasannya:
/// (1) bila file sudah ada dan browser kosong ATAU pasangan
/// (browser, versi) sudah tercatat, tidak ada penulisan ulang;
/// (2) file lama yang hanya berisi nama browser (tanpa tab/versi)
/// dibaca sebagai (browser, ""). Penulisan dilakukan atomik
/// (file temp + pindah) — perbaikan kecil yang tidak mengubah isi
/// akhir — supaya file tidak setengah tertulis bila host mati.
/// Semua kegagalan I/O ditelan: penanda yang gagal ditulis tidak
/// boleh menggagalkan jawaban host.
/// </summary>
public static class ExtensionSeen
{
    /// <summary>ID ekstensi Chromium: 32 huruf a–p (meniru valid_id upstream). Dipakai validasi saja; ID ekstensi MJR BELUM ditetapkan dan TIDAK ditebak di sini.</summary>
    public static bool ValidId(string? id) =>
        id != null && id.Length == 32 && id.All(c => c is >= 'a' and <= 'p');

    /// <summary>Parse isi file extension-seen (meniru parse_seen upstream).</summary>
    public static List<(string Browser, string Version)> ParseSeen(string? text)
    {
        var result = new List<(string, string)>();
        if (string.IsNullOrEmpty(text)) return result;

        foreach (var line in text.Split('\n'))
        {
            var trimmedLine = line.TrimEnd('\r');
            if (string.IsNullOrWhiteSpace(trimmedLine)) continue;
            var tab = trimmedLine.IndexOf('\t');
            if (tab >= 0)
            {
                result.Add((trimmedLine[..tab], trimmedLine[(tab + 1)..]));
            }
            else
            {
                result.Add((trimmedLine, string.Empty));
            }
        }

        return result;
    }

    /// <summary>Apakah ada browser yang sudah menjangkau host (file ada).</summary>
    public static bool Seen(string? dataFolder = null)
    {
        try
        {
            var file = SeenPath(dataFolder);
            return File.Exists(file);
        }
        catch
        {
            return false;
        }
    }

    /// <summary>Browser yang sudah menjangkau host beserta versinya.</summary>
    public static List<(string Browser, string Version)> SeenBrowsers(string? dataFolder = null)
    {
        try
        {
            var file = SeenPath(dataFolder);
            if (!File.Exists(file)) return new List<(string, string)>();
            return ParseSeen(File.ReadAllText(file));
        }
        catch
        {
            return new List<(string, string)>();
        }
    }

    /// <summary>
    /// Tandai browser ini sudah menjangkau host (meniru mark_seen).
    /// Folder data default = <see cref="HostConstants.DataFolder"/>;
    /// parameter dataFolder dipakai pengujian (folder temp).
    /// </summary>
    public static void MarkSeen(string browser, string version, string? dataFolder = null)
    {
        try
        {
            var folder = dataFolder ?? HostConstants.DataFolder;
            var file = Path.Combine(folder, HostConstants.SeenFileName);

            var known = File.Exists(file) ? File.ReadAllText(file) : null;
            var lines = ParseSeen(known);
            var entry = (browser, version);

            if (known != null && (browser.Length == 0 || lines.Contains(entry)))
            {
                return;
            }

            lines.RemoveAll(line => string.Equals(line.Browser, browser, StringComparison.Ordinal));
            lines.Add(entry);

            var text = string.Concat(lines.Select(line => line.Browser + "\t" + line.Version + "\n"));
            Directory.CreateDirectory(folder);
            WriteAtomically(file, text);
        }
        catch
        {
            // Penanda gagal ditulis bukan alasan jawaban host gagal.
        }
    }

    private static string SeenPath(string? dataFolder) =>
        dataFolder == null
            ? HostConstants.SeenFilePath
            : Path.Combine(dataFolder, HostConstants.SeenFileName);

    /// <summary>Tulis file secara atomik (temp di folder sama + pindah).</summary>
    internal static void WriteAtomically(string finalPath, string text)
    {
        var directory = Path.GetDirectoryName(finalPath);
        if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
        var tempPath = finalPath + ".tmp-" + Guid.NewGuid().ToString("N");
        try
        {
            File.WriteAllText(tempPath, text);
            File.Move(tempPath, finalPath, overwrite: true);
        }
        finally
        {
            try
            {
                if (File.Exists(tempPath)) File.Delete(tempPath);
            }
            catch
            {
                // Best effort: file temp yatim bukan kegagalan.
            }
        }
    }
}
