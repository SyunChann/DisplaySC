<div align="center">
  <img src="docs/assets/displaysc.png" width="100" alt="DisplaySC 로고">

  # DisplaySC

  **Android 태블릿을 Windows의 진짜 확장 모니터로.**

  Windows · Android · USB / Wi-Fi · 저지연 H.264

  [![Build](https://github.com/SyunChann/DisplaySC/actions/workflows/build.yml/badge.svg)](https://github.com/SyunChann/DisplaySC/actions/workflows/build.yml)
  [![.NET](https://img.shields.io/badge/.NET-8-512BD4)](https://dotnet.microsoft.com/download/dotnet/8.0)
  [![Android](https://img.shields.io/badge/Android-Kotlin-3DDC84)](https://developer.android.com/)
  [![License](https://img.shields.io/badge/license-MIT-087D70)](LICENSE)

  [다운로드 (Releases)](https://github.com/SyunChann/DisplaySC/releases/latest) · [시작하기](#시작하기) · [권장-설정](#권장-설정) · [성능](#실측-성능) · [빌드](#소스에서-빌드)

</div>

---

## DisplaySC란?

일반 화면 복제가 아닌 **독립된 Windows 확장 화면**을 Android 태블릿으로 전송하는 무료 개인 프로젝트입니다. 기존 두 모니터를 유지한 채 태블릿을 세 번째 모니터로 사용할 수 있습니다. Sunshine, Moonlight 등 별도의 스트리밍 앱은 필요하지 않습니다.

| 기능 | 현재 지원 |
| --- | --- |
| 확장 화면 | 설치된 MTT VDD를 연결 시 자동 활성화, 종료 시 비활성화 |
| 연결 | USB (ADB reverse), 같은 LAN의 Wi-Fi / USB 테더링 |
| 해상도 / 주사율 | 1920×1200 ~ 2944×1840 프리셋, 최대 144Hz 설정 (드라이버 지원 필요) |
| 저지연 전송 | DXGI 캡처, Media Foundation H.264 하드웨어 인코더 우선 |
| 실시간 통계 | PC 전송 FPS·Mbps·처리 시간, Android 수신·디코딩·렌더 통계 |
| 앱 | 한국어 Windows WPF 관리창, Kotlin Android 앱, 통일된 SC 아이콘 |

## 설치 프로그램 (Windows 11 x64)

[GitHub Releases](https://github.com/SyunChann/DisplaySC/releases/latest)에서 `DisplaySC-Setup-x64.exe`를 다운로드하고 실행하세요. 관리자 권한 승인 후 일반적인 설치 창을 통해 설치됩니다.

- Windows 시작 메뉴와 선택적인 바탕 화면 바로 가기를 생성합니다.
- .NET 8 런타임이 포함되어 있어 SDK나 PowerShell 빌드가 필요 없습니다.
- 설치/실행 파일은 현재 코드 서명되지 않았습니다. 출처가 이 프로젝트의 빌드인지 확인한 뒤 실행하세요.
- MTT VDD는 서명된 공식 드라이버를 최초 한 번 별도 설치해야 합니다. USB 연결용 ADB 역시 별도 설치합니다.
- Wi-Fi 연결은 Windows 방화벽의 개인 네트워크 허용 여부를 확인합니다. 설치 프로그램은 방화벽 및 드라이버를 자동 변경하지 않습니다.
- 설치 경로 기본값: `C:\Program Files\DisplaySC`. Windows 설정의 설치된 앱에서 제거할 수 있습니다.
- 업데이트/제거 전 트레이의 **프로그램 종료**를 눌러 서버와 가상 화면을 정리합니다.
- 창의 X 및 최소화 버튼은 시스템 트레이로 숨기며 연결은 유지됩니다. 트레이 아이콘을 더블클릭하거나 메뉴로 복원하고, **프로그램 종료**를 선택해야 실제 종료합니다.
- 마지막 연결 방식, LAN 주소, 해상도/Hz, 비트레이트, 자동 모니터 및 변환 모드를 `%LOCALAPPDATA%\DisplaySC\settings.json`에 저장합니다. 연결 코드는 매 서버 실행 시 새로 생성합니다. 제거해도 개인 설정은 보존됩니다.

## 시작하기

### 1. 준비

- Windows 11 x64 PC와 Android 태블릿
- [Virtual Display Driver 공식 릴리스](https://github.com/VirtualDrivers/Virtual-Display-Driver/releases)에서 호환되는 **서명된 MTT VDD** 설치 (최초 1회)
- [GitHub Releases](https://github.com/SyunChann/DisplaySC/releases/latest)에서 다운로드
  - Windows: `DisplaySC-Setup-x64.exe` 설치 (.NET 런타임 포함)
  - Android: `DisplaySC-Android.apk` 설치 (디버그 서명)
- 개발용 포터블 빌드는 [GitHub Actions](https://github.com/SyunChann/DisplaySC/actions/workflows/build.yml)의 artifact를 이용할 수 있습니다. 포터블 빌드에는 .NET 8 Desktop Runtime이 필요합니다.

VDD는 한 개의 가상 모니터만 생성하도록 설정합니다. 다른 가상 모니터 프로그램(SuperDisplay 등)을 종료하세요. 드라이버는 이 프로젝트에 포함되지 않습니다.

### 2. PC에서 실행

1. 시작 메뉴 또는 바탕 화면에서 **DisplaySC**를 실행하고 관리자 권한을 승인합니다.
2. **가상 모니터 자동 생성 및 제거**를 체크합니다.
3. 해상도 및 주사율, 비트레이트를 선택합니다. 처음에는 1920×1200 / 60Hz로 확인한 뒤 120Hz로 올리세요.
4. USB 또는 Wi-Fi 연결 방식을 선택하고 **연결 시작**을 누릅니다.
5. PC 주소와 6자리 연결 코드가 표시되면 태블릿 앱에서 입력합니다.

### 3. 연결 방식

| | USB | Wi-Fi / USB 테더링 |
| --- | --- | --- |
| 주소 | `127.0.0.1` | PC의 실제 LAN IPv4 |
| 준비 | [ADB platform-tools](https://developer.android.com/tools/releases/platform-tools), USB 디버깅 승인 | PC와 태블릿이 통신 가능한 동일 LAN |
| 연결 | 데이터 케이블, 단일 Android USB 장치 | 개인 네트워크에서 TCP 47800 서버 방화벽 허용 |

USB를 사용할 때는 `adb.exe`가 PATH 또는 Android SDK에 있어야 합니다. 태블릿 RSA 연결 승인창을 승인하세요. Wi-Fi 연결은 신뢰 가능한 LAN에서만 사용하며 공유기 포트 포워딩은 하지 마세요. 영상과 연결 코드는 암호화되지 않습니다.

### 4. 확장 화면 사용 및 종료

태블릿 연결 인증에 성공하면 MTT VDD를 활성화하여 독립 가상 화면을 준비합니다. 최초 연결 시 Windows 설정 → 시스템 → 디스플레이에서 **이 디스플레이 확장**과 위치를 저장해야 할 수 있습니다. 주 화면으로 설정하면 안 됩니다.

태블릿 앱에서 연결 해제하거나 PC에서 서버 종료하면 가상 화면을 비활성화합니다. 물리 모니터나 GPU 드라이버는 변경하지 않습니다. 강제 종료나 장애로 화면이 남으면 다음 자동 시작에서 정리하거나 장치 관리자에서 MTT VDD만 비활성화하세요.

수동 모드: 자동 생성 체크를 해제하고 이미 활성화된 독립 가상 화면과 지원 모드를 선택한 뒤 **가상 화면에 적용**을 누르세요.

## 권장 설정

| 용도 | 해상도 | 목표 Hz / FPS | 비트레이트 |
| --- | --- | ---: | ---: |
| 초기 연결 / 문서 | 1920×1200 | 60 | 25–40 Mbps |
| **반응성과 부드러움** | **1920×1200** | **120** | **25–40 Mbps** |
| 고해상도 | 2560×1600 | 60 / 120 | 40–60 Mbps |
| 최대 해상도 실험 | 2944×1840 | 120 / 144 | 60–80 Mbps |

저지연 파이프라인은 기본 활성화되어 있습니다. 화면 이상 또는 끊김이 발생하면 고급 설정에서 해제하고 다시 연결하세요. 실제 지원 모드는 VDD, 디코더 및 태블릿 디스플레이 능력에 따라 달라집니다. 정적인 화면이나 낮은 프레임의 영상은 120Hz 설정에서도 캡처 FPS가 낮아질 수 있습니다.

## GPU 색상 변환 (실험)

고급 설정 → 색상 변환 방식에서 **자동 / GPU / CPU**를 선택할 수 있습니다.
자동 모드는 D3D11 compute shader를 우선 사용하며 초기화나 실행 오류 시 같은 세션에서 CPU 경로로 전환합니다. GPU 강제 모드는 실패를 로그에 기록하고 세션을 종료합니다.

- GPU 경로: BGRA 화면을 GPU에서 NV12로 변환하고 NV12만 읽어 기존 H.264 인코더에 전달합니다. 커서 합성도 GPU에서 처리합니다.
- CPU 경로: 기존 BGRA 읽기 및 CPU 변환을 그대로 유지합니다.
- 현재는 NV12의 CPU 메모리 읽기 및 MFT 입력 복사가 남아 있어 **완전한 Zero-copy는 아닙니다**.
- GPU 로그의 읽기 시간에는 셰이더 완료 대기가 포함될 수 있습니다. CPU/GPU 비교는 읽기+변환 합계, 캡처~전송 완료와 실측 FPS를 기준으로 하세요.
- WARP 소프트웨어 D3D11에서 셰이더 결과와 CPU 변환 결과를 비교하는 테스트: `TabletDisplay.Server.exe --test-gpu` 또는 `./build.ps1 -TestGpu`. 실제 GPU 성능은 별도 측정 필요.
- Android 연결 종료는 우측 하단 X, 통계는 옆 ≡ 버튼으로 표시하거나 숨길 수 있습니다.

## 실측 성능

사용자 PC와 태블릿에서 2026-12-29에 측정한 서버 로그 기준입니다.

| 테스트 환경 | 관측 결과 |
| --- | --- |
| RTX 4070 SUPER / Windows 11 + Lenovo Xiaoxin Pad Pro 12.7 (2025) | 자동 가상 모니터 연결 확인 |
| 1920×1200 / 120Hz, TestUFO로 화면 갱신 | PC 캡처·입력·전송 각 약 119.9 FPS |
| 저지연 파이프라인 | 캡처→전송 호출 완료 약 8.2–8.9ms, 관측 구간 원본 교체 0장 |
| Wi-Fi 직접 ping 30회 | 평균 5ms, 최대 10ms, 손실 0% |

이는 특정 환경에서 측정한 결과로 모든 장치에서 동일한 성능을 보장하지 않습니다. **PC 전송 FPS와 태블릿 실제 표시 FPS는 다르며**, PC 처리 시간과 ping은 종단 간 화면 지연을 의미하지 않습니다. 태블릿 출력과 실제 화면 지연은 추가 측정이 필요합니다.

## 동작 구조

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

## 소스에서 빌드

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

## 문제 해결

| 증상 | 확인 |
| --- | --- |
| 가상 화면 없음 | 자동 모드인지, MTT VDD 설치 및 관리자 실행 여부 확인. 대기 상태에는 화면이 없어도 정상 |
| 해상도 적용 실패 | 해당 VDD가 선택 모드를 지원하는지 확인. Windows 확장 배치 확인 |
| USB 연결 실패 | `adb devices` 실행, `unauthorized`가 아닌 `device` 상태인지 확인 |
| Wi-Fi 연결 실패 | 같은 LAN인지, 올바른 PC IP 및 개인 네트워크 방화벽 확인 |
| 끊김 / 낮은 FPS | 화면 갱신 테스트, 비트레이트 조정, USB 비교, 저지연 옵션 A/B 테스트 |
| 화면이 남음 | 정상 서버 종료 후 다음 자동 시작 또는 장치 관리자에서 MTT VDD 비활성화 |

관리창에서 **실행 로그**를 펼치면 상세 로그를 확인할 수 있습니다. 서버 파일 로그는 `%LOCALAPPDATA%\DisplaySC\server.log`에 기록됩니다.

## 제한 및 개발 방향

- 별도 서명된 VDD 설치 필요. 자체 IddCx 드라이버 소스는 아직 실험 단계이며 설치 대상이 아님.
- 물리·주·복제 화면은 전송하지 않음. MTT 이외의 VDD는 호환 여부가 다를 수 있음.
- 144FPS 실기기 전송, GPU 완전 직접 인코딩 경로, 실제 종단 간 화면 지연은 아직 검증되지 않음.
- 오디오, 원격 터치/펜 입력, 인터넷 원격 접속, 암호화, 서비스 자동 시작 미지원.
- Windows와 Android 모두 v2 프로토콜 호환 버전 사용. 디버그 APK는 배포용 서명 빌드가 아님.

[프로토콜](docs/PROTOCOL.md) · [드라이버 개발 상태](driver/README.md) · [서드파티 고지](THIRD_PARTY_NOTICES.md) · [라이선스](LICENSE)
