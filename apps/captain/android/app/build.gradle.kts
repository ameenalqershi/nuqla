import java.io.FileInputStream
import java.util.Properties

plugins {
    id("com.android.application")
    // The Flutter Gradle Plugin must be applied after the Android and Kotlin Gradle plugins.
    id("dev.flutter.flutter-gradle-plugin")
}

// The owner's upload key, from android/key.properties (never committed; see docs/KEYS.ar.md).
// Without it a release build is signed with the debug key and can only be installed for testing.
val upload: Properties? = rootProject.file("key.properties").takeIf { it.exists() }?.let { file ->
    Properties().apply { FileInputStream(file).use { stream -> load(stream) } }
}

// Flutter's names of the processors, and Android's.
val processors = mapOf(
    "android-arm" to "armeabi-v7a",
    "android-arm64" to "arm64-v8a",
    "android-x64" to "x86_64",
)

android {
    namespace = "com.nuqla.nuqla_captain"
    compileSdk = flutter.compileSdkVersion
    ndkVersion = flutter.ndkVersion
    sourceSets.getByName("main").java.srcDir(rootProject.file("../../../packages/nuqla_app/android_maps"))

    compileOptions {
        sourceCompatibility = JavaVersion.VERSION_17
        targetCompatibility = JavaVersion.VERSION_17
    }

    defaultConfig {
        // TODO: Specify your own unique Application ID (https://developer.android.com/studio/build/application-id.html).
        applicationId = "com.nuqla.nuqla_captain"
        // You can update the following values to match your application needs.
        // For more information, see: https://flutter.dev/to/review-gradle-config.
        minSdk = flutter.minSdkVersion
        targetSdk = flutter.targetSdkVersion
        versionCode = flutter.versionCode
        versionName = flutter.versionName
        manifestPlaceholders["NUQLA_MAPS_KEY"] = providers.environmentVariable("NUQLA_CAPTAIN_MAPS_KEY").orElse("").get()
        // The libraries of the plugins follow the processors this build is for; without this they
        // carry every processor, also those the app itself was not built for.
        providers.gradleProperty("target-platform").orNull?.let { targets ->
            ndk {
                abiFilters.clear()
                abiFilters.addAll(targets.split(",").map { processors.getValue(it) })
            }
        }
    }

    // The languages of the app and of the phone's own dialogs, not the eighty that the libraries bring.
    androidResources {
        localeFilters += listOf("ar", "en")
    }

    // Compressed in the file, so the download is about half; the phone unpacks them when it installs.
    packaging {
        jniLibs {
            useLegacyPackaging = true
        }
    }

    signingConfigs {
        upload?.let { key ->
            create("upload") {
                keyAlias = key.getProperty("keyAlias")
                keyPassword = key.getProperty("keyPassword")
                storeFile = rootProject.file(key.getProperty("storeFile"))
                storePassword = key.getProperty("storePassword")
            }
        }
    }

    buildTypes {
        release {
            signingConfig = signingConfigs.getByName(if (upload != null) "upload" else "debug")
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
    implementation("com.google.android.gms:play-services-maps:19.2.0")
}
