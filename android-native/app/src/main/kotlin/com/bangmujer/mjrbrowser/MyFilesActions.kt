package com.bangmujer.mjrbrowser

import android.app.AlertDialog
import android.content.Context
import android.graphics.BitmapFactory
import android.widget.EditText
import android.widget.ImageView
import android.widget.ScrollView
import android.widget.TextView
import org.json.JSONArray
import org.json.JSONObject
import java.io.File
import java.nio.ByteBuffer
import java.nio.charset.CodingErrorAction
import java.util.UUID
import java.util.zip.ZipEntry
import java.util.zip.ZipOutputStream

/** File Saya operations are restricted to the selected downloads root. No media player. */
class MyFilesActions(private val context: Context, root: File, private val changed: () -> Unit) {
    private val root = root.canonicalFile
    private val trash = File(this.root, ".mjr-trash")
    private val prefs = context.getSharedPreferences("mjr_file_favorites", Context.MODE_PRIVATE)
    private fun inside(file: File, allowRoot: Boolean = false): File {
        val path = file.canonicalFile
        require(path == file.absoluteFile) { "Tautan simbolik tidak didukung." }
        require((allowRoot && path == root) || path.path.startsWith(root.path + File.separator)) { "Path di luar folder unduhan." }
        require(path != trash && !path.path.startsWith(trash.path + File.separator)) { "Gunakan menu Baru Dihapus." }
        return path
    }
    fun visible(file: File) = runCatching { inside(file); file.exists() }.getOrDefault(false)
    private fun child(dir: File, name: String): File {
        val n = name.trim()
        require(n.isNotEmpty() && n !in listOf(".", "..", ".mjr-trash") && n.none { it == '/' || it == '\\' || it.code < 32 }) { "Nama tidak valid." }
        return inside(File(inside(dir, true), n))
    }
    private fun unique(dir: File, name: String): File {
        var f = child(dir, name)
        var n = 2
        while (f.exists()) f = child(dir, "${name.substringBeforeLast('.', name)} (${n++})" + if (name.contains('.') && !name.startsWith(".")) "." + name.substringAfterLast('.') else "")
        return f
    }
    private fun favorites(): Set<String> = prefs.getStringSet(root.path, emptySet()).orEmpty().toSet()
    fun favorite(file: File) = file.path in favorites()
    private fun toggle(file: File) {
        inside(file)
        val list = favorites().toMutableSet()
        if (!list.add(file.path)) list.remove(file.path)
        prefs.edit().putStringSet(root.path, list).apply()
    }
    private fun notifyError(e: Throwable) {
        AlertDialog.Builder(context).setTitle("Operasi gagal").setMessage(e.message ?: "Tidak berhasil.").setPositiveButton("OK", null).show()
    }
    private fun attempt(block: () -> Unit) { runCatching { block(); changed() }.onFailure(::notifyError) }
    private fun ask(title: String, value: String = "", action: (String) -> Unit) {
        val edit = EditText(context).apply { setText(value); setSingleLine() }
        AlertDialog.Builder(context).setTitle(title).setView(edit).setNegativeButton("Batal", null)
            .setPositiveButton("OK") { _, _ -> attempt { action(edit.text.toString()) } }.show()
    }
    private fun chooseFolder(dir: File = root, action: (File) -> Unit) {
        val folders = dir.listFiles().orEmpty().filter { it.isDirectory && visible(it) }.sortedBy { it.name.lowercase() }
        val names = listOf("Pilih folder ini") + (if (dir != root) listOf("↑ Folder atas") else emptyList()) + folders.map { it.name }
        AlertDialog.Builder(context).setTitle(dir.relativeTo(root).path.ifEmpty { "Folder unduhan" })
            .setItems(names.toTypedArray()) { _, idx ->
                if (idx == 0) attempt { action(inside(dir, true)) }
                else if (dir != root && idx == 1) chooseFolder(dir.parentFile ?: root, action)
                else chooseFolder(folders[idx - if (dir == root) 1 else 2], action)
            }.setNegativeButton("Batal", null).show()
    }
    fun showFolderTools(dir: File, open: (File) -> Unit) {
        AlertDialog.Builder(context).setTitle("File Saya")
            .setItems(arrayOf("Folder baru", "Favorit", "Baru Dihapus")) { _, i ->
                when (i) {
                    0 -> ask("Nama folder") { require(child(dir, it).mkdir()) { "Folder sudah ada atau tidak dapat dibuat." } }
                    1 -> {
                        val files = favorites().map(::File).filter(::visible).sortedBy { it.name.lowercase() }
                        AlertDialog.Builder(context).setTitle("Favorit")
                            .setItems(files.map { it.relativeTo(root).path }.toTypedArray()) { _, j -> open(files[j]) }
                            .setNegativeButton("Tutup", null).show()
                    }
                    2 -> showTrash()
                }
            }.setNegativeButton("Tutup", null).show()
    }
    fun show(file: File) {
        if (!visible(file)) return
        val actions = mutableListOf<Pair<String, () -> Unit>>()
        actions += "Ubah nama" to { ask("Nama baru", file.name) { name ->
            val dest = child(file.parentFile!!, name)
            require(!dest.exists() && inside(file).renameTo(dest)) { "Nama sudah ada atau perubahan gagal." }
            if (favorite(file)) { toggle(file); toggle(dest) }
        } }
        actions += "Pindah ke folder" to { chooseFolder { dir ->
            val src = inside(file)
            require(dir != src.parentFile && dir != src && !dir.path.startsWith(src.path + File.separator)) { "Folder tujuan tidak valid." }
            val dest = unique(dir, src.name)
            require(src.renameTo(dest)) { "Pindah gagal; sumber tetap ada." }
            if (favorite(file)) { toggle(file); toggle(dest) }
        } }
        actions += (if (favorite(file)) "Hapus favorit" else "Tambah favorit") to { attempt { toggle(file) } }
        if (file.isFile) {
            actions += "Preview / editor teks" to { preview(file) }
            actions += "Info" to {
                AlertDialog.Builder(context).setTitle(file.name).setMessage("Ukuran: ${file.length()} byte\nPath: ${file.relativeTo(root).path}")
                    .setPositiveButton("OK", null).show()
            }
            actions += "Kompres ZIP" to { attempt {
                val source = inside(file)
                require(source.length() <= 20L * 1024 * 1024) { "Gunakan aplikasi arsip untuk file lebih dari 20 MB." }
                val dest = unique(file.parentFile!!, file.nameWithoutExtension + ".zip")
                try {
                    ZipOutputStream(dest.outputStream()).use { zip -> zip.putNextEntry(ZipEntry(source.name)); source.inputStream().use { it.copyTo(zip) }; zip.closeEntry() }
                } catch (e: Exception) { dest.delete(); throw e }
            } }
        }
        actions += "Pindah ke Baru Dihapus" to { delete(file) }
        AlertDialog.Builder(context).setTitle(file.name)
            .setItems(actions.map { it.first }.toTypedArray()) { _, i -> actions[i].second() }
            .setNegativeButton("Tutup", null).show()
    }
    private fun preview(file: File) {
        runCatching {
            inside(file)
            if (file.extension.lowercase() in setOf("png", "jpg", "jpeg", "webp", "bmp")) {
                val opts = BitmapFactory.Options().apply { inJustDecodeBounds = true }
                BitmapFactory.decodeFile(file.path, opts)
                require(opts.outWidth > 0 && opts.outHeight > 0) { "Gambar tidak dapat dibaca." }
                var sample = 1
                while (maxOf(opts.outWidth, opts.outHeight) / sample > 1600) sample *= 2
                val image = ImageView(context).apply {
                    setImageBitmap(BitmapFactory.decodeFile(file.path, BitmapFactory.Options().apply { inSampleSize = sample }))
                    adjustViewBounds = true; maxHeight = 900
                }
                AlertDialog.Builder(context).setTitle(file.name).setView(image).setPositiveButton("Tutup", null).show()
            } else {
                require(file.length() <= 1024 * 1024) { "Editor hanya untuk UTF-8 hingga 1 MB." }
                val original = file.readBytes()
                val text = Charsets.UTF_8.newDecoder().onMalformedInput(CodingErrorAction.REPORT).onUnmappableCharacter(CodingErrorAction.REPORT).decode(ByteBuffer.wrap(original)).toString()
                require(!text.contains('\u0000')) { "Bukan file teks." }
                val edit = EditText(context).apply { setText(text); minLines = 8; gravity = android.view.Gravity.TOP }
                AlertDialog.Builder(context).setTitle("Edit " + file.name).setView(ScrollView(context).apply { addView(edit) })
                    .setNegativeButton("Tutup", null).setPositiveButton("Simpan") { _, _ -> attempt {
                        inside(file)
                        require(file.length() == original.size.toLong() && file.readBytes().contentEquals(original)) { "File berubah; buka ulang." }
                        val updated = edit.text.toString().toByteArray()
                        require(updated.size <= 1024 * 1024) { "Teks terlalu besar." }
                        val atomic = android.util.AtomicFile(file)
                        val output = atomic.startWrite()
                        try { output.write(updated); atomic.finishWrite(output) } catch (e: Exception) { atomic.failWrite(output); throw e }
                    } }.show()
            }
        }.onFailure(::notifyError)
    }
    fun delete(file: File) {
        AlertDialog.Builder(context).setTitle("Pindah ke Baru Dihapus?")
            .setMessage(file.name).setNegativeButton("Batal", null).setPositiveButton("Pindah") { _, _ -> attempt {
                val src = inside(file)
                require(trash.canonicalFile == trash.absoluteFile) { "Folder sampah tidak aman." }
                val entry = File(trash, UUID.randomUUID().toString())
                require(entry.mkdirs()) { "Tidak dapat membuat tempat sampah." }
                val payload = File(entry, "payload")
                try {
                    File(entry, "meta.json").writeText(JSONObject().put("path", src.relativeTo(root).path).toString())
                    require(src.renameTo(payload)) { "Pindah gagal; sumber tetap ada." }
                } catch (e: Exception) { if (!payload.exists()) entry.deleteRecursively(); throw e }
            } }.show()
    }
    private fun showTrash() {
        if (trash.canonicalFile != trash.absoluteFile) return
        val entries = trash.listFiles().orEmpty().mapNotNull { entry ->
            runCatching {
                require(entry.canonicalFile == entry.absoluteFile && entry.isDirectory)
                val relative = JSONObject(File(entry, "meta.json").readText()).getString("path")
                val dest = inside(File(root, relative))
                val payload = File(entry, "payload")
                require(payload.exists() && payload.canonicalFile == payload.absoluteFile)
                Triple(entry, payload, dest)
            }.getOrNull()
        }
        AlertDialog.Builder(context).setTitle("Baru Dihapus")
            .setItems(entries.map { it.third.relativeTo(root).path }.toTypedArray()) { _, i ->
                val (entry, payload, dest) = entries[i]
                AlertDialog.Builder(context).setTitle(dest.name).setItems(arrayOf("Pulihkan", "Hapus permanen")) { _, j ->
                    if (j == 0) attempt {
                        val target = unique(dest.parentFile!!, dest.name)
                        require(target.parentFile!!.isDirectory || target.parentFile!!.mkdirs()) { "Folder asal tidak dapat dibuat." }
                        require(payload.renameTo(target)) { "Pemulihan gagal." }
                        File(entry, "meta.json").delete(); entry.delete()
                    } else AlertDialog.Builder(context).setTitle("Hapus permanen?")
                        .setMessage("Tidak dapat dipulihkan.").setNegativeButton("Batal", null)
                        .setPositiveButton("Hapus") { _, _ -> attempt {
                            fun removeSafe(f: File) {
                                // Delete links themselves, never follow them.
                                if (f.canonicalFile == f.absoluteFile && f.isDirectory) f.listFiles().orEmpty().forEach(::removeSafe)
                                require(f.delete()) { "Penghapusan gagal." }
                            }
                            removeSafe(payload); removeSafe(entry)
                        } }.show()
                }.setNegativeButton("Batal", null).show()
            }.setNegativeButton("Tutup", null).show()
    }
}
