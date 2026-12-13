package com.bangmujer.mjrbrowser

import android.app.AlertDialog
import android.content.Intent
import android.os.Bundle
import android.text.Editable
import android.text.TextWatcher
import android.view.LayoutInflater
import android.view.View
import android.view.ViewGroup
import android.widget.AdapterView
import android.widget.ArrayAdapter
import android.widget.Button
import android.widget.EditText
import android.widget.LinearLayout
import android.widget.Spinner
import android.widget.TextView
import androidx.core.content.FileProvider
import androidx.fragment.app.Fragment
import java.io.File

/**
 * Tab File Saya (Batch D): browser file khusus untuk folder unduhan —
 * folder yang sama dengan DownloadManager.downloadDir (dipakai ulang,
 * bukan lokasi baru) dan sama dengan seksi "File Saya" di tab Riwayat
 * (seksi itu DIBIARKAN apa adanya; tab ini adalah jalan masuk khusus
 * yang lebih lengkap). Subfolder, cari (di folder saat ini), urutkan
 * nama/tanggal/ukuran, bagikan, hapus, buka dengan aplikasi sistem.
 * File audio juga bisa langsung "Putar" di pemutar musik bawaan app.
 */
class MyFilesFragment : Fragment() {

    private lateinit var filesContainer: LinearLayout
    private lateinit var filePathText: TextView
    private lateinit var fileUpButton: Button

    private lateinit var filesRoot: File
    private var filesDir: File? = null
    private var filesQuery = ""
    private var filesSort = 0 // 0 nama, 1 terbaru, 2 terlama, 3 terbesar, 4 terkecil

    override fun onCreateView(
        inflater: LayoutInflater, container: ViewGroup?, savedInstanceState: Bundle?
    ): View {
        val view = inflater.inflate(R.layout.fragment_myfiles, container, false)
        filesContainer = view.findViewById(R.id.myFilesContainer)
        filePathText = view.findViewById(R.id.myFilesPathText)
        fileUpButton = view.findViewById(R.id.myFilesUpButton)
        filesRoot = (requireActivity() as MainActivity).downloadManager.downloadDir
        filesDir = filesRoot

        view.findViewById<EditText>(R.id.myFilesSearchInput).addTextChangedListener(object : TextWatcher {
            override fun afterTextChanged(s: Editable?) {
                filesQuery = s.toString().trim()
                refreshFiles()
            }

            override fun beforeTextChanged(s: CharSequence?, start: Int, count: Int, after: Int) {}
            override fun onTextChanged(s: CharSequence?, start: Int, before: Int, count: Int) {}
        })
        val sortSpinner = view.findViewById<Spinner>(R.id.myFilesSortSpinner)
        val sortAdapter = ArrayAdapter(
            requireContext(), android.R.layout.simple_spinner_item,
            listOf("Nama", "Terbaru", "Terlama", "Terbesar", "Terkecil")
        )
        sortAdapter.setDropDownViewResource(android.R.layout.simple_spinner_dropdown_item)
        sortSpinner.adapter = sortAdapter
        sortSpinner.onItemSelectedListener = object : AdapterView.OnItemSelectedListener {
            override fun onItemSelected(parent: AdapterView<*>, view: View?, pos: Int, id: Long) {
                filesSort = pos
                refreshFiles()
            }

            override fun onNothingSelected(parent: AdapterView<*>) {}
        }
        fileUpButton.setOnClickListener {
            val parent = filesDir?.parentFile ?: return@setOnClickListener
            filesDir = parent
            refreshFiles()
        }
        refreshFiles()
        return view
    }

    override fun onResume() {
        super.onResume()
        refreshFiles()
    }

