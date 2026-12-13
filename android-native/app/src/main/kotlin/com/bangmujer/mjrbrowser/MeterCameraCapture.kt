package com.bangmujer.mjrbrowser

import android.Manifest
import android.content.Context
import android.content.pm.PackageManager
import android.os.Handler
import android.os.Looper
import android.view.ViewGroup
import android.widget.LinearLayout
import android.widget.Toast
import androidx.appcompat.app.AlertDialog
import androidx.camera.core.CameraSelector
import androidx.camera.core.ImageCapture
import androidx.camera.core.ImageCaptureException
import androidx.camera.core.Preview
import androidx.camera.lifecycle.ProcessCameraProvider
import androidx.camera.view.PreviewView
import androidx.core.content.ContextCompat
import androidx.lifecycle.LifecycleOwner
import java.io.File
import java.util.concurrent.Executors

/**
 * Capture kamera untuk baca meter tahap E2 — pola yang SUDAH ADA di
 * repo ([QrScannerFragment]): permission CAMERA (sudah di manifest),
 * CameraX (`Preview` + `ImageCapture`), `ProcessCameraProvider`.
 *
 * JUJUR — batasnya:
 * - Tidak ada permission launcher baru di jalur ini: izin diminta
 *   lewat layar yang sudah memilikinya (Pindai QR). Kalau izin belum
 *   diberikan, [canAttempt] false dan pemanggil memakai jalur manual
 *   yang sudah ada (ketik angka), dengan penjelasan di dialog.
 * - Tidak ada kunci fokus/exposure ala iOS 1.2.81 di sini; kamera
 *   memakai default CameraX. Itu BERUTANG kalau terbukti dibutuhkan
 *   di perangkat, bukan diklaim ada.
 * - Foto hasil capture TIDAK ditulis permanen: JPEG ditulis ke file
 *   sementara di cacheDir, dibaca menjadi byte di memori, lalu file
 *   sementara dihapus. Foto bukti dari halaman (Site Photo) tidak
 *   pernah disentuh; alur upload halaman tidak disentuh.
 * - Belum divalidasi di perangkat (tidak ada JDK/Android SDK di mesin
 *   ini): dialog pratinjau + tombol ambil foto harus dibuktikan di
 *   perangkat sebelum dipercaya.
 */
object MeterCameraCapture {

    /** True hanya kalau izin kamera sudah ada DAN context adalah LifecycleOwner. */
    fun canAttempt(context: Context): Boolean {
        if (ContextCompat.checkSelfPermission(context, Manifest.permission.CAMERA) !=
            PackageManager.PERMISSION_GRANTED
        ) {
            return false
        }
        return context is LifecycleOwner
    }

    /**
     * Tampilkan dialog pratinjau kamera. [onPhoto] dipanggil di thread
     * utama dengan byte JPEG hasil capture (di memori). [onUnavailable]
     * dipanggil kalau kamera tidak bisa dipakai — pemanggil memakai
     * jalur manual yang sudah ada.
     */
    fun show(
        context: Context,
        onPhoto: (ByteArray) -> Unit,
        onUnavailable: () -> Unit
    ) {
        val lifecycleOwner = context as? LifecycleOwner ?: run {
            onUnavailable()
            return
        }
        val mainHandler = Handler(Looper.getMainLooper())
        val executor = Executors.newSingleThreadExecutor()
        var imageCapture: ImageCapture? = null
        var cameraBound = false

        val previewView = PreviewView(context).apply {
            layoutParams = LinearLayout.LayoutParams(
                ViewGroup.LayoutParams.MATCH_PARENT,
                900
            )
        }
        val box = LinearLayout(context).apply {
            orientation = LinearLayout.VERTICAL
            setPadding(24, 24, 24, 0)
            addView(previewView)
        }

        fun unbindCamera() {
            if (!cameraBound) return
            cameraBound = false
            try {
                ProcessCameraProvider.getInstance(context).get().unbindAll()
            } catch (_: Exception) {
            }
            executor.shutdown()
        }

        val dialog = AlertDialog.Builder(context)
            .setTitle("Ambil foto display meter")
            .setView(box)
            .setPositiveButton("Ambil foto") { _, _ -> }
            .setNegativeButton("Batal", null)
            .setOnDismissListener { unbindCamera() }
            .create()

        try {
            dialog.show()
        } catch (_: Exception) {
            executor.shutdown()
            onUnavailable()
            return
        }

        dialog.getButton(AlertDialog.BUTTON_POSITIVE).setOnClickListener {
            val capture = imageCapture
            if (capture == null) {
                Toast.makeText(context, "Kamera belum siap.", Toast.LENGTH_SHORT).show()
                return@setOnClickListener
            }
            val tempFile = try {
                File.createTempFile("mjr-meter-", ".jpg", context.cacheDir)
            } catch (_: Exception) {
                Toast.makeText(context, "Tidak bisa menyiapkan file foto.", Toast.LENGTH_SHORT).show()
                return@setOnClickListener
            }
            val options = ImageCapture.OutputFileOptions.Builder(tempFile).build()
            capture.takePicture(
                options,
                executor,
                object : ImageCapture.OnImageSavedCallback {
                    override fun onImageSaved(output: ImageCapture.OutputFileResults) {
                        val bytes = try {
                            tempFile.readBytes()
                        } catch (_: Exception) {
                            null
                        } finally {
                            try {
                                tempFile.delete()
                            } catch (_: Exception) {
                            }
                        }
                        mainHandler.post {
                            try {
                                dialog.dismiss()
                            } catch (_: Exception) {
                            }
                            if (bytes != null && bytes.isNotEmpty()) {
                                onPhoto(bytes)
                            } else {
                                Toast.makeText(
                                    context,
                                    "Foto tidak terbaca — ketik angkanya manual.",
                                    Toast.LENGTH_SHORT
                                ).show()
                                onUnavailable()
                            }
                        }
                    }

                    override fun onError(exception: ImageCaptureException) {
                        try {
                            tempFile.delete()
                        } catch (_: Exception) {
                        }
                        mainHandler.post {
                            Toast.makeText(
                                context,
                                "Gagal mengambil foto: " + exception.message,
                                Toast.LENGTH_SHORT
                            ).show()
                        }
                    }
                }
            )
        }

        val providerFuture = ProcessCameraProvider.getInstance(context)
        providerFuture.addListener({
            try {
                val provider = providerFuture.get()
                val preview = Preview.Builder().build().also {
                    it.setSurfaceProvider(previewView.surfaceProvider)
                }
                val capture = ImageCapture.Builder().build()
                imageCapture = capture
                provider.unbindAll()
                provider.bindToLifecycle(
                    lifecycleOwner,
                    CameraSelector.DEFAULT_BACK_CAMERA,
                    preview,
                    capture
                )
                cameraBound = true
            } catch (e: Exception) {
                mainHandler.post {
                    Toast.makeText(context, "Kamera gagal: " + e.message, Toast.LENGTH_SHORT).show()
                    try {
                        dialog.dismiss()
                    } catch (_: Exception) {
                    }
                    onUnavailable()
                }
            }
        }, ContextCompat.getMainExecutor(context))
    }
}
