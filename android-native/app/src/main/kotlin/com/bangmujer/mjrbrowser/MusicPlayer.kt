package com.bangmujer.mjrbrowser

import android.media.AudioAttributes
import android.media.MediaPlayer

/**
 * Pendengar perubahan status pemutar (dipakai MusicFragment + mini-player
 * di MainActivity). Satu pemutar bersama untuk seluruh app.
 */
interface MusicPlayerListener {
    fun onMusicStateChanged()
}

/**
 * Pemutar audio native (Batch D): HANYA android.media.MediaPlayer dari
 * framework Android — tanpa ExoPlayer/Media3, tanpa dependensi Gradle baru.
 *
 * Batas jujur: TIDAK ada foreground service / notifikasi di batch ini
 * (repo belum punya pola notifikasi/service sama sekali), jadi MainActivity
 * menjeda pemutaran saat app meninggalkan foreground. TIDAK ada background
 * playback — jangan klaim sebaliknya. Tidak ada audio-focus / headset
 * handling di batch ini (tahap berikutnya). PiP tidak relevan untuk audio
 * (PiP khusus video) dan tidak dibuat.
 *
 * Semua panggilan MediaPlayer dibungkus runCatching: file yang tidak
 * didukung menghasilkan pesan error yang jelas lewat [errorMessage],
 * bukan crash. Durasi hanya dari MediaPlayer setelah prepared.
 */
object MusicPlayer {

    val queue = MusicQueue()

    var isPlaying: Boolean = false
        private set
    var isPrepared: Boolean = false
        private set
    var durationMs: Int = 0
        private set
    var currentPath: String? = null
        private set
    var errorMessage: String? = null
        private set

    private var player: MediaPlayer? = null
    private val listeners = mutableListOf<MusicPlayerListener>()

    fun addListener(listener: MusicPlayerListener) {
        if (!listeners.contains(listener)) listeners.add(listener)
    }

    fun removeListener(listener: MusicPlayerListener) {
        listeners.remove(listener)
    }

    private fun notifyChanged() {
        listeners.toList().forEach { runCatching { it.onMusicStateChanged() } }
    }

    fun hasTrack(): Boolean = currentPath != null

    fun currentPositionMs(): Int =
        runCatching { if (isPrepared) player?.currentPosition ?: 0 else 0 }.getOrDefault(0)

    /** Putar [path] dengan antrean [queuePaths] (urutan tampil di daftar). */
    fun playFile(path: String, queuePaths: List<String>) {
        val index = queuePaths.indexOf(path).coerceAtLeast(0)
        queue.setTracks(queuePaths, index)
        loadCurrent(autoplay = true)
    }

    /** Ganti antrean penuh dan putar dari [startIndex]. */
    fun setQueueAndPlay(paths: List<String>, startIndex: Int = 0) {
        queue.setTracks(paths, startIndex)
        loadCurrent(autoplay = true)
    }

    fun toggle() {
        if (isPlaying) pause() else play()
    }

    fun play() {
        errorMessage = null
        if (isPrepared) {
            runCatching { player?.start() }
            isPlaying = runCatching { player?.isPlaying == true }.getOrDefault(false)
            notifyChanged()
            return
        }
        if (currentPath != null) loadCurrent(autoplay = true)
    }

    fun pause() {
        if (!isPlaying) return
        runCatching { player?.pause() }
        isPlaying = false
        notifyChanged()
    }

    fun next() {
        if (queue.next(auto = false) == null) return
        loadCurrent(autoplay = true)
    }

    fun previous() {
        // Di atas 3 detik: kembali ke awal lagu (konvensi pemutar umum).
        if (isPrepared && currentPositionMs() > 3000) {
            seekTo(0)
            return
        }
        if (queue.previous() == null) return
        loadCurrent(autoplay = true)
    }

    fun seekTo(ms: Int) {
        if (!isPrepared) return
        runCatching { player?.seekTo(ms.coerceIn(0, durationMs)) }
        notifyChanged()
    }

    fun setShuffle(enabled: Boolean) {
        queue.setShuffle(enabled)
        notifyChanged()
    }

    fun cycleRepeat(): RepeatMode {
        val mode = queue.cycleRepeat()
        notifyChanged()
        return mode
    }

    fun release() {
        releasePlayer()
        isPlaying = false
        isPrepared = false
    }

    private fun loadCurrent(autoplay: Boolean) {
        val path = queue.currentPath() ?: return
        errorMessage = null
        isPrepared = false
        durationMs = 0
        currentPath = path
        isPlaying = false
        releasePlayer()
        val mp = MediaPlayer()
        player = mp
        try {
            mp.setAudioAttributes(
                AudioAttributes.Builder()
                    .setContentType(AudioAttributes.CONTENT_TYPE_MUSIC)
                    .setUsage(AudioAttributes.USAGE_MEDIA)
                    .build()
            )
            mp.setDataSource(path)
            mp.setOnPreparedListener { prepared ->
                durationMs = runCatching { prepared.duration }.getOrDefault(0)
                isPrepared = true
                if (autoplay) {
                    runCatching { prepared.start() }
                    isPlaying = runCatching { prepared.isPlaying }.getOrDefault(false)
                }
                notifyChanged()
            }
            mp.setOnCompletionListener { completed ->
                if (queue.repeat == RepeatMode.ONE) {
                    runCatching { completed.seekTo(0); completed.start() }
                    isPlaying = true
                    notifyChanged()
                    return@setOnCompletionListener
                }
                val next = queue.next(auto = true)
                if (next == null) {
                    isPlaying = false
                    runCatching { completed.seekTo(0) }
                    notifyChanged()
                } else {
                    loadCurrent(autoplay = true)
                }
            }
            mp.setOnErrorListener { _, _, _ ->
                handleError("File audio tidak bisa diputar di perangkat ini.")
                true
            }
            mp.prepareAsync()
        } catch (e: Exception) {
            handleError("File audio tidak bisa diputar: ${e.message}")
        }
        notifyChanged()
    }

    private fun handleError(message: String) {
        errorMessage = message
        isPlaying = false
        isPrepared = false
        releasePlayer()
        notifyChanged()
    }

    private fun releasePlayer() {
        runCatching { player?.release() }
        player = null
    }
}
