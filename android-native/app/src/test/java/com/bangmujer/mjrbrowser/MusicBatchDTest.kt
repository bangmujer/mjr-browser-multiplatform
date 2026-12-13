package com.bangmujer.mjrbrowser

import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test
import java.io.File

/** Tes Batch D: logika antrean musik (murni, tanpa Android) + pemindai file audio. */
class MusicBatchDTest {

    @Test
    fun queueNextPreviousAndRepeatAll() {
        val q = MusicQueue()
        q.setTracks(listOf("a.mp3", "b.mp3", "c.mp3"))
        assertEquals("a.mp3", q.currentPath())
        assertEquals("b.mp3", q.next(auto = false))
        assertEquals("a.mp3", q.previous())
        assertEquals("a.mp3", q.previous()) // di awal: tetap di lagu pertama
        q.setRepeat(RepeatMode.ALL)
        assertEquals("c.mp3", q.previous()) // Ulang Semua: dari awal → terakhir
        q.setTracks(listOf("a.mp3", "b.mp3"), startIndex = 1)
        assertEquals("a.mp3", q.next(auto = true)) // Ulang Semua: habis → awal
    }

    @Test
    fun queueRepeatOffEndsAndRepeatOneHoldsOnAuto() {
        val q = MusicQueue()
        q.setTracks(listOf("a.mp3", "b.mp3"), startIndex = 1)
        assertNull(q.next(auto = true)) // Ulang Mati: habis → null
        q.setRepeat(RepeatMode.ONE)
        q.setTracks(listOf("a.mp3", "b.mp3"))
        assertEquals("a.mp3", q.next(auto = true)) // auto-advance tahan di lagu yang sama
        assertEquals("b.mp3", q.next(auto = false)) // tombol Berikutnya manual tetap pindah
        assertEquals(RepeatMode.ALL, q.cycleRepeat())
        assertEquals(RepeatMode.ONE, q.cycleRepeat())
        assertEquals(RepeatMode.OFF, q.cycleRepeat())
    }

    @Test
    fun queueShuffleKeepsCurrentFirstAndRestoresNaturalOrder() {
        val q = MusicQueue()
        q.setTracks(listOf("a.mp3", "b.mp3", "c.mp3", "d.mp3"), startIndex = 1)
        q.setShuffle(true, java.util.Random(42))
        assertEquals("b.mp3", q.currentPath())
        val played = mutableListOf<String>()
        var next = q.currentPath()
        while (next != null) {
            played.add(next)
            next = q.next(auto = false)
            if (played.size > 10) break
        }
        assertEquals(4, played.toSet().size) // semua lagu terputar sekali, tanpa duplikat
        q.setShuffle(false)
        assertEquals("b.mp3", q.currentPath())
    }

    @Test
    fun scanAudioFindsSubfoldersAndSkipsNonAudio() {
        val root = File.createTempFile("mjr-music-", "").also { it.delete(); it.mkdirs() }
        try {
            File(root, "lagu.mp3").writeText("x")
            File(root, "video.mp4").writeText("x")
            File(root, "belum-selesai.mp3.part").writeText("x")
            val sub = File(root, "Sub").also { it.mkdirs() }
            File(sub, "dalam.flac").writeText("x")
            File(sub, "catatan.txt").writeText("x")
            val found = MusicLibrary.scanAudioFiles(root).map { it.name }.toSet()
            assertEquals(setOf("lagu.mp3", "dalam.flac"), found)
            assertTrue(MusicLibrary.isAudioFile(File(root, "lagu.mp3")))
            assertFalse(MusicLibrary.isAudioFile(File(root, "video.mp4")))
            assertFalse(MusicLibrary.isAudioFile(File(root, "belum-selesai.mp3.part")))
        } finally {
            root.deleteRecursively()
        }
    }

    @Test
    fun formatDurationOnlyFromRealValues() {
        assertEquals("--:--", MusicLibrary.formatDuration(0))
        assertEquals("--:--", MusicLibrary.formatDuration(-5))
        assertEquals("0:00", MusicLibrary.formatDuration(500))
        assertEquals("3:05", MusicLibrary.formatDuration(185_000))
        assertEquals("1:02:03", MusicLibrary.formatDuration(3_723_000))
    }
}
