plugins {
    id("com.android.application")
    id("org.jetbrains.kotlin.android")
}

android {
    namespace = "com.bangmujer.mjrbrowser"
    compileSdk = 36

    defaultConfig {
        applicationId = "com.bangmujer.mjrbrowser"
        minSdk = 24
        targetSdk = 36
        versionCode = 1
        versionName = "0.8.30"
    }

    buildTypes {
        release {
            isMinifyEnabled = false
            proguardFiles(
                getDefaultProguardFile("proguard-android-optimize.txt"),
                "proguard-rules.pro"
            )
        }
    }
    compileOptions {
        sourceCompatibility = JavaVersion.VERSION_17
        targetCompatibility = JavaVersion.VERSION_17
    }
    kotlinOptions {
        jvmTarget = "17"
    }
    buildFeatures {
        viewBinding = true
    }
    packaging {
        jniLibs {
            // CI :app:packageDebug (IncrementalSplitterRunnable) gagal
            // intermiten sejak native lib ML Kit OCR masuk (run #379-#382
            // merah, #383 lolos, #384 kambuh; tanpa nested cause di log).
            // Legacy packaging menghindari jalur packaging inkremental
            // untuk .so. Build lokal tanpa ini sukses, jadi ini murni
            // penyesuaian packaging CI; perilaku app tidak berubah.
            useLegacyPackaging = true
        }
    }
    // Shared browser JS: satu sumber di native/shared-js, dicopy ke assets
    // saat build (bukan duplikat di repo). Regenerasi: tools/extract-shared-js.py
    sourceSets {
        getByName("main") {
            assets.srcDirs("src/main/assets", "build/generated/mjr-js")
        }
    }
}

dependencies {
    implementation("androidx.core:core-ktx:1.13.1")
    implementation("androidx.appcompat:appcompat:1.7.0")
    implementation("com.google.android.material:material:1.12.0")
    // v0.8.2: tarik refresh (SwipeRefreshLayout membungkus WebView).
    implementation("androidx.swiperefreshlayout:swiperefreshlayout:1.1.0")
    implementation("androidx.constraintlayout:constraintlayout:2.1.4")
    implementation("androidx.webkit:webkit:1.12.1")
    // Slice 5: SecretStore (EncryptedSharedPreferences), QR (zxing-core
    // encode/decode + ML Kit kamera), CameraX (pindai QR).
    implementation("androidx.security:security-crypto:1.0.0")
    implementation("com.google.zxing:core:3.5.3")
    implementation("com.google.mlkit:barcode-scanning:17.3.0")
    // Tahap E2 (Batch F3): ML Kit Text Recognition, model Latin yang
    // dibundel — pola dependensi yang sama dengan barcode di atas
    // (com.google.mlkit, versi 16.0.1 per dok. resmi ML Kit).
    // Belum divalidasi di perangkat: jangan klaim OCR jalan.
    implementation("com.google.mlkit:text-recognition:16.0.1")
    implementation("androidx.camera:camera-core:1.3.4")
    implementation("androidx.camera:camera-camera2:1.3.4")
    implementation("androidx.camera:camera-lifecycle:1.3.4")
    implementation("androidx.camera:camera-view:1.3.4")
    testImplementation("junit:junit:4.13.2")
    testImplementation("com.google.zxing:core:3.5.3")
    // org.json asli untuk unit test JVM (android.jar hanya stub).
    testImplementation("org.json:json:20240303")
}

// Copy shared-js (*.js saja) ke generated assets sebelum mergeAssets.
val copySharedJs by tasks.registering(Copy::class) {
    from("../../native/shared-js") { include("*.js") }
    into("build/generated/mjr-js")
}
tasks.named("preBuild") { dependsOn(copySharedJs) }
