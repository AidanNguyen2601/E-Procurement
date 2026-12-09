import java.util.Properties

plugins {
    id("com.android.application")
    // The Flutter Gradle Plugin must be applied after the Android and Kotlin Gradle plugins.
    id("dev.flutter.flutter-gradle-plugin")
}

// Khóa ký bản phát hành nằm ở android/key.properties (KHÔNG đưa vào git, xem mobile/README.md):
//   storeFile=C:/duong-dan/eproc-release.jks   storePassword=...   keyAlias=eproc   keyPassword=...
val keystoreProperties = Properties().apply {
    val file = rootProject.file("key.properties")
    if (file.exists()) file.inputStream().use { load(it) }
}
val hasReleaseKey = keystoreProperties.getProperty("storeFile") != null
// Đặt EPROC_REQUIRE_RELEASE_KEY=1 ở máy build bản chính thức: thiếu khóa thì dừng, không âm thầm ký bằng khóa debug
val requireReleaseKey = System.getenv("EPROC_REQUIRE_RELEASE_KEY") == "1"

android {
    namespace = "vn.eprocurement.eprocurement_mobile"
    // flutter_local_notifications cần compileSdk 37 trở lên
    compileSdk = maxOf(flutter.compileSdkVersion, 37)
    ndkVersion = flutter.ndkVersion

    compileOptions {
        isCoreLibraryDesugaringEnabled = true
        sourceCompatibility = JavaVersion.VERSION_17
        targetCompatibility = JavaVersion.VERSION_17
    }

    defaultConfig {
        applicationId = "vn.eprocurement.eprocurement_mobile"
        minSdk = flutter.minSdkVersion
        targetSdk = flutter.targetSdkVersion
        versionCode = flutter.versionCode
        versionName = flutter.versionName
    }

    signingConfigs {
        if (hasReleaseKey) {
            create("release") {
                storeFile = file(keystoreProperties.getProperty("storeFile"))
                storePassword = keystoreProperties.getProperty("storePassword")
                keyAlias = keystoreProperties.getProperty("keyAlias")
                keyPassword = keystoreProperties.getProperty("keyPassword")
            }
        }
    }

    buildTypes {
        release {
            if (hasReleaseKey) {
                signingConfig = signingConfigs.getByName("release")
            } else {
                if (requireReleaseKey) {
                    throw GradleException("Thiếu android/key.properties – không build bản phát hành bằng khóa debug (EPROC_REQUIRE_RELEASE_KEY=1).")
                }
                // Chỉ để chạy thử / kiểm tra trên CI. Bản ký bằng khóa debug KHÔNG đưa lên cửa hàng ứng dụng được.
                logger.warn("Chưa có android/key.properties: bản release ký bằng khóa debug.")
                signingConfig = signingConfigs.getByName("debug")
            }
        }
    }
}

kotlin {
    compilerOptions {
        jvmTarget = org.jetbrains.kotlin.gradle.dsl.JvmTarget.JVM_17
    }
}

flutter {
    source = "../.."
}

dependencies {
    coreLibraryDesugaring("com.android.tools:desugar_jdk_libs:2.1.4")
}
