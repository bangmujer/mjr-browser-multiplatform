using CefSharp;

namespace Mjr.Windows;

/// <summary>
/// Picture-in-Picture video halaman aktif (port PiP iOS).
/// Memakai API web standar document.pictureInPicture di Chromium
/// (CEF mendukungnya). Hasil jujur: "ok", "no-video",
/// "unsupported", "denied", "error:...".
/// Catatan: video di dalam iframe lintas-origin tidak terlihat dari
/// frame utama — pesan no-video menyebut batas itu.
/// </summary>
public static class PictureInPicture
{
    public const string Script = """
        (async () => {
          try {
            if (document.pictureInPictureElement) {
              await document.exitPictureInPicture();
              return 'exited';
            }
            if (!document.pictureInPictureEnabled) return 'unsupported';
            const videos = [...document.querySelectorAll('video')]
              .filter(v => v.readyState >= 2 && v.videoWidth > 0);
            if (!videos.length) return 'no-video';
            videos.sort((a, b) =>
              (b.videoWidth * b.videoHeight) - (a.videoWidth * a.videoHeight));
            const v = videos[0];
            if (v.disablePictureInPicture) return 'denied';
            await v.requestPictureInPicture();
            return 'ok';
          } catch (e) {
            return 'error:' + (e && e.name ? e.name : 'unknown');
          }
        })()
        """;

    public static async Task<string> ToggleAsync(IWebBrowser browser)
    {
        try
        {
            var frame = browser.GetMainFrame();
            if (frame == null) return "no-video";
            var resp = await frame.EvaluateScriptAsync(Script);
            return resp.Result?.ToString() ?? "error:empty";
        }
        catch (Exception ex)
        {
            return "error:" + ex.GetType().Name;
        }
    }

    public static string Describe(string result) => result switch
    {
        "ok" => "Video masuk Picture-in-Picture.",
        "exited" => "Keluar dari Picture-in-Picture.",
        "no-video" => "Tidak ada video yang bisa di-PiP di halaman ini "
            + "(video di iframe situs lain tidak terlihat).",
        "unsupported" => "PiP tidak didukung di halaman ini.",
        "denied" => "Situs ini melarang Picture-in-Picture.",
        _ => "PiP gagal: " + result,
    };
}
