plugins {
    id("com.android.application")
    // The Flutter Gradle Plugin must be applied after the Android and Kotlin Gradle plugins.
    id("dev.flutter.flutter-gradle-plugin")
}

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
    }

    // The owner's upload key, from android/key.properties (never committed; see docs/KEYS.ar.md).
    // Without it a release build is signed with the debug key and can only be installed for testing.
    val upload = rootProject.file("key.properties").takeIf { it.exists() }?.let { file ->
        java.util.Properties().apply { file.inputStream().use { load(it) } }
    }
    signingConfigs {
        if (upload != null) {
            create("upload") {
                keyAlias = upload.getProperty("keyAlias")
                keyPassword = upload.getProperty("keyPassword")
                storeFile = rootProject.file(upload.getProperty("storeFile"))
                storePassword = upload.getProperty("storePassword")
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
