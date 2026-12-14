using YoutubeExplode.Videos.Streams;

namespace Mjr.Core;

public sealed class YoutubeCandidate
{
    public YoutubeCandidate(string title, string quality, string ext, string url, long size,
        string? audioUrl = null, bool isVideoOnly = false)
    { Title = title; Quality = quality; Ext = ext; Url = url; Size = size; AudioUrl = audioUrl; IsVideoOnly = isVideoOnly; }
    public string Title { get; }
    public string Quality { get; }
    public string Ext { get; }
    public string Url { get; }
    public long Size { get; }
    /// <summary>URL audio terbaik untuk dipasangkan (v0.6.0: merge video-only + audio jadi satu MP4).</summary>
    public string? AudioUrl { get; }
    public bool IsVideoOnly { get; }
}

/// <summary>
/// YouTube (port Dart youtube_client.dart): stream muxed (video+audio)
/// + audio-only lewat YoutubeExplode (.NET — pustaka aslinya; versi Dart
/// adalah port dari pustaka ini). Urutan: muxed kualitas tertinggi dulu,
/// lalu satu audio terbaik. H.264-first + label codec + gabung video-only
/// + audio (ffmpeg) adalah urusan UI/pemutar — resolver hanya memberi
/// kandidat stream di sini, sama seperti Dart.
/// </summary>
public sealed class YoutubeClient
{
    public async Task<List<YoutubeCandidate>> CandidatesAsync(string url, CancellationToken token = default)
    {
        var yt = new YoutubeExplode.YoutubeClient();
        try
        {
            var video = await yt.Videos.GetAsync(url, token);
            var manifest = await yt.Videos.Streams.GetManifestAsync(url, token);
            var outp = new List<YoutubeCandidate>();
            foreach (var s in manifest.GetMuxedStreams()
                         .OrderByDescending(s => s.VideoQuality.MaxHeight)
                         .ThenByDescending(s => s.VideoQuality.Framerate))
            {
                outp.Add(new YoutubeCandidate(
                    video.Title,
                    $"{s.VideoQuality.Label} (video+audio)",
                    s.Container.Name,
                    s.Url,
                    s.Size.Bytes));
            }
            // Audio mp4 terbaik didahulukan supaya merge mp4 bersih.
            var audio = manifest.GetAudioOnlyStreams()
                .OrderByDescending(s => s.Container.Name == "mp4" ? 1 : 0)
                .ThenByDescending(s => s.Bitrate)
                .FirstOrDefault();
            // Video-only dipasangkan di SEMUA tinggi (fix QA v0.8.9:
            // batas >720 membuat video <=720p tanpa muxed hanya
            // keluar audio saja). Dedupe per tinggi: H.264/avc1
            // dulu (selaras iOS), lalu framerate + bitrate.
            if (audio != null)
            {
                var videoOnly = manifest.GetVideoOnlyStreams()
                    .GroupBy(s => s.VideoQuality.MaxHeight)
                    .Select(g => g
                        .OrderByDescending(s => s.VideoCodec.Contains("avc1") ? 1 : 0)
                        .ThenByDescending(s => s.VideoQuality.Framerate)
                        .ThenByDescending(s => s.Bitrate)
                        .First())
                    .OrderByDescending(s => s.VideoQuality.MaxHeight)
                    .Take(4);
                foreach (var s in videoOnly)
                {
                    outp.Add(new YoutubeCandidate(
                        video.Title,
                        $"{s.VideoQuality.Label} (video-only, digabung audio)",
                        s.Container.Name,
                        s.Url,
                        s.Size.Bytes,
                        audioUrl: audio.Url,
                        isVideoOnly: true));
                }
            }
            if (audio != null)
            {
                outp.Add(new YoutubeCandidate(
                    video.Title,
                    $"Audio saja ({audio.Bitrate.KiloBitsPerSecond:F0} kbps)",
                    audio.Container.Name,
                    audio.Url,
                    audio.Size.Bytes));
            }
            if (outp.Count == 0) throw new InvalidOperationException("Tidak ada stream yang bisa diunduh.");
            return outp;
        }
        finally
        {
            yt.Dispose();
        }
    }
}
