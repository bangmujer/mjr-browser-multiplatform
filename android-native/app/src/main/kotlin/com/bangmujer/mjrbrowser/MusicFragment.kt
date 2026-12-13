package com.bangmujer.mjrbrowser

import android.graphics.BitmapFactory
import android.media.MediaMetadataRetriever
import android.os.Bundle
import android.os.Handler
import android.os.Looper
import android.view.LayoutInflater
import android.view.View
import android.view.ViewGroup
import android.widget.AdapterView
import android.widget.ArrayAdapter
import android.widget.Button
import android.widget.EditText
import android.widget.ImageView
import android.widget.LinearLayout
import android.widget.SeekBar
import android.widget.Spinner
import android.widget.TextView
import android.widget.Toast
import androidx.core.widget.addTextChangedListener
import androidx.fragment.app.Fragment
import java.io.File
import java.util.concurrent.Executors

/**
 * Tab Musik (Batch D, ganti placeholder): pemutar audio native
 * (MediaPlayer, lewat MusicPlayer bersama) + daftar lagu dari folder
 * unduhan (rekursif, termasuk subfolder). Kartu sedang diputar, seek,
 * sebelumnya/berikutnya, acak + ulang (Mati/Semua/Satu).
 *
 * Durasi hanya tampil setelah MediaPlayer prepared (formatDuration dari
 * milidetik yang benar-benar dibaca); sebelum itu "--:--". Artwork hanya
 * dari embedded picture file yang sedang diputar; tanpa itu ImageView
 * disembunyikan — tidak ada sampul placeholder. Metadata judul/artis
 * hanya dipakai bila benar-benar ada di file; kalau tidak ada, yang
 * tampil adalah nama file. Pemutaran dijeda saat app meninggalkan
 * foreground (lihat MainActivity.onPause) — tidak ada background playback.
 */
class MusicFragment : Fragment(), MusicPlayerListener {

    private lateinit var trackListContainer: LinearLayout
    private lateinit var statusText: TextView
    private lateinit var titleText: TextView
    private lateinit var metaText: TextView
    private lateinit var artworkView: ImageView
    private lateinit var seekBar: SeekBar
    private lateinit var timeText: TextView
    private lateinit var playPauseButton: Button
    private lateinit var shuffleButton: Button
    private lateinit var repeatButton: Button

    private var tracks: List<File> = emptyList()
    private var query = ""
    private var sortMode = 0 // 0 nama, 1 terbaru, 2 terlama, 3 terbesar
    private var seeking = false
    private var lastDetailPath: String? = null
    private val detailExecutor = Executors.newSingleThreadExecutor()
    private val progressHandler = Handler(Looper.getMainLooper())
    private val progressRunnable = object : Runnable {
        override fun run() {
            updateProgress()
            progressHandler.postDelayed(this, 500)
        }
    }

