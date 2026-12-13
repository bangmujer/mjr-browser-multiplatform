using System.Diagnostics;

namespace Mjr.NativeHost;

/// <summary>Abstraksi membangunkan MJR Browser, supaya dispatcher dapat diuji tanpa memulai proses.</summary>
public interface IBrowserWake
{
    /// <summary>
    /// Pastikan MJR Browser berjalan: bila sudah berjalan kembalikan
    /// true tanpa memulai apa pun; bila belum, mulai dari samping
    /// host dan tunggu sampai START_WAIT. Kembalikan false bila exe
    /// tidak ditemukan atau app tidak terkonfirmasi berjalan.
    /// </summary>
    bool EnsureRunning();
}

/// <summary>
/// Membangunkan MJR Browser bila belum jalan, meniru deliver upstream:
/// cari exe dari direktori host sendiri, mulai terlepas (detached,
/// stdin/stdout/stderr TIDAK mewarisi pipe browser), lalu tunggu
/// sampai 20 detik (START_WAIT) hingga file extension-seen ada atau
/// proses MJR terdeteksi. Bila proses yang baru dimulai keluar
/// setelah seperempat waktu tunggu, berhenti menunggu lebih awal
/// (meniru jeda upstream).
/// </summary>
public sealed class ProcessBrowserWake : IBrowserWake
{
    private readonly string _hostDirectory;
    private readonly string _dataFolder;
    private readonly int _waitSeconds;

    public ProcessBrowserWake(string hostDirectory, string? dataFolder = null, int waitSeconds = HostConstants.StartWaitSeconds)
    {
        _hostDirectory = hostDirectory;
        _dataFolder = dataFolder ?? HostConstants.DataFolder;
        _waitSeconds = waitSeconds;
    }

    public bool EnsureRunning()
    {
        try
        {
            if (IsBrowserRunning()) return true;

            var exe = HostConstants.FindBrowserExe(_hostDirectory);
            if (exe == null) return false;

            var child = StartDetached(exe);
            if (child == null) return false;

            var started = DateTimeOffset.UtcNow;
            var deadline = started.AddSeconds(_waitSeconds);
            while (DateTimeOffset.UtcNow < deadline)
            {
                Thread.Sleep(100);
                if (IsBrowserRunning() || SeenFileExists()) return true;

                // Proses keluar lebih awal (setelah 1/4 waktu tunggu):
                // salinan lain mungkin mengambil alih, tapi tidak ada
                // yang menjawab — berhenti menunggu, seperti upstream.
                if (child.HasExited
                    && (DateTimeOffset.UtcNow - started).TotalSeconds > _waitSeconds / 4.0)
                {
                    break;
                }
            }

            return IsBrowserRunning() || SeenFileExists();
        }
        catch
        {
            return false;
        }
    }

    private bool SeenFileExists()
    {
        try
        {
            return File.Exists(Path.Combine(_dataFolder, HostConstants.SeenFileName));
        }
        catch
        {
            return false;
        }
    }

    private static bool IsBrowserRunning()
    {
        try
        {
            foreach (var name in HostConstants.BrowserExeNames)
            {
                var processName = Path.GetFileNameWithoutExtension(name);
                if (Process.GetProcessesByName(processName).Length != 0) return true;
            }
        }
        catch
        {
            // Tidak dapat memeriksa proses = anggap belum jalan.
        }

        return false;
    }

    /// <summary>
    /// Mulai exe terlepas dari pohon proses browser: browser mengakhiri
    /// pohon proses host setelah jawaban (job object di Windows), jadi
    /// app yang dimulai host tidak boleh ikut mati. Stdio dialihkan
    /// dan dibuang (tidak pernah mewarisi pipe native messaging).
    /// Tanpa argumen: tidak ada argumen CLI MJR yang terbukti hari ini.
    /// </summary>
    private static Process? StartDetached(string exe)
    {
        try
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = exe,
                WorkingDirectory = Path.GetDirectoryName(exe) ?? string.Empty,
                UseShellExecute = false,
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };
            var process = Process.Start(startInfo);
            if (process == null) return null;

            // Buang output/error supaya pipe tidak penuh; input ditutup.
            try { process.StandardInput.Close(); } catch { }
            try { process.BeginOutputReadLine(); } catch { }
            try { process.BeginErrorReadLine(); } catch { }
            return process;
        }
        catch
        {
            return null;
        }
    }
}

/// <summary>Wake palsu untuk pengujian: hasil yang dikonfigurasi, tanpa proses.</summary>
public sealed class FakeBrowserWake : IBrowserWake
{
    private readonly bool _result;

    public int Calls { get; private set; }

    public FakeBrowserWake(bool result)
    {
        _result = result;
    }

    public bool EnsureRunning()
    {
        Calls++;
        return _result;
    }
}
