package com.bangmujer.mjrbrowser

/**
 * Mode pengulangan pemutar musik (paritas Flutter: off/all/one).
 * Logika antrean murni — tanpa API Android — supaya bisa diuji di JVM.
 */
enum class RepeatMode { OFF, ALL, ONE }

/**
 * Antrean putar murni: daftar path, urutan putar (alami / acak), posisi,
 * dan mode acak/ulang. Tidak menyentuh MediaPlayer sama sekali.
 *
 * Acak: lagu yang sedang diputar tetap di depan, sisanya diacak.
 * Ulang Satu hanya berlaku untuk auto-advance (lagu habis); tombol
 * Berikutnya manual selalu pindah lagu.
 */
class MusicQueue {

    private var tracks: List<String> = emptyList()
    private var order: MutableList<Int> = mutableListOf()
    private var positionInOrder: Int = 0

    var shuffle: Boolean = false
        private set
    var repeat: RepeatMode = RepeatMode.OFF
        private set

    val size: Int get() = tracks.size

    fun setTracks(paths: List<String>, startIndex: Int = 0) {
        tracks = paths.toList()
        order = tracks.indices.toMutableList()
        shuffle = false
        positionInOrder = if (tracks.isEmpty()) 0
            else startIndex.coerceIn(0, tracks.size - 1)
    }

    fun currentPath(): String? {
        if (tracks.isEmpty() || order.isEmpty()) return null
        return tracks[order[positionInOrder.coerceIn(0, order.size - 1)]]
    }

    fun currentTrackIndex(): Int {
        if (tracks.isEmpty() || order.isEmpty()) return -1
        return order[positionInOrder.coerceIn(0, order.size - 1)]
    }

    fun setShuffle(enabled: Boolean, random: java.util.Random = java.util.Random()) {
        if (enabled == shuffle || tracks.isEmpty()) {
            shuffle = enabled
            return
        }
        val current = currentTrackIndex()
        shuffle = enabled
        if (enabled) {
            val rest = order.filter { it != current }.toMutableList()
            java.util.Collections.shuffle(rest, random)
            order = mutableListOf(current).apply { addAll(rest) }
            positionInOrder = 0
        } else {
            order = tracks.indices.toMutableList()
            positionInOrder = current
        }
    }

    fun setRepeat(mode: RepeatMode) {
        repeat = mode
    }

    fun cycleRepeat(): RepeatMode {
        repeat = when (repeat) {
            RepeatMode.OFF -> RepeatMode.ALL
            RepeatMode.ALL -> RepeatMode.ONE
            RepeatMode.ONE -> RepeatMode.OFF
        }
        return repeat
    }

    /**
     * Lagu berikutnya. [auto] = true bila dipanggil karena lagu habis
     * (hormati Ulang Satu); false bila tombol Berikutnya ditekan (selalu
     * pindah). Mengembalikan null bila antrean habis dan Ulang tidak ALL.
     */
    fun next(auto: Boolean): String? {
        if (tracks.isEmpty()) return null
        if (auto && repeat == RepeatMode.ONE) return currentPath()
        if (positionInOrder < order.size - 1) {
            positionInOrder++
            return currentPath()
        }
        if (repeat == RepeatMode.ALL) {
            positionInOrder = 0
            return currentPath()
        }
        return null
    }

    /** Lagu sebelumnya; di awal antrean tetap di lagu pertama (kecuali Ulang Semua → lagu terakhir). */
    fun previous(): String? {
        if (tracks.isEmpty()) return null
        if (positionInOrder > 0) {
            positionInOrder--
            return currentPath()
        }
        if (repeat == RepeatMode.ALL && order.isNotEmpty()) {
            positionInOrder = order.size - 1
        }
        return currentPath()
    }
}