    override fun onCreateView(
        inflater: LayoutInflater, container: ViewGroup?, savedInstanceState: Bundle?
    ): View {
        val view = inflater.inflate(R.layout.fragment_music, container, false)
        trackListContainer = view.findViewById(R.id.trackListContainer)
        statusText = view.findViewById(R.id.musicStatusText)
        titleText = view.findViewById(R.id.nowPlayingTitle)
        metaText = view.findViewById(R.id.nowPlayingMeta)
        artworkView = view.findViewById(R.id.nowPlayingArtwork)
        seekBar = view.findViewById(R.id.seekBar)
        timeText = view.findViewById(R.id.timeText)
        playPauseButton = view.findViewById(R.id.playPauseButton)
        shuffleButton = view.findViewById(R.id.shuffleButton)
        repeatButton = view.findViewById(R.id.repeatButton)

        view.findViewById<Button>(R.id.prevButton).setOnClickListener { MusicPlayer.previous() }
        playPauseButton.setOnClickListener { MusicPlayer.toggle() }
        view.findViewById<Button>(R.id.nextButton).setOnClickListener { MusicPlayer.next() }
        shuffleButton.setOnClickListener {
            MusicPlayer.setShuffle(!MusicPlayer.queue.shuffle)
        }
        repeatButton.setOnClickListener { MusicPlayer.cycleRepeat() }

        seekBar.setOnSeekBarChangeListener(object : SeekBar.OnSeekBarChangeListener {
            override fun onProgressChanged(seekBar: SeekBar?, progress: Int, fromUser: Boolean) {
                if (fromUser) {
                    timeText.text = "${MusicLibrary.formatDuration(progress.toLong())} / " +
                        MusicLibrary.formatDuration(MusicPlayer.durationMs.toLong())
                }
            }

            override fun onStartTrackingTouch(seekBar: SeekBar?) {
                seeking = true
            }

            override fun onStopTrackingTouch(seekBar: SeekBar?) {
                seeking = false
                if (seekBar != null) MusicPlayer.seekTo(seekBar.progress)
            }
        })

        view.findViewById<EditText>(R.id.musicSearchInput).addTextChangedListener { text ->
            query = text?.toString()?.trim() ?: ""
            refreshList()
        }
        val sortSpinner = view.findViewById<Spinner>(R.id.musicSortSpinner)
        sortSpinner.adapter = ArrayAdapter(
            requireContext(),
            android.R.layout.simple_spinner_dropdown_item,
            listOf("Nama", "Terbaru", "Terlama", "Terbesar")
        )
        sortSpinner.onItemSelectedListener = object : AdapterView.OnItemSelectedListener {
            override fun onItemSelected(
                parent: AdapterView<*>?, v: View?, position: Int, id: Long
            ) {
                sortMode = position
                refreshList()
            }

            override fun onNothingSelected(parent: AdapterView<*>?) {}
        }

        MusicPlayer.addListener(this)
        refreshTracks()
        updateNowPlaying()
        progressHandler.post(progressRunnable)
        return view
    }

    override fun onDestroyView() {
        super.onDestroyView()
        MusicPlayer.removeListener(this)
        progressHandler.removeCallbacks(progressRunnable)
        detailExecutor.shutdownNow()
    }

    override fun onResume() {
        super.onResume()
        refreshTracks()
        updateNowPlaying()
    }

    override fun onMusicStateChanged() {
        if (!isAdded) return
        updateNowPlaying()
        refreshList()
        val error = MusicPlayer.errorMessage
        if (error != null) {
            statusText.text = error
            Toast.makeText(requireContext(), error, Toast.LENGTH_LONG).show()
        }
    }

    private fun downloadRoot(): File =
        (requireActivity() as MainActivity).downloadManager.downloadDir

    private fun refreshTracks() {
        tracks = MusicLibrary.scanAudioFiles(downloadRoot())
        refreshList()
    }

    private fun visibleTracks(): List<File> {
        var list = tracks
        if (query.isNotEmpty()) {
            val q = query.lowercase()
            list = list.filter { it.name.lowercase().contains(q) }
        }
        return when (sortMode) {
            1 -> list.sortedByDescending { it.lastModified() }
            2 -> list.sortedBy { it.lastModified() }
            3 -> list.sortedByDescending { it.length() }
            else -> list.sortedBy { it.name.lowercase() }
        }
    }

    private fun refreshList() {
        if (!isAdded) return
        trackListContainer.removeAllViews()
        val ctx = requireContext()
        val visible = visibleTracks()
        val current = MusicPlayer.currentPath
        statusText.text = when {
            MusicPlayer.errorMessage != null -> MusicPlayer.errorMessage
            tracks.isEmpty() -> "Belum ada file audio di folder unduhan. Unduh musik dulu lewat tab Unduh."
            visible.isEmpty() -> "Tidak ada lagu yang cocok."
            else -> "${visible.size} lagu di folder unduhan"
        }
        for (file in visible) {
            val row = LinearLayout(ctx).apply {
                orientation = LinearLayout.VERTICAL
                setPadding(16, 12, 16, 12)
                isClickable = true
                setBackgroundResource(android.R.drawable.list_selector_background)
            }
            row.addView(TextView(ctx).apply {
                text = (if (file.absolutePath == current) "▶ " else "") + file.nameWithoutExtension
                textSize = 16f
                maxLines = 1
                ellipsize = android.text.TextUtils.TruncateAt.END
                if (file.absolutePath == current) {
                    setTypeface(typeface, android.graphics.Typeface.BOLD)
                }
            })
            row.addView(TextView(ctx).apply {
                text = "${file.extension.uppercase()} • ${DownloadEngine.formatBytes(file.length())}"
                textSize = 13f
                setTextColor(0xFF888888.toInt())
            })
            row.setOnClickListener {
                MusicPlayer.playFile(
                    file.absolutePath,
                    visible.map { it.absolutePath }
                )
            }
            trackListContainer.addView(row)
        }
    }

