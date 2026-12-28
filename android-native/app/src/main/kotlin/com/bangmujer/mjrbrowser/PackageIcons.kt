package com.bangmujer.mjrbrowser

import android.content.Context
import android.graphics.Bitmap
import android.graphics.BitmapFactory
import android.graphics.Canvas
import android.util.LruCache
import java.io.File
import java.util.zip.ZipFile

/** My Files parity iOS v1.3.52. Read archives only; never install or execute them. */
object PackageIcons {
    private val cache = LruCache<String, Bitmap>(64)
    fun load(context: Context, file: File): Bitmap? {
        if (!file.isFile || file.extension.lowercase() !in setOf("apk", "ipa")) return null
        val key = "${file.absolutePath}:${file.length()}:${file.lastModified()}"
        cache.get(key)?.let { return it }
        val icon = runCatching {
            if (file.extension.equals("apk", true)) {
                val pm = context.packageManager
                val info = pm.getPackageArchiveInfo(file.absolutePath, 0)?.applicationInfo
                if (info != null && info.icon != 0) {
                    info.sourceDir = file.absolutePath
                    info.publicSourceDir = file.absolutePath
                    val drawable = info.loadIcon(pm)
                    Bitmap.createBitmap(96, 96, Bitmap.Config.ARGB_8888).also {
                        drawable.setBounds(0, 0, 96, 96)
                        drawable.draw(Canvas(it))
                    }
                } else null
            } else {
                ZipFile(file).use { zip ->
                    val entry = zip.entries().asSequence().filter { item ->
                        val name = item.name.lowercase()
                        !item.isDirectory && name.startsWith("payload/") && name.endsWith(".png") &&
                            (name.contains("appicon") || name.contains("/icon")) && item.size in 1L..4_000_000L
                    }.maxByOrNull { it.size } ?: return@use null
                    val options = BitmapFactory.Options().apply { inJustDecodeBounds = true }
                    zip.getInputStream(entry).use { BitmapFactory.decodeStream(it, null, options) }
                    if (options.outWidth !in 1..4096 || options.outHeight !in 1..4096) return@use null
                    options.inJustDecodeBounds = false
                    options.inSampleSize = 1
                    while (maxOf(options.outWidth, options.outHeight) / options.inSampleSize > 192) options.inSampleSize *= 2
                    zip.getInputStream(entry).use { BitmapFactory.decodeStream(it, null, options) }
                }
            }
        }.getOrNull()
        if (icon != null) cache.put(key, icon)
        return icon
    }
}
