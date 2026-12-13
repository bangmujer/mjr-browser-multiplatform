package com.bangmujer.mjrbrowser

import java.io.File
import java.util.ArrayDeque

/** Satu file audio yang ditemukan di folder unduhan. */
data class MusicTrack(val file: File) {
    /** Nama tampil: nama file tanpa ekstensi (bukan metadata — metadata hanya dibaca untuk lagu yang sedang diputar). */
    val displayName: String get() = file.nameWithoutExtension.ifEmpty { file.name }
}

/**
 * Pustaka musik (Batch D): memindai file audio di folder unduhan
 * (folder yang sama dengan DownloadManager.downloadDir — getExternalFilesDir/FinalLink —
 * dipakai ulang, bukan lokasi baru), termasuk subfolder.
 *
 * Format yang dicantumkan di sini HANYA ekstensi yang tabel "Supported media
 * formats" Android nyatakan bisa di-decode MediaPlayer: MP3, AAC
 * (.m4a/.aac), FLAC, Vorbis/Opus (.ogg), PCM/WAVE (.wav), MIDI (.mid/.midi),
 * AMR (.amr). Perangkat tertentu bisa mendukung lebih, tapi app tidak
 * mengklaimnya: file dengan ekstensi lain tidak masuk daftar. Kontainer
 * video (.mp4/.3gp/.mkv) sengaja TIDAK masuk — ini pemutar audio, bukan video.
 * Durasi TIDAK dibaca di sini (akan lambat untuk banyak file); durasi hanya
 * dibaca dari MediaPlayer saat lagu diputar, dan artwork hanya dari
 * embedded picture lagu yang sedang diputar (di MusicFragment).
 */
object MusicLibrary {

    val AUDIO_EXTENSIONS: Set<String> = setOf(
        "mp3", "m4a", "aac", "flac", "ogg", "opus", "wav", "mid", "midi", "amr"
    )

    fun isAudioFile(file: File): Boolean {
        if (!file.isFile) return false
        return file.extension.lowercase() in AUDIO_EXTENSIONS
    }

    /** Pindai [root] rekursif; file yang tidak bisa dibaca dilewati diam-diam, tidak pernah crash. */
    fun scanAudio(root: File): List<MusicTrack> = scanAudioFiles(root).map { MusicTrack(it) }

    fun scanAudioFiles(root: File): List<File> {
        val found = mutableListOf<File>()
        val stack = ArrayDeque<File>()
        stack.add(root)
        while (stack.isNotEmpty()) {
            val dir = stack.removeFirst()
            val children = runCatching { dir.listFiles() }.getOrNull() ?: continue
            for (child in children) {
                if (child.name.startsWith(".")) continue
                if (child.isDirectory) {
                    stack.add(child)
                } else if (isAudioFile(child)) {
                    found.add(child)
                }
            }
        }
        return found.sortedBy { it.name.lowercase() }
    }

    /** Format durasi dari milidetik yang BENAR-BENAR dibaca (MediaPlayer). 0/negatif = belum diketahui, bukan "0:00" palsu. */
    fun formatDuration(ms: Long): String {
        if (ms <= 0) return "--:--"
        val totalSeconds = ms / 1000
        val hours = totalSeconds / 3600
        val minutes = (totalSeconds % 3600) / 60
        val seconds = totalSeconds % 60
        return if (hours > 0) "%d:%02d:%02d".format(hours, minutes, seconds)
        else "%d:%02d".format(minutes, seconds)
    }
}