    private fun updateNowPlaying() {
        if (!isAdded) return
        val path = MusicPlayer.currentPath
        if (path == null) {
            titleText.text = "Belum ada lagu"
            metaText.text = ""
            artworkView.visibility = View.GONE
            seekBar.isEnabled = false
            seekBar.max = 0
            seekBar.progress = 0
            timeText.text = "--:-- / --:--"
            playPauseButton.text = "▶"
            shuffleButton.text = "Acak: Mati"
            repeatButton.text = "Ulang: Mati"
            return
        }
        val file = File(path)
        titleText.text = file.nameWithoutExtension
        metaText.text = DownloadEngine.formatBytes(file.length())
        playPauseButton.text = if (MusicPlayer.isPlaying) "⏸" else "▶"
        shuffleButton.text = if (MusicPlayer.queue.shuffle) "Acak: Nyala" else "Acak: Mati"
        repeatButton.text = when (MusicPlayer.queue.repeat) {
            RepeatMode.OFF -> "Ulang: Mati"
            RepeatMode.ALL -> "Ulang: Semua"
            RepeatMode.ONE -> "Ulang: Satu"
        }
        val duration = MusicPlayer.durationMs
        seekBar.isEnabled = duration > 0
        if (duration > 0) seekBar.max = duration
        updateProgress()
        if (lastDetailPath != path) {
            lastDetailPath = path
            artworkView.visibility = View.GONE
            loadRealMetadata(file)
        }
    }

    private fun updateProgress() {
        if (!isAdded || seeking) return
        val duration = MusicPlayer.durationMs
        val position = MusicPlayer.currentPositionMs()
        if (duration > 0) {
            seekBar.max = duration
            seekBar.progress = position.coerceIn(0, duration)
        }
        timeText.text = "${MusicLibrary.formatDuration(position.toLong())} / " +
            MusicLibrary.formatDuration(duration.toLong())
    }

    /**
     * Baca metadata + artwork ASLI dari file yang sedang diputar, di thread
     * latar. Judul/artis hanya dipakai bila benar-benar ada; artwork hanya
     * bila embedded picture-nya bisa di-decode — kalau tidak, tampilan
     * tetap nama file tanpa gambar.
     */
    private fun loadRealMetadata(file: File) {
        val path = file.absolutePath
        runCatching { detailExecutor.execute { loadRealMetadataNow(file, path) } }
    }

    private fun loadRealMetadataNow(file: File, path: String) {
            val retriever = MediaMetadataRetriever()
            try {
                retriever.setDataSource(path)
                val title = retriever.extractMetadata(MediaMetadataRetriever.METADATA_KEY_TITLE)
                    ?.takeIf { it.isNotBlank() }
                val artist = retriever.extractMetadata(MediaMetadataRetriever.METADATA_KEY_ARTIST)
                    ?.takeIf { it.isNotBlank() }
                val pictureBytes = runCatching { retriever.embeddedPicture }.getOrNull()
                val bitmap = pictureBytes?.let {
                    runCatching { BitmapFactory.decodeByteArray(it, 0, it.size) }.getOrNull()
                }
                requireActivity().runOnUiThread {
                    if (!isAdded || MusicPlayer.currentPath != path) return@runOnUiThread
                    if (title != null || artist != null) {
                        if (title != null) titleText.text = title
                        metaText.text = artist ?: DownloadEngine.formatBytes(file.length())
                    }
                    if (bitmap != null) {
                        artworkView.setImageBitmap(bitmap)
                        artworkView.visibility = View.VISIBLE
                    } else {
                        artworkView.visibility = View.GONE
                    }
                }
            } catch (_: Exception) {
                // Metadata tidak bisa dibaca — tampilan tetap nama file, bukan error.
            } finally {
                runCatching { retriever.release() }
            }
    }
}