    private fun refreshFiles() {
        if (!isAdded) return
        val ctx = requireContext()
        filesContainer.removeAllViews()
        val root = filesRoot
        var dir = filesDir ?: root
        if (!dir.absolutePath.startsWith(root.absolutePath)) dir = root
        filesDir = dir
        filePathText.text = if (dir == root) "Folder unduhan"
            else dir.absolutePath.removePrefix(root.absolutePath).trimStart('/')
        fileUpButton.isEnabled = dir != root
        var items = (dir.listFiles()?.toList() ?: emptyList())
        if (filesQuery.isNotEmpty()) {
            val q = filesQuery.lowercase()
            items = items.filter { it.name.lowercase().contains(q) }
        }
        // Folder dulu, lalu urutan yang dipilih (nama/tanggal/ukuran).
        items = items.sortedWith(compareBy<File> { !it.isDirectory }.thenComparator { a, b ->
            when (filesSort) {
                1 -> b.lastModified().compareTo(a.lastModified())
                2 -> a.lastModified().compareTo(b.lastModified())
                3 -> (if (b.isFile) b.length() else 0).compareTo(if (a.isFile) a.length() else 0)
                4 -> (if (a.isFile) a.length() else 0).compareTo(if (b.isFile) b.length() else 0)
                else -> a.name.compareTo(b.name, ignoreCase = true)
            }
        })
        if (items.isEmpty()) {
            filesContainer.addView(TextView(ctx).apply {
                text = if (filesQuery.isNotEmpty()) "Tidak ada file yang cocok."
                    else "Folder unduhan masih kosong."
            })
            return
        }
        for (file in items) {
            val row = LinearLayout(ctx).apply { orientation = LinearLayout.VERTICAL }
            row.addView(TextView(ctx).apply {
                text = (if (file.isDirectory) "📁 " else "📄 ") + file.name +
                    (if (file.isDirectory) " • Folder" else " • ${DownloadEngine.formatBytes(file.length())}")
                textSize = 15f
                maxLines = 1
                ellipsize = android.text.TextUtils.TruncateAt.END
            })
            val actions = LinearLayout(ctx).apply {
                orientation = LinearLayout.HORIZONTAL
                setPadding(0, 4, 0, 12)
            }
            if (file.isDirectory) {
                actions.addView(Button(ctx).apply {
                    text = "Buka"
                    setOnClickListener { filesDir = file; refreshFiles() }
                })
            } else {
                if (MusicLibrary.isAudioFile(file)) {
                    actions.addView(Button(ctx).apply {
                        text = "Putar"
                        setOnClickListener {
                            MusicPlayer.playFile(
                                file.absolutePath,
                                MusicLibrary.scanAudioFiles(filesRoot).map { it.absolutePath }
                            )
                            (requireActivity() as MainActivity).navigateToMusic()
                        }
                    })
                }
                actions.addView(Button(ctx).apply {
                    text = "Buka"
                    setOnClickListener { openFile(file) }
                })
                actions.addView(Button(ctx).apply {
                    text = "Bagikan"
                    setOnClickListener { shareFile(file) }
                })
            }
            actions.addView(Button(ctx).apply {
                text = "Hapus"
                setOnClickListener { deleteFile(file) }
            })
            row.addView(actions)
            filesContainer.addView(row)
        }
    }

    private fun deleteFile(file: File) {
        AlertDialog.Builder(requireContext())
            .setTitle("Hapus file?")
            .setMessage(
                if (file.isDirectory) "Hapus folder ${file.name} beserta isinya?"
                else "Hapus ${file.name}?"
            )
            .setPositiveButton("Hapus") { _, _ ->
                try {
                    if (file.isDirectory) file.deleteRecursively() else file.delete()
                } catch (_: Exception) {
                }
                refreshFiles()
            }
            .setNegativeButton("Batal", null)
            .show()
    }

    private fun shareFile(file: File) {
        try {
            val ctx = requireContext()
            val uri = FileProvider.getUriForFile(ctx, "${ctx.packageName}.fileprovider", file)
            val mime = android.webkit.MimeTypeMap.getSingleton()
                .getMimeTypeFromExtension(file.extension.lowercase()) ?: "*/*"
            val intent = Intent(Intent.ACTION_SEND).apply {
                type = mime
                putExtra(Intent.EXTRA_STREAM, uri)
                addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION)
            }
            startActivity(Intent.createChooser(intent, "Bagikan ${file.name}"))
        } catch (_: Exception) {
        }
    }

    private fun openFile(file: File) {
        try {
            val ctx = requireContext()
            val uri = FileProvider.getUriForFile(ctx, "${ctx.packageName}.fileprovider", file)
            val mime = android.webkit.MimeTypeMap.getSingleton()
                .getMimeTypeFromExtension(file.extension.lowercase()) ?: "*/*"
            val intent = Intent(Intent.ACTION_VIEW).apply {
                setDataAndType(uri, mime)
                addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION)
            }
            startActivity(intent)
        } catch (_: Exception) {
        }
    }
}
