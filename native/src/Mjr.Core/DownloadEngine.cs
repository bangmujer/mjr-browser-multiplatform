using System.Net;

namespace Mjr.Core;

/// <summary>
/// Mesin unduh multi-koneksi (port dari Flutter download_manager.dart):
/// probe 1-byte Range dulu untuk tahu apakah server mendukung resume,
/// lalu unduh paralel 8–60 koneksi (default 32), tiap segmen 1 MB,
/// segmen kosong diulang sekali. Pause = batalkan token + simpan progres.
/// </summary>
public sealed class DownloadEngine
{
    private readonly HttpClient _http;

    public DownloadEngine(HttpClient? http = null)
    {
        _http = http ?? new HttpClient(new HttpClientHandler
        {
            AutomaticDecompression = DecompressionMethods.All,
        });
        _http.DefaultRequestHeaders.UserAgent.ParseAdd(
            "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 " +
            "(KHTML, like Gecko) Chrome/126.0 Safari/537.36");
    }

    /// <summary>Jumlah koneksi paralel. 8–60, default 32 (sama seperti Flutter).</summary>
    public int Connections { get; set; } = 32;

    public event Action<long, long>? ProgressChanged; // downloaded, total

    /// <summary>Batas kecepatan global (null/0 KB/s = tanpa batas).</summary>
    public SpeedLimiter? Limiter { get; set; }

    /// <summary>Byte masuk per segmen: (indeks segmen, byte chunk).</summary>
    public event Action<int, long>? SegmentBytes;

