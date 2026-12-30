<div align="center">
  <img src="docs/assets/displaysc.png" width="112" alt="DisplaySC 로고">

  # DisplaySC

  **태블릿을 나만의 확장 모니터로.**

  사용하지 않는 Android 태블릿을 Windows의 두 번째, 세 번째 모니터로 활용하세요.

  [![Release](https://img.shields.io/github/v/release/SyunChann/DisplaySC?label=Release)](https://github.com/SyunChann/DisplaySC/releases/latest)
  [![Build](https://github.com/SyunChann/DisplaySC/actions/workflows/build.yml/badge.svg)](https://github.com/SyunChann/DisplaySC/actions/workflows/build.yml)
  [![License](https://img.shields.io/badge/license-MIT-087D70)](LICENSE)

  **[Windows 다운로드](https://github.com/SyunChann/DisplaySC/releases/latest/download/DisplaySC-Setup-x64.exe) · [Android 다운로드](https://github.com/SyunChann/DisplaySC/releases/latest/download/DisplaySC-Android.apk)**

  [주요 기능](#주요-기능) · [설치 및 연결](#설치-및-연결) · [권장 설정](#권장-설정) · [문제 해결](#문제-해결) · [개발자 가이드](#개발자-가이드)
</div>

---

## DisplaySC란?

DisplaySC는 Android 태블릿을 Windows PC의 **독립적인 확장 모니터**로 사용할 수 있도록 만든 무료 오픈소스 프로그램입니다.

기존 화면을 복제하는 것이 아니라 별도의 작업 공간을 추가하므로, 태블릿에 문서, 메신저, 영상, 개발 도구 등을 띄워 놓고 PC의 메인 화면과 함께 사용할 수 있습니다. Sunshine이나 Moonlight 같은 별도 스트리밍 앱은 필요하지 않습니다.

## 주요 기능

| 기능 | 설명 |
| --- | --- |
| 확장 모니터 | 기존 물리 모니터를 유지하고 태블릿에 별도의 화면 추가 |
| USB / Wi-Fi | 케이블 연결 또는 같은 네트워크에서 무선 연결 |
| 해상도 및 주사율 설정 | 태블릿 비율에 맞는 해상도, 최대 144Hz 설정 |
| 부드러운 화면 | 하드웨어 인코딩 우선, 저지연 화면 전송 |
| 자동 화면 관리 | 연결 시 가상 화면 활성화, 연결 종료 시 비활성화 |
| 편리한 사용 | 한국어 UI, 시스템 트레이, 연결 프로필, 다크 모드, 업데이트 확인, PC 자동 검색 및 신뢰 태블릿 등록 |
| 실시간 상태 | FPS, 전송량, PC 처리 시간과 Android 성능 통계 |

> 최대 주사율과 실제 전송·표시 성능은 드라이버, PC 및 태블릿 성능에 따라 다릅니다. 144FPS 실기기 전송은 아직 검증되지 않았습니다.

## 다운로드

| 플랫폼 | 파일 |
| --- | --- |
| Windows 11 (64비트) | [DisplaySC-Setup-x64.exe](https://github.com/SyunChann/DisplaySC/releases/latest/download/DisplaySC-Setup-x64.exe) |
| Android 8.0 이상 (APK 최소 지원 버전) | [DisplaySC-Android.apk](https://github.com/SyunChann/DisplaySC/releases/latest/download/DisplaySC-Android.apk) |

[전체 릴리스 및 변경 사항](https://github.com/SyunChann/DisplaySC/releases)

Windows 설치 프로그램에는 .NET 런타임이 포함되어 있어 별도의 SDK, PowerShell 명령 또는 소스 빌드가 필요하지 않습니다.

> **설치 전 확인:** Windows 설치 파일은 코드 서명되지 않았으며 Android APK는 디버그 서명입니다. 공식 저장소의 릴리스인지 확인하고, 제공된 SHA256SUMS.txt로 파일을 검증하세요. Android 최소 OS 버전은 빌드 설정 기준이며 모든 기기에서의 동작을 보장하지 않습니다.

## 설치 및 연결

### 1. 최초 설치

1. PC에 Windows 설치 프로그램을 실행하고 관리자 권한을 승인합니다.
2. [Virtual Display Driver 공식 릴리스](https://github.com/VirtualDrivers/Virtual-Display-Driver/releases)에서 호환되는 서명된 MTT VDD를 설치하고 가상 모니터 수를 1개로 설정합니다. 최초 한 번만 필요합니다.
3. 태블릿에 Android APK를 설치합니다.

다른 가상 모니터 프로그램(SuperDisplay 등)은 연결 전에 종료하세요. MTT VDD는 DisplaySC 설치 프로그램에 포함되지 않습니다.

### 2. 연결 방식 선택

| | Wi-Fi | USB (ADB) |
| --- | --- | --- |
| 준비 | PC와 태블릿이 통신 가능한 동일 LAN | 데이터 케이블, USB 디버깅 승인, [ADB 설치](https://developer.android.com/tools/releases/platform-tools) |
| 앱에 입력할 주소 | Windows 프로그램에 표시된 PC IP | `127.0.0.1` |
| 특징 | 무선 사용 가능 | 케이블로 연결, Wi-Fi 불필요 |

USB 테더링을 사용할 경우에는 Windows에서 Wi-Fi / USB 테더링 방식을 선택하고 해당 LAN 주소를 사용합니다.

### 3. 실제 연결

1. PC에서 **DisplaySC**를 실행하고 관리자 권한을 승인합니다.
2. **가상 모니터 자동 생성 및 제거**를 체크합니다.
3. 해상도, 주사율, 연결 방식을 선택합니다.
4. **연결 시작**을 누릅니다.
5. 태블릿 앱에서 **PC 자동 검색**으로 선택하거나 PC 주소를 입력하고, 첫 연결에는 6자리 연결 코드와 PC에 표시된 16자리 인증 지문을 입력합니다. **이 PC 기억하기**를 사용하면 이후에는 코드 없이 접속할 수 있습니다.

첫 연결은 1920×1200 / 60Hz / 40Mbps로 시작하는 것을 권장합니다. 정상 동작을 확인한 후 120Hz로 올려보세요.

### 4. 확장 모니터 사용

연결이 완료되면 Windows 설정 → 시스템 → 디스플레이에서 태블릿 화면의 위치를 배치합니다. 필요한 경우 **이 디스플레이 확장**을 선택하세요. 태블릿을 주 모니터로 지정하지 마세요.

PC 창을 태블릿 화면으로 옮기면 일반 보조 모니터처럼 사용할 수 있습니다.

## 권장 설정

| 사용 목적 | 해상도 | 목표 주사율 | 비트레이트 |
| --- | --- | ---: | ---: |
| 처음 연결 / 문서 작업 | 1920×1200 | 60Hz | 25–40 Mbps |
| **부드러운 화면 (추천)** | **1920×1200** | **120Hz** | **25–40 Mbps** |
| 고해상도 작업 | 2560×1600 | 60 / 120Hz | 40–60 Mbps |
| 최대 해상도 실험 | 2944×1840 | 120 / 144Hz | 60–80 Mbps |

지원되는 해상도와 주사율은 VDD 및 태블릿에 따라 다릅니다. 정적인 화면에서는 전송 FPS가 낮아질 수 있으며 정상적인 동작입니다. 끊김이 심하면 비트레이트와 주사율을 낮추세요.

## 일상 사용 및 업데이트

- v0.3.7은 PC/Android 모두 업데이트해야 연결됩니다. 서버를 시작한 뒤 태블릿에서 PC 자동 검색을 누릅니다. 검색이 막힌 환경에서는 IP를 직접 입력하세요. 첫 연결은 PC 화면의 인증 지문을 직접 확인해야 합니다. USB도 동일한 TLS 인증을 사용합니다.
- 등록된 PC는 코드 입력을 생략할 수 있습니다. 한 PC당 한 태블릿 등록을 지원하며 새 등록은 이전 등록을 교체합니다. PC의 **신뢰 태블릿 등록 해제**는 서버 종료 상태에서 사용하고 태블릿에서는 **등록 삭제**를 누릅니다. 등록 해제 후 재인증이 필요합니다.
- TLS의 실제 120FPS 처리량 및 실기기 무선 검색은 추가 검증이 필요합니다.

- Windows 창의 **X 또는 최소화** 버튼을 누르면 시스템 트레이로 이동하며 연결이 유지됩니다.
- 트레이 아이콘을 더블클릭하면 창이 다시 열립니다.
- **서버 종료** 또는 태블릿 우측 하단 X로 연결을 종료할 수 있습니다. Android 통계는 옆 ≡ 버튼으로 표시하거나 숨깁니다.
- 프로그램을 완전히 종료하려면 트레이 메뉴의 **프로그램 종료**를 선택합니다.
- 마지막 연결 방식, 해상도, 주사율, 비트레이트 등의 설정은 자동으로 저장됩니다.
- v0.3.6부터 Windows **프로필 및 앱 설정**에서 이름별 연결 프로필을 저장/불러오기/삭제할 수 있습니다. 연결 코드는 저장하지 않습니다.
- Windows 및 Android에서 현재 버전 표시, 수동 업데이트 확인, 공식 다운로드 페이지 열기, 라이트/다크 모드 전환을 지원합니다. 설치는 수동이며 자동 업데이트 실행은 하지 않습니다.
- Windows **로그인 시 트레이로 실행**은 기본 `Program Files\\DisplaySC` 설치본에서만 선택할 수 있습니다. 현재 관리자 사용자의 로그온 작업을 등록하며 서버는 자동 실행하지 않습니다. 제거 시 현재 사용자 작업을 지웁니다. 다른 계정에서 등록한 작업은 해당 계정에서 먼저 해제하세요.
- 자동 모드의 **가상 모니터 배치 저장**을 사용하면 정상적인 연결 해제 때 VDD의 좌표를 저장합니다. 다음 연결 때 같은 물리 모니터 ID/크기/좌표와 동일 VDD 해상도에서만 복원합니다. 기존 화면과 겹치거나 분리되는 배치는 적용하지 않습니다. 실제 Windows 드라이버에서 배치 복원은 추가 검증이 필요합니다.
- v0.3.5부터 일시 TCP 끊김 후 자동 모드 가상 모니터를 15초 유지하여 재접속 시 기존 화면을 재사용할 수 있습니다. PC/Android 모두 업데이트해야 수동 종료 제어를 지원합니다.
- v0.3.4부터 자동 모드의 연결/해제 시 기존 물리 모니터에 있던 일반 창 위치와 최대화 상태를 가능한 범위에서 복원합니다. 고급 설정에서 **기존 모니터 창 위치 유지**를 끌 수 있습니다.
- v0.3.3부터 연결 중 PC 절전/화면 꺼짐 방지(고급 설정)와 Android 자동 재연결 옵션을 사용할 수 있습니다. 자동 재연결은 인증된 세션의 예기치 않은 종료 후 최대 3회 시도하며, 태블릿 X/뒤로 가기/백그라운드 전환 시 중단됩니다.
- 업데이트는 기존 버전을 완전히 종료한 후 새 설치 파일을 같은 위치에 설치하면 됩니다. 제거는 Windows의 설치된 앱에서 가능합니다.

자동 모드에서는 태블릿 연결 종료 시 가상 화면도 비활성화되며, v0.3.2부터 정상적으로 비활성화된 상태는 재부팅 후에도 유지됩니다. 이전 버전에서 업데이트한 경우 최초 1회 자동 모드로 **연결 시작 → 서버 종료**를 실행하면 설정이 적용됩니다. 태블릿을 연결하지 않아도 됩니다. PC를 끄기 전 서버를 정상 종료하세요.

## 문제 해결

| 증상 | 확인할 사항 |
| --- | --- |
| 가상 화면이 보이지 않음 | MTT VDD 설치 및 자동 모드, 관리자 권한 확인. 연결 전에는 가상 화면이 없어도 정상 |
| Wi-Fi 연결 실패 | 같은 LAN인지, 태블릿에 입력한 PC IP와 개인 네트워크 방화벽 확인 |
| USB 연결 실패 | 데이터 케이블과 USB 디버깅 승인 확인 |
| 화면이 잘리거나 해상도 적용 실패 | 태블릿 비율에 맞는 지원 해상도 및 Windows 확장 배치 확인 |
| 화면 끊김 | 비트레이트 및 주사율 낮추기, USB 연결 비교, 고급 설정의 저지연 옵션 비교 |
| 기존 모니터의 창 위치 변경 | v0.3.4 Windows 업데이트 후 고급 설정의 기존 모니터 창 위치 유지 옵션 확인 |
| 장시간 사용 후 연결 종료 | v0.3.3 이상으로 PC와 APK 모두 업데이트. 서버 로그에서 TCP 시간 초과/DXGI 오류 확인 |
| 연결 종료 후 가상 화면이 남음 | 서버를 정상 종료한 뒤 자동 모드 재시작 또는 장치 관리자에서 MTT VDD만 비활성화 |

v0.3.7은 TLS 1.2/1.3으로 영상과 인증을 암호화합니다. 그래도 Wi-Fi 연결은 신뢰할 수 있는 LAN에서만 사용하고 공유기 포트 포워딩으로 인터넷에 노출하지 마세요.

---

## 개발자 가이드

아래는 기술 구조, 성능 측정, 소스 빌드 및 프로젝트 유지보수를 위한 상세 문서입니다.

[![.NET](https://img.shields.io/badge/.NET-8-512BD4)](https://dotnet.microsoft.com/download/dotnet/8.0)
[![Android](https://img.shields.io/badge/Android-Kotlin-3DDC84)](https://developer.android.com/)

- Windows: C# / .NET 8 / WPF / DXGI Desktop Duplication / D3D11 / Media Foundation
- Android: Kotlin / MediaCodec / SurfaceView (최소 SDK 26, 대상 SDK 34)
- 전송: TCP 기반 자체 TDSP v2 프로토콜 / USB ADB reverse / LAN
- 디스플레이: 호환되는 서명된 MTT VDD, Configuration Manager 기반 장치 제어

### 가상 디스플레이 및 연결 세부 사항

자동 모드는 태블릿 인증 성공 후 MTT VDD를 활성화하고 독립된 화면을 구성합니다. 물리 모니터와 GPU 드라이버에는 상태 변경을 수행하지 않습니다. MTT VDD 최초 식별 후 정확한 장치 인스턴스 및 하드웨어 ID를 다시 검증하며 활성화·비활성화를 수행합니다. v0.3.2에서는 Windows 10 이상 Configuration Manager의 `CM_DISABLE_PERSIST`를 사용하고 `ConfigFlags`를 읽어 재부팅 후 비활성화 유지 설정까지 확인합니다. 정상 종료를 거치지 않고 시스템 전원이 차단되거나 드라이버가 재설치되면 가상 모니터가 다시 활성화될 수 있습니다.

수동 모드에서는 자동 생성 체크를 해제하고 이미 활성화된 독립 가상 화면과 지원 모드를 선택한 뒤 **가상 화면에 적용**을 누릅니다.

- USB: `adb.exe`가 PATH 또는 Android SDK에 있어야 합니다. 단일 USB 장치를 연결하고 태블릿 RSA 승인창을 승인합니다. `adb devices` 결과가 `device`인지 확인합니다.
- Wi-Fi: PC의 실제 LAN IPv4 주소를 사용하며 개인 네트워크 방화벽에서 TCP 47800 및 자동 검색용 UDP 47801을 허용해야 합니다. 설치 프로그램은 방화벽 및 드라이버를 자동 변경하지 않습니다.
- 저지연 파이프라인은 기본 활성화되어 있습니다. 문제가 발생하면 고급 설정에서 해제한 뒤 다시 연결합니다.

### GPU 색상 변환 (실험)

고급 설정 → 색상 변환 방식에서 **자동 / GPU / CPU**를 선택할 수 있습니다.
자동 모드는 D3D11 compute shader를 우선 사용하며 초기화나 실행 오류 시 같은 세션에서 CPU 경로로 전환합니다. GPU 강제 모드는 실패를 로그에 기록하고 세션을 종료합니다.

- GPU 경로: BGRA 화면을 GPU에서 NV12로 변환하고 NV12만 읽어 기존 H.264 인코더에 전달합니다. 커서 합성도 GPU에서 처리합니다.
- CPU 경로: 기존 BGRA 읽기 및 CPU 변환을 그대로 유지합니다.
- 현재는 NV12의 CPU 메모리 읽기 및 MFT 입력 복사가 남아 있어 **완전한 Zero-copy는 아닙니다**.
- GPU 로그의 읽기 시간에는 셰이더 완료 대기가 포함될 수 있습니다. CPU/GPU 비교는 읽기+변환 합계, 캡처~전송 완료와 실측 FPS를 기준으로 하세요.
- WARP 소프트웨어 D3D11에서 셰이더 결과와 CPU 변환 결과를 비교하는 테스트: `TabletDisplay.Server.exe --test-gpu` 또는 `./build.ps1 -TestGpu`. 실제 GPU 성능은 별도 측정 필요.

### 실측 성능

사용자 PC와 태블릿에서 2026-12-29에 측정한 서버 로그 기준입니다.

| 테스트 환경 | 관측 결과 |
| --- | --- |
| RTX 4070 SUPER / Windows 11 + Lenovo Xiaoxin Pad Pro 12.7 (2025) | 자동 가상 모니터 연결 확인 |
| 1920×1200 / 120Hz, TestUFO로 화면 갱신 | PC 캡처·입력·전송 각 약 119.9 FPS |
| 저지연 파이프라인 | 캡처→전송 호출 완료 약 8.2–8.9ms, 관측 구간 원본 교체 0장 |
| GPU 색상 변환 개선 후 마우스 움직임 | 갱신이 충분한 구간에서 약 120FPS, PC 캡처→전송 호출 완료 약 4.2–4.4ms |
| Wi-Fi 직접 ping 30회 | 평균 5ms, 최대 10ms, 손실 0% |

이는 특정 환경에서 측정한 결과로 모든 장치에서 동일한 성능을 보장하지 않습니다. **PC 전송 FPS와 태블릿 실제 표시 FPS는 다르며**, PC 처리 시간과 ping은 종단 간 화면 지연을 의미하지 않습니다. 태블릿 출력과 실제 화면 지연은 추가 측정이 필요합니다.

### 동작 구조

```mermaid
flowchart LR
    A["Windows 확장 화면<br/>MTT VDD"] --> B["DXGI 캡처"]
    B --> C["BGRA → NV12<br/>최신 원본 1장"]
    C --> D["Media Foundation<br/>H.264 인코더"]
    D --> E["TCP<br/>USB / Wi-Fi"]
    E --> F["Android MediaCodec"]
    F --> G["SurfaceView"]
```

캡처/색 변환과 인코딩/전송을 분리하고 비동기 인코더를 사용합니다. H.264 의존성을 유지하기 위해 압축된 프레임은 임의 폐기하지 않습니다. Android 저지연 모드는 디코딩된 출력만 교체할 수 있으며 성능 통계를 제공합니다.

NVIDIA 하드웨어 인코딩은 Media Foundation을 경유하며 NVENC SDK를 직접 사용하는 것은 아닙니다. 실제 하드웨어 인코더는 서버 로그 및 GPU Video Encode 사용률로 확인하세요.

### 소스에서 빌드

Windows PowerShell에서 다음을 실행합니다.

```powershell
git clone https://github.com/SyunChann/DisplaySC.git
cd DisplaySC
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

PC 빌드에는 .NET 8 SDK가 필요합니다. Android까지 빌드하려면 JDK 17, Android SDK Platform 34, Gradle 8.7 및 `ANDROID_HOME` 또는 `android/local.properties` 설정이 필요합니다.

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1 -Android
```

| 산출물 | 경로 |
| --- | --- |
| Windows 관리자 | `dist/pc/TabletDisplay.exe` |
| Windows 서버 | `dist/pc/server/TabletDisplay.Server.exe` |
| Android APK | `dist/android/DisplaySC-debug.apk` |

설치 프로그램까지 직접 빌드하려면 Inno Setup 6.4 이상을 설치한 뒤:
```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1 -Installer
```
결과: `dist/installer/DisplaySC-Setup-x64.exe`. CI는 설치 → 포함된 서버 WARP 테스트 → 제거 검증도 수행합니다.

관리자 실행:

```powershell
Start-Process ".\dist\pc\TabletDisplay.exe" -Verb RunAs
```

기존 클론은 `git pull --ff-only` 후 다시 빌드하면 됩니다. Android Studio에서 `android/` 프로젝트를 열어 APK만 빌드할 수도 있습니다. Linux 교차 빌드 스크립트는 `./build.sh --android`입니다.

### 설치 프로그램 및 배포

- 설치 프로그램: Inno Setup, Windows 11 x64, .NET 8 self-contained.
- 기본 설치 경로: `C:\Program Files\DisplaySC`.
- 시작 메뉴와 선택적인 바탕 화면 바로 가기를 생성합니다.
- GitHub Actions에서 Windows / Android 빌드, WARP 변환 테스트 및 설치 → 서버 테스트 → 제거 검증을 수행합니다.
- 릴리스 버전은 `installer/version.txt`에서 관리하며 의도적인 릴리스 커밋이 main에 올라가고 빌드가 성공하면 Releases에 EXE, APK, SHA256SUMS.txt가 등록됩니다.
- 개발용 포터블 빌드는 [GitHub Actions](https://github.com/SyunChann/DisplaySC/actions/workflows/build.yml)의 artifact를 이용할 수 있습니다. 포터블 빌드에서는 .NET 8 Desktop Runtime이 별도로 필요합니다.

### 설정 및 로그

| 항목 | 위치 |
| --- | --- |
| 사용자 연결 설정 | `%LOCALAPPDATA%\DisplaySC\settings.json` |
| 서버 파일 로그 | `%LOCALAPPDATA%\DisplaySC\server.log` |
| 실행 로그 | Windows 관리창 → 실행 로그 |

저장 대상: 연결 방식, LAN 주소, 해상도/Hz, 비트레이트, 자동 모니터, 변환, 연결 중 절전 방지 및 창 위치 보존 옵션. 연결 코드는 매 서버 실행마다 새로 생성하며 저장하지 않습니다. 프로그램을 제거해도 개인 설정은 보존됩니다.

v0.3.3부터 새 서버 로그는 UTF-8 BOM으로 기록합니다. 기존 BOM 없는 로그는 `server.pre-v033-*.log`로 보존됩니다. 과거 로그는 `Get-Content <경로> -Encoding UTF8`로 읽으세요.

### 기존 모니터 창 위치 보존 (v0.3.4)

- 가상 화면 활성화/제거 바로 전에 물리 모니터의 보이는 일반 창을 메모리에 기록하고, 구성 변경 후 350ms 대기하여 이동된 창에 한 번만 복원 요청합니다. 연결 중 지속적으로 감시하지 않습니다.
- DisplayConfig의 실제 모니터 장치 경로로 동일한 물리 화면을 식별합니다. 모니터 크기·작업 영역이 호환되지 않거나 창 상태가 달라졌으면 건너뜁니다. 물리 모니터의 해상도/배치는 변경하지 않습니다.
- 태블릿에 있던 창, 최소화·숨겨진 창, 시스템/도구 창, 이동·크기 조절 중인 창, 일부 전체 화면 창은 제외합니다. 최대화 창은 동일 물리 화면 좌표가 유지되는 경우만 복원합니다. Windows Snap 그룹, 타 앱 자체 복원 정책, 사용자 입력과 겹치는 이동은 완벽히 구분할 수 없습니다.
- 복원 요청은 비동기로 수행하므로 성공 로그는 요청이 수락된 창 수이며 실제 반영 여부는 앱과 Windows에 달려 있습니다. 실패 시 스트리밍은 계속하며 창 제목이나 위치를 파일에 저장하지 않습니다. CI 좌표 테스트는 두 동일 모델 모니터의 실제 창 이동을 검증하지 않으므로 사용자 하드웨어에서 확인해야 합니다.

### 재연결 안정성 (v0.3.5)

- TCP 전송 제한을 12초로 조정하고 1초 이상 정체 후 재개된 전송 시간도 로그에 기록합니다. 정상 프레임에는 추가 대기하지 않습니다.
- 인증된 연결에서 TCP 오류가 발생하면 기존 독립 MTT 화면을 최대 15초 유지합니다. 같은 코드 또는 등록 토큰으로 다시 인증하고 동일 장치/모드가 확인되면 캡처와 인코더만 다시 시작합니다. 고급 설정에서 이 기능을 끌 수 있습니다.
- 태블릿의 수동 종료 제어가 서버에 도착하거나 PC 서버를 종료하면 유예 없이 가상 화면을 제거합니다. 연결이 이미 끊겨 제어를 보내지 못했다면 15초 만료 후 제거됩니다. 구형 앱은 수동 종료 제어를 지원하지 않으므로 새 APK 사용을 권장합니다.
- TCP 전송 정체 및 재연결 상태는 PC 로그/상태 표시, 앱 종료 사유는 Android logcat `DisplaySC` 태그에서 확인할 수 있습니다. Wi-Fi 자체의 장애를 해결하는 기능은 아닙니다. 실기기 장애 복구와 창 위치 유지 동작은 별도 확인이 필요합니다.

### 연결 안정성 (v0.3.3)

- TCP 전송 완료 제한은 v0.3.3에서 8초로 완화되었고 v0.3.5에서 12초로 변경(정상 프레임의 대기 시간을 늘리지 않음), TCP KeepAlive 및 시간 초과 원인 로그. 일부 전송된 H.264 패킷은 재전송하지 않고 세션을 끝냅니다.
- DXGI INVALID_CALL / ACCESS_LOST는 동일한 독립 가상 화면의 캡처 객체 재생성으로 최대 3회/30초 복구합니다. 화면이 사라지거나 복구가 실패하면 재연결로 전환합니다.
- Android는 이전에 인증된 세션 종료 후 2/4/8초 간격으로 최대 3회 재접속합니다. 30초 이상 재생한 경우 재시도 횟수를 초기화합니다. 서버를 수동으로 종료한 경우도 TCP 종료로 보이므로 앱에서 재시도를 취소하거나 완료될 때까지 기다릴 수 있습니다. 등록하지 않은 경우 코드가 바뀌면 직접 연결해야 합니다.
- PC 절전 방지 옵션은 인증된 세션 동안만 Windows 전원 요청을 유지하며 명시적인 사용자 잠금/절전은 막지 않습니다. 실제 장시간 연결 및 오류 재현은 사용자 PC/태블릿에서 추가 검증해야 합니다.

v0.3.1부터 가상 모니터 비활성화 소요 시간과 서버 종료 대기 시간을 로그에 기록합니다. 실제 기기에서의 종료 시간은 추가 측정이 필요합니다.

### 제한 및 개발 방향

- 별도 서명된 VDD 설치 필요. 자체 IddCx 드라이버 소스는 아직 실험 단계이며 설치 대상이 아님.
- 물리·주·복제 화면은 전송하지 않음. MTT 이외의 VDD는 호환 여부가 다를 수 있음.
- 144FPS 실기기 전송, GPU 완전 직접 인코딩 경로, 실제 종단 간 화면 지연은 아직 검증되지 않음.
- 오디오, 원격 터치/펜 입력, 인터넷 원격 접속, 서비스 자동 시작 미지원.
- Windows와 Android 모두 v2 프로토콜 호환 버전 사용. 디버그 APK는 배포용 서명 빌드가 아님.

[프로토콜](docs/PROTOCOL.md) · [드라이버 개발 상태](driver/README.md) · [서드파티 고지](THIRD_PARTY_NOTICES.md) · [라이선스](LICENSE)
