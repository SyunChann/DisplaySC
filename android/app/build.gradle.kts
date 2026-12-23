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
        versionCode = 1
        versionName = "0.1.0"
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
// 실제 스트리밍 디코딩은 별도 설치되는 Moonlight(GPL-3.0)가 담당한다.
dependencies {
}