    /// <summary>
    /// Probe ala Dart probeUrl: GET 1-byte Range — membuktikan dukungan Range
    /// SEKALIGUS ukuran total. -1 = ukuran tidak diketahui.
    /// </summary>
    public async Task<(long Total, bool AcceptRanges)> ProbeAsync(string url, CancellationToken ct = default)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, url);
        req.Headers.Range = new System.Net.Http.Headers.RangeHeaderValue(0, 0);
        using var res = await _http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);
        var total = res.Content.Headers.ContentRange?.Length
            ?? res.Content.Headers.ContentLength ?? -1;
        var accept = res.StatusCode == HttpStatusCode.PartialContent
            || (res.Headers.TryGetValues("Accept-Ranges", out var values)
                && values.Any(v => v.Contains("bytes", StringComparison.OrdinalIgnoreCase)));
        return (total, accept);
    }

    /// <summary>Probe: apakah URL mendukung Range + berapa ukurannya. -1 = tidak diketahui.</summary>
    public async Task<long> ProbeSizeAsync(string url, CancellationToken ct = default)
    {
        var (total, _) = await ProbeAsync(url, ct);
        return total;
    }

    // --- Overload per-job dari ekstensi browser (bagian 3a, aditif) ---
    // Overload/signature yang lama tidak diubah; jalur ini hanya dipakai
    // DownloadManager untuk job yang membawa ExtensionRequestContext.
    // Referrer/user-agent/cookie/header diterapkan per-request; tanpa
    // konteks, request memakai default engine (perilaku lama).

    /// <summary>Terapkan konteks per-job ke satu request. CR/LF sudah ditolak di intake; TryAddWithoutValidation dipakai agar nilai cookie apa adanya lolos tanpa normalisasi ulang.</summary>
    private static void ApplyContext(HttpRequestMessage req, ExtensionRequestContext context)
    {
        if (!string.IsNullOrWhiteSpace(context.Referrer))
        {
            try { req.Headers.Referrer = new Uri(context.Referrer); } catch { }
        }
        if (!string.IsNullOrWhiteSpace(context.UserAgent))
        {
            try { req.Headers.UserAgent.ParseAdd(context.UserAgent); } catch { }
        }
        var cookieFromHeaders = false;
        foreach (var (name, value) in context.Headers)
        {
            if (string.Equals(name, "Cookie", StringComparison.OrdinalIgnoreCase)) cookieFromHeaders = true;
            if (string.Equals(name, "Host", StringComparison.OrdinalIgnoreCase)) continue;
            try { req.Headers.TryAddWithoutValidation(name, value); } catch { }
        }
        if (!cookieFromHeaders && !string.IsNullOrEmpty(context.Cookies))
        {
            try { req.Headers.TryAddWithoutValidation("Cookie", context.Cookies); } catch { }
        }
    }

    /// <summary>Probe dengan konteks per-job (referrer/cookie/header ikut probe Range 1-byte).</summary>
    public async Task<(long Total, bool AcceptRanges)> ProbeAsync(
        string url, CancellationToken ct, ExtensionRequestContext context)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, url);
        ApplyContext(req, context);
        req.Headers.Range = new System.Net.Http.Headers.RangeHeaderValue(0, 0);
        using var res = await _http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);
        var total = res.Content.Headers.ContentRange?.Length
            ?? res.Content.Headers.ContentLength ?? -1;
        var accept = res.StatusCode == HttpStatusCode.PartialContent
            || (res.Headers.TryGetValues("Accept-Ranges", out var values)
                && values.Any(v => v.Contains("bytes", StringComparison.OrdinalIgnoreCase)));
        return (total, accept);
    }

    /// <summary>
    /// Unduh dengan konteks per-job. Bila konteks membawa body POST:
    /// single-connection POST tanpa resume/Range (server form download).
    /// Selain itu: cerminan jalur GET yang lama (probe → segmen paralel →
    /// fallback single-connection bila server mengabaikan Range), dengan
    /// konteks diterapkan di tiap request.
    /// </summary>
    public async Task DownloadAsync(
        string url,
        string targetPath,
        IProgress<(long Downloaded, long Total)>? progress,
        CancellationToken ct,
        ExtensionRequestContext context)
    {
        if (context.HasPostBody)
        {
            await DownloadPostAsync(url, targetPath, progress, ct, context);
            return;
        }

        var (total, acceptRanges) = await ProbeAsync(url, ct, context);
        var dir = Path.GetDirectoryName(targetPath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

        long existing = File.Exists(targetPath) ? new FileInfo(targetPath).Length : 0;
        var supportsRange = acceptRanges && total > 0 && existing < total;

        if (!supportsRange || total <= 0)
        {
            long singleReceived = 0;
            await DownloadSegmentWithContextAsync(
                url, targetPath, 0, null,
                b => progress?.Report((singleReceived += b, total)), ct, context);
            return;
        }

        const long segmentSize = 1024 * 1024;
        var remaining = total - existing;
        var segments = (int)Math.Min(Connections, (remaining + segmentSize - 1) / segmentSize);
        var partPaths = new string[segments];

        long receivedSoFar = existing;
        void OnSegmentBytes(long b)
        {
            var r = Interlocked.Add(ref receivedSoFar, b);
            progress?.Report((r, total));
        }

        try
        {
            var tasks = new Task[segments];
            for (var i = 0; i < segments; i++)
            {
                var start = existing + i * segmentSize;
                var end = Math.Min(total - 1, start + segmentSize - 1);
                if (i == segments - 1) end = total - 1;
                var part = targetPath + $".part{i}";
                partPaths[i] = part;
                var s = start; var e = end; var p = part;
                var idx = i; tasks[i] = DownloadSegmentWithContextAsync(url, p, s, e, b => { OnSegmentBytes(b); SegmentBytes?.Invoke(idx, b); }, ct, context);
            }
            await Task.WhenAll(tasks);
        }
        catch (InvalidOperationException ex) when (ex.Message.Contains("Range diabaikan"))
        {
            foreach (var part in partPaths)
            {
                try { if (File.Exists(part)) File.Delete(part); } catch { }
            }
            Interlocked.Exchange(ref receivedSoFar, 0);
            await DownloadSegmentWithContextAsync(url, targetPath, 0, null, OnSegmentBytes, ct, context);
            progress?.Report((total, total));
            ProgressChanged?.Invoke(total, total);
            return;
        }

        await using var outStream = new FileStream(targetPath, FileMode.OpenOrCreate, FileAccess.Write);
        outStream.Seek(existing, SeekOrigin.Begin);
        foreach (var part in partPaths)
        {
            await using var partStream = new FileStream(part, FileMode.Open, FileAccess.Read);
            await partStream.CopyToAsync(outStream, ct);
            File.Delete(part);
        }
        progress?.Report((total, total));
        ProgressChanged?.Invoke(total, total);
    }

    /// <summary>Single-connection POST (tanpa Range/resume): body dari konteks, Content-Type dari header bila ada.</summary>
    private async Task DownloadPostAsync(
        string url,
        string targetPath,
        IProgress<(long Downloaded, long Total)>? progress,
        CancellationToken ct,
        ExtensionRequestContext context)
    {
        var dir = Path.GetDirectoryName(targetPath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        using var req = new HttpRequestMessage(HttpMethod.Post, url);
        ApplyContext(req, context);
        var content = new ByteArrayContent(context.PostBody ?? []);
        if (context.Headers.TryGetValue("Content-Type", out var contentType)
            && !string.IsNullOrWhiteSpace(contentType))
        {
            try { content.Headers.ContentType = System.Net.Http.Headers.MediaTypeHeaderValue.Parse(contentType); } catch { }
        }
        req.Content = content;
        using var res = await _http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);
        res.EnsureSuccessStatusCode();
        var total = res.Content.Headers.ContentLength ?? -1;
        await using var net = await res.Content.ReadAsStreamAsync(ct);
        await using var file = new FileStream(targetPath, FileMode.Create, FileAccess.Write);
        var buffer = new byte[81920];
        long received = 0;
        int read;
        while ((read = await net.ReadAsync(buffer, ct)) > 0)
        {
            await file.WriteAsync(buffer.AsMemory(0, read), ct);
            received += read;
            progress?.Report((received, total));
            if (Limiter != null) await Limiter.WaitAsync(read, ct);
        }
        progress?.Report((received, total > 0 ? total : received));
        ProgressChanged?.Invoke(received, total > 0 ? total : received);
    }

    /// <summary>Cerminan DownloadSegmentAsync dengan konteks per-job (retry 1x bila segmen kosong; 200 atas Range = InvalidOperationException seperti jalur lama).</summary>
    private async Task DownloadSegmentWithContextAsync(
        string url,
        string path,
        long start,
        long? end,
        Action<long>? onBytes,
        CancellationToken ct,
        ExtensionRequestContext context)
    {
        for (var attempt = 0; attempt < 2; attempt++)
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, url);
            ApplyContext(req, context);
            var rangeRequested = end.HasValue || start > 0;
            if (rangeRequested)
            {
                req.Headers.Range = end.HasValue
                    ? new System.Net.Http.Headers.RangeHeaderValue(start, end.Value)
                    : new System.Net.Http.Headers.RangeHeaderValue(start, null);
            }
            using var res = await _http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);
            if (rangeRequested && res.StatusCode == HttpStatusCode.OK)
            {
                throw new InvalidOperationException("Range diabaikan server (HTTP 200, bukan 206).");
            }
            res.EnsureSuccessStatusCode();
            await using var net = await res.Content.ReadAsStreamAsync(ct);
            await using var file = new FileStream(path, FileMode.Create, FileAccess.Write);
            var buffer = new byte[81920];
            long landed = 0;
            int read;
            while ((read = await net.ReadAsync(buffer, ct)) > 0)
            {
                await file.WriteAsync(buffer.AsMemory(0, read), ct);
                landed += read;
                onBytes?.Invoke(read);
                if (Limiter != null) await Limiter.WaitAsync(read, ct);
            }
            if (landed > 0 || attempt == 1) return;
        }
    }

    /// <summary>Unduh satu URL ke <paramref name="targetPath"/> (resume bila file sudah ada).</summary>
    public async Task DownloadAsync(
        string url,
        string targetPath,
        IProgress<(long Downloaded, long Total)>? progress = null,
        CancellationToken ct = default)
    {
        var (total, acceptRanges) = await ProbeAsync(url, ct);
        var dir = Path.GetDirectoryName(targetPath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

        long existing = File.Exists(targetPath) ? new FileInfo(targetPath).Length : 0;
        var supportsRange = acceptRanges && total > 0 && existing < total;

        if (!supportsRange || total <= 0)
        {
            // Single-connection, dari awal (FileMode.Create menimpa file parsial bila ada).
            long singleReceived = 0;
            await DownloadSegmentAsync(
                url, targetPath, 0, null,
                b => progress?.Report((singleReceived += b, total)), ct);
            return;
        }

        // Multi-connection: bagi sisa menjadi segmen ~1 MB.
        const long segmentSize = 1024 * 1024;
        var remaining = total - existing;
        var segments = (int)Math.Min(Connections, (remaining + segmentSize - 1) / segmentSize);
        var partPaths = new string[segments];

        // Progres agregat: tiap segmen melaporkan byte-nya, manager melihat total berjalan.
        long receivedSoFar = existing;
        void OnSegmentBytes(long b)
        {
            var r = Interlocked.Add(ref receivedSoFar, b);
            progress?.Report((r, total));
        }

        try
        {
            var tasks = new Task[segments];
            for (var i = 0; i < segments; i++)
            {
                var start = existing + i * segmentSize;
                var end = Math.Min(total - 1, start + segmentSize - 1);
                // Segmen terakhir mengambil sisa (bila tidak habis dibagi).
                if (i == segments - 1) end = total - 1;
                var part = targetPath + $".part{i}";
                partPaths[i] = part;
                var s = start; var e = end; var p = part;
                var idx = i; tasks[i] = DownloadSegmentAsync(url, p, s, e, b => { OnSegmentBytes(b); SegmentBytes?.Invoke(idx, b); }, ct);
            }
            await Task.WhenAll(tasks);
        }
        catch (InvalidOperationException ex) when (ex.Message.Contains("Range diabaikan"))
        {
            // Server berbohong soal Range (probe bilang dukung, segmen dijawab 200
            // berisi file penuh): buang semua .part, unduh ulang single-connection
            // tanpa Range dari 0 (pola Dart: mulai ulang dari 0).
            foreach (var part in partPaths)
            {
                try { if (File.Exists(part)) File.Delete(part); } catch { }
            }
            // Hitung progres dari 0 lagi: single download menimpa file parsial.
            Interlocked.Exchange(ref receivedSoFar, 0);
            await DownloadSegmentAsync(url, targetPath, 0, null, OnSegmentBytes, ct);
            progress?.Report((total, total));
            ProgressChanged?.Invoke(total, total);
            return;
        }

        // Gabung: PERTAHANKAN prefix yang sudah ada (resume), lalu tempel tiap part.
        // (Sebelumnya: FileMode.Create menimpa target sehingga prefix hilang — bug resume.)
        await using var outStream = new FileStream(targetPath, FileMode.OpenOrCreate, FileAccess.Write);
        outStream.Seek(existing, SeekOrigin.Begin);
        foreach (var part in partPaths)
        {
            await using var partStream = new FileStream(part, FileMode.Open, FileAccess.Read);
            await partStream.CopyToAsync(outStream, ct);
            File.Delete(part);
        }
        progress?.Report((total, total));
        ProgressChanged?.Invoke(total, total);
    }

    private async Task DownloadSegmentAsync(
        string url,
        string path,
        long start,
        long? end,
        Action<long>? onBytes,
        CancellationToken ct)
    {
        // Coba sekali lagi bila segmen kosong (aturan Flutter: retry 1x).
        for (var attempt = 0; attempt < 2; attempt++)
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, url);
            // Range HANYA bila memang resume/chunk (start > 0 atau end ditentukan).
            // Unduhan tunggal dari 0 tidak memakai Range — server yang tidak
            // mendukung Range menjawab 200 dengan isi penuh, itu sah di sini.
            var rangeRequested = end.HasValue || start > 0;
            if (rangeRequested)
            {
                req.Headers.Range = end.HasValue
                    ? new System.Net.Http.Headers.RangeHeaderValue(start, end.Value)
                    : new System.Net.Http.Headers.RangeHeaderValue(start, null);
            }
            using var res = await _http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);
            if (rangeRequested && res.StatusCode == HttpStatusCode.OK)
            {
                // Server mengabaikan Range (jawab 200, bukan 206): isi yang datang
                // adalah file penuh, bukan segmen — jangan tulis ke .part.
                // DownloadAsync menangkap ini dan mulai ulang single-connection dari 0.
                throw new InvalidOperationException("Range diabaikan server (HTTP 200, bukan 206).");
            }
            res.EnsureSuccessStatusCode();
            await using var net = await res.Content.ReadAsStreamAsync(ct);
            await using var file = new FileStream(path, FileMode.Create, FileAccess.Write);
            // Salin manual per chunk supaya progres bisa dilaporkan per byte masuk
            // (CopyToAsync tidak memberi callback per chunk).
            var buffer = new byte[81920];
            long landed = 0;
            int read;
            while ((read = await net.ReadAsync(buffer, ct)) > 0)
            {
                await file.WriteAsync(buffer.AsMemory(0, read), ct);
                landed += read;
                onBytes?.Invoke(read);
                if (Limiter != null) await Limiter.WaitAsync(read, ct);
            }
            if (landed > 0 || attempt == 1) return;
        }
    }

    /// <summary>Format ukuran ala Flutter formatBytes (B/KB/MB/GB, 1 desimal).</summary>
    public static string FormatBytes(long bytes)
    {
        string[] units = ["B", "KB", "MB", "GB", "TB"];
        double size = bytes;
        var unit = 0;
        while (size >= 1024 && unit < units.Length - 1) { size /= 1024; unit++; }
        return unit == 0 ? $"{bytes} B" : $"{size:F1} {units[unit]}";
    }
}
