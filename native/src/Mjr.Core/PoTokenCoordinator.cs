namespace Mjr.Core;

/// <summary>
/// Kerangka PoToken/BotGuard untuk Windows (port rancangan
/// PoTokenService iOS). BELUM minter sungguhan — lihat
/// POTOKEN.md untuk batas jujur + langkah port.
///
/// Fakta dari iOS (Sources/YouTube/Playback/PoTokenService.swift):
/// token Web BotGuard hanya sah untuk client web-family
/// (web/mweb/tv_simply/web_music), terikat satu videoId, attestation
/// mahal di-cache + single-flight, mint murah per video, cooldown
/// 60 dtk sesudah gagal, apiKey/requestKey dari ekstraksi player
/// script (YouTubeKit di iOS), runtime WKWebView.
///
/// Di Windows runtime-nya CEF: halaman embed YouTube tersembunyi
/// menjalankan BotGuard VM, hasil mint dibaca lewat bridge.
/// Kelas ini memegang logika cache/cooldown/single-flight yang
/// murni (bisa dites); attestation+mint disuntik sebagai delegate
/// supaya integrasi CEF tinggal mengisi dua fungsi itu.
/// </summary>
public sealed class PoTokenCoordinator
{
    /// <summary>Attestation mahal: hasilkan fungsi mint per videoId.</summary>
    public delegate Task<Func<string, Task<string>>> AttestAsync(CancellationToken ct);

    private readonly AttestAsync _attest;
    private readonly Func<DateTimeOffset> _clock;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private Func<string, Task<string>>? _minter;
    private DateTimeOffset? _cooldownUntil;

    public static readonly TimeSpan Cooldown = TimeSpan.FromSeconds(60);

    public PoTokenCoordinator(AttestAsync attest, Func<DateTimeOffset>? clock = null)
    {
        _attest = attest;
        _clock = clock ?? (() => DateTimeOffset.UtcNow);
    }

    public bool InCooldown =>
        _cooldownUntil is { } until && until > _clock();

    /// <summary>
    /// Token untuk satu video. Attestation di-cache dan dipakai
    /// bersama (single-flight lewat semaphore); gagal attestation
    /// atau mint → cooldown 60 dtk, panggilan berikut fail-fast.
    /// </summary>
    public async Task<string> TokenAsync(string videoId, CancellationToken ct = default)
    {
        if (InCooldown)
            throw new InvalidOperationException(
                "PoToken cooldown: attestation sebelumnya gagal.");
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (InCooldown)
                throw new InvalidOperationException(
                    "PoToken cooldown: attestation sebelumnya gagal.");
            try
            {
                _minter ??= await _attest(ct).ConfigureAwait(false);
                return await _minter(videoId).ConfigureAwait(false);
            }
            catch
            {
                _minter = null;
                _cooldownUntil = _clock() + Cooldown;
                throw;
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Buang minter cache (mis. token ditolak server).</summary>
    public async Task InvalidateAsync()
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try { _minter = null; }
        finally { _gate.Release(); }
    }
}
