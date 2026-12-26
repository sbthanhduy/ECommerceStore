plugins {
    alias(libs.plugins.android.application)
    alias(libs.plugins.kotlin.compose)
    alias(libs.plugins.kotlin.serialization)
}

// Set these in ~/.gradle/gradle.properties or with -P on the command line, see README.md
fun setting(name: String): String? = providers.gradleProperty(name).orNull?.takeIf { it.isNotBlank() }

fun quoted(value: String) = "\"$value\""

val keystore = setting("shopKeystore")

android {
    namespace = "com.skinet.shop"
    compileSdk { version = release(37) { minorApiLevel = 0 } }

    defaultConfig {
        // Can't be changed any more once the app is in the Play Store
        applicationId = "com.skinet.shop"
        minSdk = 26
        targetSdk = 37
        versionCode = 1
        versionName = "1.0"
    }

    signingConfigs {
        if (keystore != null) {
            create("release") {
                storeFile = file(keystore)
                storePassword = setting("shopKeystorePassword")
                keyAlias = setting("shopKeyAlias")
                keyPassword = setting("shopKeyPassword")
            }
        }
    }

    buildTypes {
        debug {
            // 10.0.2.2 is how the emulator reaches the computer it runs on
            buildConfigField("String", "API_URL", quoted(setting("shopApiUrl") ?: "http://10.0.2.2:5000/"))
            // Publishable keys are public, this is the test key of the web client
            buildConfigField("String", "STRIPE_KEY", quoted(setting("shopStripeKey") ?: "pk_test_51PeXuWHV9KPhYMymy0FJpQRoP5sPhsN3CmZwIrUcDf9l46nOKFHkqefnDp3nRiBWA0PLkzNvfpvVTCaikCk6V3yH008P5RbZDa"))
            manifestPlaceholders["allowHttp"] = "true"
        }
        release {
            buildConfigField("String", "API_URL", quoted(setting("shopApiUrl").orEmpty()))
            buildConfigField("String", "STRIPE_KEY", quoted(setting("shopStripeKey").orEmpty()))
            manifestPlaceholders["allowHttp"] = "false"
            isMinifyEnabled = true
            isShrinkResources = true
            proguardFiles(getDefaultProguardFile("proguard-android-optimize.txt"))
            signingConfig = signingConfigs.findByName("release")
        }
    }

    compileOptions {
        sourceCompatibility = JavaVersion.VERSION_17
        targetCompatibility = JavaVersion.VERSION_17
    }

    buildFeatures {
        compose = true
        buildConfig = true
    }
}

// Without this check a release would be built that can't reach any server
val releaseIsConfigured = setting("shopApiUrl")?.startsWith("https://") == true && setting("shopStripeKey") != null
tasks.matching { it.name == "preReleaseBuild" }.configureEach {
    val configured = releaseIsConfigured
    doFirst {
        check(configured) { "A release build needs shopApiUrl (starting with https://) and shopStripeKey, see README.md" }
    }
}

dependencies {
    implementation(platform(libs.compose.bom))
    implementation(libs.compose.ui)
    implementation(libs.compose.material3)
    implementation(libs.compose.icons)
    implementation(libs.activity.compose)
    implementation(libs.navigation.compose)
    implementation(libs.lifecycle.runtime.compose)
    implementation(libs.lifecycle.viewmodel.compose)
    implementation(libs.serialization.json)
    implementation(libs.retrofit)
    implementation(libs.retrofit.serialization)
    implementation(libs.okhttp)
    implementation(libs.coil.compose)
    implementation(libs.coil.okhttp)
    implementation(libs.stripe)

    testImplementation(libs.junit)
    testImplementation(libs.coroutines.test)
    testImplementation(libs.okhttp.mockwebserver)
}
