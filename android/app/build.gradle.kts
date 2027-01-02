plugins {
    id("com.android.application")
    id("org.jetbrains.kotlin.android")
}

android {
    namespace = "com.tabletdisplay.companion"
    compileSdk = 34

    defaultConfig {
        applicationId = "com.tabletdisplay.companion"
        minSdk = 26
        targetSdk = 34
        versionCode = 11
        versionName = "0.3.12"
    }

    buildTypes {
        release {
            isMinifyEnabled = false
        }
    }
    compileOptions {
        sourceCompatibility = JavaVersion.VERSION_17
        targetCompatibility = JavaVersion.VERSION_17
    }
    kotlinOptions {
        jvmTarget = "17"
    }
}

// 외부 라이브러리 의존성 없음: Android 프레임워크 API만 사용한다.
dependencies {
}
