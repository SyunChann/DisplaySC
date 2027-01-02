<div align="center">
  <img src="docs/assets/displaysc.png" width="112" alt="DisplaySC 로고">

  # DisplaySC

  **태블릿을 나만의 확장 모니터로.**

  Windows PC에 Android 태블릿을 연결하여<br>
  두 번째, 세 번째 독립 모니터로 활용하는 무료 오픈소스 프로그램입니다.

  [![Release](https://img.shields.io/github/v/release/SyunChann/DisplaySC?label=Release&color=087D70)](https://github.com/SyunChann/DisplaySC/releases/latest)
  [![Build](https://github.com/SyunChann/DisplaySC/actions/workflows/build.yml/badge.svg)](https://github.com/SyunChann/DisplaySC/actions/workflows/build.yml)
  [![License](https://img.shields.io/badge/license-MIT-087D70)](LICENSE)
  [![Windows](https://img.shields.io/badge/Windows-11%20x64-0078D4)](#다운로드)
  [![Android](https://img.shields.io/badge/Android-8.0%2B-3DDC84)](#다운로드)

  **[Windows 설치 프로그램](https://github.com/SyunChann/DisplaySC/releases/latest/download/DisplaySC-Setup-x64.exe) · [Android APK](https://github.com/SyunChann/DisplaySC/releases/latest/download/DisplaySC-Android.apk)**

  [주요 기능](#주요-기능) · [설치 및 연결](#설치-및-연결) · [권장 설정](#권장-설정) · [문제 해결](#문제-해결) · [개발자 가이드](#개발자-가이드)
</div>

---

## DisplaySC란?

DisplaySC는 기존 모니터의 화면을 복제하지 않습니다. 별도의 Windows 확장 디스플레이를 생성해 태블릿으로 전송하므로 문서, 메신저, 영상, 개발 도구를 태블릿에 배치할 수 있습니다.

Sunshine이나 Moonlight 같은 별도 스트리밍 프로그램은 필요하지 않습니다. 최초 한 번 호환되는 서명된 MTT Virtual Display Driver(VDD)를 설치해야 합니다.

## 주요 기능

| 기능 | 설명 |
| --- | --- |
| 독립 확장 화면 | 태블릿 연결 시 가상 모니터 활성화, 정상 연결 종료 시 제거 |
| USB · Wi-Fi | ADB reverse 또는 같은 LAN의 무선 연결 |
| PC 자동 검색 | Wi-Fi 서버 검색 후 목록에서 원하는 PC 선택 |
| 신뢰 기기 페어링 | 최초 코드와 인증 지문 확인 후 등록, 이후 코드 없이 연결 |
| TLS 암호화 | USB와 Wi-Fi 모두 인증 및 영상 암호화 |
| 자동 화면 모드 | 태블릿 패널 정보와 VDD 지원 목록에서 PC 설정 상한 내 해상도·주사율 자동 선택 (선택 사항) |
| 적응형 비트레이트 | TCP 전송 정체에 따라 지원 인코더의 목표 비트레이트 조정 (실험) |
| 고주사율 | 최대 144Hz 설정, 하드웨어 H.264 인코딩 우선 및 저지연 처리 |
| 연결 안정화 | 일시 장애 시 최대 15초 가상 모니터 유지 및 자동 재연결 |
| 설정 보존 | 연결 프로필, 마지막 설정, 가상 모니터 배치 및 기존 창 위치 보존 |
| 편리한 UI | 한국어, 시스템 트레이, 다크 모드, 선택적 로그인 자동 실행, 업데이트 확인 |
| 성능 통계 | 캡처·전송 FPS, 비트레이트, PC 처리 시간 및 Android 디코딩·Surface 통계 |

> 지원 해상도와 주사율은 VDD 및 기기 성능에 따라 다릅니다. 144FPS 실기기 전송 및 TLS 도입 후 120FPS 성능은 아직 검증되지 않았습니다.

## 다운로드

**현재 릴리스: [v0.3.13 — 종단 간 지연 추정 및 출력 진단](https://github.com/SyunChann/DisplaySC/releases/tag/v0.3.13)**

| 플랫폼 | 요구 사항 | 설치 파일 |
| --- | --- | --- |
| Windows | Windows 11 x64, 관리자 권한 | [DisplaySC-Setup-x64.exe](https://github.com/SyunChann/DisplaySC/releases/latest/download/DisplaySC-Setup-x64.exe) |
| Android | Android 8.0 이상 (최소 SDK 기준) | [DisplaySC-Android.apk](https://github.com/SyunChann/DisplaySC/releases/latest/download/DisplaySC-Android.apk) |

Windows 설치 프로그램에는 .NET 8 런타임이 포함되어 있습니다. 별도의 SDK, PowerShell 또는 소스 빌드는 필요하지 않습니다.

[전체 릴리스](https://github.com/SyunChann/DisplaySC/releases) · [SHA256SUMS.txt](https://github.com/SyunChann/DisplaySC/releases/latest/download/SHA256SUMS.txt) · [Android 서명 인증서 SHA-256](https://github.com/SyunChann/DisplaySC/releases/latest/download/ANDROID-SIGNER-SHA256.txt)

> [!IMPORTANT]
> v0.3.7부터 TLS를 필수로 사용합니다. **v0.3.10 Android는 공식 영구 서명으로 전환합니다.** 이전 디버그 서명 앱은 최초 한 번 제거 후 다시 설치해야 하며 설정과 페어링 정보가 지워질 수 있습니다. 이후 공식 APK는 동일한 서명과 패키지 ID로 업데이트됩니다. Windows v0.3.9와 연결 프로토콜은 동일합니다. Windows EXE는 코드 서명되지 않았으며 공식 Releases의 파일, SHA256 체크섬 및 Android 인증서 지문을 확인하세요.

## 설치 및 연결

### 1. 최초 설치

1. Windows 설치 프로그램을 실행하고 관리자 권한을 승인합니다.
2. [MTT Virtual Display Driver 공식 릴리스](https://github.com/VirtualDrivers/Virtual-Display-Driver/releases)에서 호환되는 서명된 VDD를 설치하고 가상 모니터 수를 **1개**로 설정합니다.
3. 태블릿에 Android APK를 설치합니다.

MTT VDD는 DisplaySC 설치 파일에 포함되지 않습니다. 다른 가상 모니터 프로그램(SuperDisplay 등)은 먼저 종료하세요.

### 2. 연결 방식 선택

| | Wi-Fi / USB 테더링 | USB (ADB) |
| --- | --- | --- |
| 준비 | PC와 태블릿이 통신 가능한 동일 LAN | 데이터 케이블, USB 디버깅 승인, [ADB 설치](https://developer.android.com/tools/releases/platform-tools) |
| Windows 연결 방식 | Wi-Fi / USB 테더링 | USB (ADB) |
| 태블릿 주소 | PC 자동 검색 또는 화면에 표시된 LAN IPv4 | `127.0.0.1` 직접 입력 |
| 방화벽 | 개인 네트워크 TCP 47800, 자동 검색 UDP 47801 | 별도 LAN 통신 불필요 |

### 3. 첫 연결 및 페어링

**Windows**

1. DisplaySC를 실행하고 관리자 권한을 승인합니다.
2. **가상 모니터 자동 생성 및 제거**를 켭니다.
3. 해상도, 주사율, 비트레이트 및 연결 방식을 선택합니다.
4. **연결 시작**을 누릅니다. 이 시점에는 태블릿 인증을 기다리며 가상 모니터를 만들지 않습니다.

**Android**

1. Wi-Fi라면 **PC 자동 검색**을 눌러 PC를 선택합니다. 검색되지 않으면 PC 주소를 직접 입력하세요. USB는 `127.0.0.1`을 입력합니다.
2. Windows 화면에 표시된 **6자리 연결 코드**만 입력하고 연결을 누릅니다. 태블릿에 표시된 **16자리 인증 지문**과 실제 PC 화면의 지문을 모두 비교한 뒤 일치하면 승인하세요. 수동 지문 입력도 가능합니다.
3. 다음에 코드 없이 연결하려면 **이 PC 기억하기**를 체크합니다.
4. **연결**을 누릅니다. 인증이 완료되면 가상 모니터가 생성됩니다.

### 4. 두 번째 연결부터

PC에서 서버를 시작한 후, 태블릿에서 등록된 PC와 주소를 선택하고 **연결**을 누릅니다. 코드 입력은 생략할 수 있습니다.

PC당 최근 등록한 태블릿 한 대를 지원합니다. 새 태블릿을 등록하면 이전 등록 키가 교체됩니다. 등록을 해제하려면 Windows에서 서버를 종료하고 **신뢰 태블릿 등록 해제**, Android에서는 **등록 삭제**를 사용하세요.

### 5. 모니터 위치 설정 및 종료

- Windows 설정 → 시스템 → 디스플레이에서 **이 디스플레이 확장**을 선택하고 원하는 위치로 배치합니다. 태블릿을 주 모니터로 지정하지 마세요.
- 태블릿 우측 하단 **×**는 연결 종료, **≡**는 성능 통계 표시·숨기기입니다.
- PC에서 **서버 종료**를 누르면 가상 모니터를 정리합니다. Windows 창의 X는 프로그램 종료가 아닌 트레이 최소화입니다.
- 완전히 종료하려면 시스템 트레이 메뉴에서 **프로그램 종료**를 선택합니다.

## 권장 설정

| 사용 목적 | 해상도 | 목표 주사율 | 비트레이트 |
| --- | --- | ---: | ---: |
| 처음 연결 / 문서 작업 | 1920×1200 | 60Hz | 25–40Mbps |
| **부드러운 화면 (추천)** | **1920×1200** | **120Hz** | **25–40Mbps** |
| 고해상도 작업 | 2560×1600 | 60 / 120Hz | 40–60Mbps |
| 최대 해상도 실험 | 2944×1840 | 120 / 144Hz | 60–80Mbps |

자동 모드는 Windows에서 **태블릿에 맞춰 해상도 / 주사율 자동 선택**을 켜면 사용할 수 있습니다. 선택한 PC 해상도와 주사율은 상한입니다. **적응형 비트레이트**는 저지연 모드에서 켤 수 있으며 선택한 비트레이트는 상한입니다. 두 옵션은 기본 꺼짐입니다.

첫 연결은 1920×1200 / 60Hz / 40Mbps로 시작하고 안정적이면 120Hz를 시도하세요. 화면이 갱신되지 않을 때 전송 FPS가 떨어지는 것은 정상입니다. 화면이 끊기면 비트레이트 또는 주사율을 낮추거나 USB 연결과 비교하세요.

## 일상 사용 및 설정

| 설정 | 사용 방법 |
| --- | --- |
| 연결 프로필 | Windows의 프로필 및 앱 설정에서 현재 연결 설정 저장·불러오기·삭제 |
| 자동 실행 | Windows 로그인 시 트레이로 실행 선택. 자동 모드에서 잔류 MTT 화면 정리 후 대기하며 서버를 자동 시작하지 않음 |
| 다크 모드 | Windows 프로필 및 앱 설정 또는 Android 연결 화면 |
| 자동 재연결 | Android 자동 재연결 활성화, PC의 15초 가상 모니터 유지 활성화 |
| 모니터 배치 저장 | 고급 설정에서 활성화 후 Windows 디스플레이 위치 조정 및 정상 연결 종료 |
| 업데이트 | Windows/Android에서 최신 버전 확인 → 공식 다운로드 페이지 → 수동 설치 |

자동 실행은 기본 Program Files 설치본 및 현재 관리자 계정에서 지원합니다. 가상 모니터 배치 복원은 동일한 물리 화면 구성 및 VDD 해상도에서 가능한 범위로 적용합니다.

## 문제 해결

| 증상 | 확인할 사항 |
| --- | --- |
| PC 자동 검색 결과 없음 | PC 서버가 대기 중인지 확인. 같은 LAN, 개인 네트워크 UDP 47801 허용. IP 직접 입력으로도 연결 가능 |
| Wi-Fi 접속 실패 | PC LAN 주소, TCP 47800 허용, 같은 LAN 및 연결 가능한 네트워크인지 확인 |
| 인증 지문 불일치 | 실제 PC 화면의 지문과 비교. 구버전 여부 및 등록 대상 확인. 지문 검증을 건너뛰지 말 것 |
| 등록된 기기 인증 실패 | PC 서버 종료 후 필요하면 신뢰 태블릿 등록 해제, 앱 등록 삭제 및 재등록 |
| USB 접속 실패 | ADB 설치·USB 디버깅 승인·데이터 케이블·`127.0.0.1` 입력 확인 |
| 가상 화면 없음 | MTT VDD 설치·가상 모니터 1개·관리자 권한 확인. 인증 전에는 없는 것이 정상 |
| 화면이 잘리거나 해상도 적용 실패 | 태블릿 비율에 맞는 지원 해상도와 Windows 확장 배치 확인 |
| 화면 끊김 / 장시간 연결 종료 | 비트레이트와 주사율 낮추기, USB 비교, TCP 시간 초과 및 DXGI 오류 로그 확인 |
| 기존 모니터 창 위치 변경 | 고급 설정의 기존 모니터 창 위치 유지 확인 |
| 연결 종료 후 가상 화면 남음 | 서버 정상 종료, 가상 화면 15초 유예 확인. 남아 있으면 MTT VDD만 비활성화 |

v0.3.9부터 자동 모드로 Windows 프로그램을 실행하면 연결 시작 전에 잔류 MTT 화면을 정리합니다. 서버 오류 종료 시에도 정리를 재시도합니다. 로그인 직후 정리를 원한다면 로그인 자동 실행을 켜세요. 강제 전원 차단 후 프로그램이 실행되기 전까지는 가상 모니터가 남을 수 있습니다. 수동 모드에서는 자동 정리를 수행하지 않습니다. 다른 프로그램에서 동일한 MTT 드라이버를 직접 사용하는 경우에도 수동 모드를 선택하세요.

> [!NOTE]
> 영상과 인증은 TLS로 암호화되지만 인터넷 공개용 서비스는 아닙니다. 신뢰할 수 있는 LAN에서만 사용하고 공유기 포트 포워딩으로 노출하지 마세요.

---

## 개발자 가이드

아래는 기술 구조, 성능 측정, 소스 빌드 및 프로젝트 유지보수를 위한 상세 문서입니다.

[![.NET](https://img.shields.io/badge/.NET-8-512BD4)](https://dotnet.microsoft.com/download/dotnet/8.0)
[![Android](https://img.shields.io/badge/Android-Kotlin-3DDC84)](https://developer.android.com/)

- Windows: C# / .NET 8 / WPF / DXGI Desktop Duplication / D3D11 / Media Foundation
- Android: Kotlin / MediaCodec / SurfaceView (최소 SDK 26, 대상 SDK 34)
- 전송: TLS 1.2 / 1.3 위 자체 TDSP v2 영상 프레임 / TCP 47800 / UDP 47801 LAN 검색 / USB ADB reverse
- 디스플레이: 호환되는 서명된 MTT VDD, Configuration Manager 기반 장치 제어

### LAN 검색 및 인증 (v0.3.7)

- LAN 서버를 시작하면 UDP 47801 검색 리스너를 열고 지정한 IPv4와 같은 서브넷의 검색 요청에 PC 이름, 포트 및 인증서 지문을 응답합니다. 검색 실패 시 수동 IP 연결은 계속 가능합니다.
- 검색 응답은 인증 수단이 아닙니다. 최초 연결에서 6자리 연결 코드를 입력한 뒤 실제 PC 화면의 인증서 SHA-256 지문 앞 16자리와 태블릿 확인창을 비교합니다. 지문을 수동 입력해도 됩니다. 비교 승인 전에는 코드나 토큰을 전송하지 않고, 승인 후 별도 TLS 세션에서 관측한 전체 64자리 지문을 검증합니다.
- 이후 등록된 PC는 SHA-256 전체 64자리 지문을 고정하여 검증하고 32바이트 난수 토큰으로 인증합니다. PC에는 토큰의 해시만 저장하고 Android는 Android Keystore AES-GCM으로 토큰을 보호합니다.
- 자체 서명 TLS 인증서는 Windows 현재 사용자 인증서 저장소에 유지합니다. 인증 성공 전에 가상 모니터를 생성하지 않습니다. 구버전 평문 연결로 자동 폴백하지 않습니다.
- 암호화된 영상은 기존 TDSP v2 H.264 프레임 형식을 그대로 사용합니다. 상세 형식: [PROTOCOL.md](docs/PROTOCOL.md).
- 등록 해제는 서버 종료 상태에서 동작하며 현재 PC당 1대 페어링을 지원합니다.

### 가상 디스플레이 및 연결 세부 사항

자동 모드는 태블릿 인증 성공 후 MTT VDD를 활성화하고 독립된 화면을 구성합니다. 물리 모니터와 GPU 드라이버에는 상태 변경을 수행하지 않습니다. MTT VDD 최초 식별 후 정확한 장치 인스턴스 및 하드웨어 ID를 다시 검증하며 활성화·비활성화를 수행합니다. v0.3.2에서는 Windows 10 이상 Configuration Manager의 `CM_DISABLE_PERSIST`를 사용하고 `ConfigFlags`를 읽어 재부팅 후 비활성화 유지 설정까지 확인합니다. 정상 종료를 거치지 않고 시스템 전원이 차단되거나 드라이버가 재설치되면 가상 모니터가 다시 활성화될 수 있습니다.

수동 모드에서는 자동 생성 체크를 해제하고 이미 활성화된 독립 가상 화면과 지원 모드를 선택한 뒤 **가상 화면에 적용**을 누릅니다.

- USB: `adb.exe`가 PATH 또는 Android SDK에 있어야 합니다. 단일 USB 장치를 연결하고 태블릿 RSA 승인창을 승인합니다. `adb devices` 결과가 `device`인지 확인합니다.
- Wi-Fi: PC의 실제 LAN IPv4 주소를 사용하며 개인 네트워크 방화벽에서 TCP 47800 및 자동 검색용 UDP 47801을 허용해야 합니다. 설치 프로그램은 방화벽 및 드라이버를 자동 변경하지 않습니다.
- 저지연 파이프라인은 기본 활성화되어 있습니다. 문제가 발생하면 고급 설정에서 해제한 뒤 다시 연결합니다.

### 가상 모니터 잔류 복구 (v0.3.9)

- 자동 모드 관리 프로그램 시작 시 서버의 `--cleanup-vdd` 전용 경로로 MTT를 지속 비활성화합니다. 이 경로는 TCP 리스너를 시작하거나 가상 모니터를 활성화하지 않습니다.
- 정상 종료는 장치 문제 코드 22, 지속 비활성화 플래그, 활성 MTT 화면 부재를 모두 확인합니다. 서버가 오류 종료했거나 화면이 남으면 관리 프로그램에서 독립 정리 프로세스를 실행합니다.
- 서버와 정리 프로세스는 전역 뮤텍스로 상호 배제합니다. 이전 프로세스가 비정상 종료하면 잠금을 다시 획득할 수 있습니다. 실제 장치 상태 변경은 기존 MTT 하드웨어 ID 및 토폴로지 안전 검사에 따릅니다. 수동 모드, 물리 모니터, 식별 불가능한 장치는 자동으로 정리하지 않습니다.
- 로그인 자동 실행을 활성화하면 로그인 시 잔류 화면을 정리합니다. Windows 부팅 전 또는 프로그램이 전혀 실행되지 않는 상태의 복구는 보장하지 않습니다. 실제 드라이버 재부팅 테스트는 실기기 검증이 필요합니다.

### 자동 화면 모드 및 적응형 비트레이트 (v0.3.8)

- Android는 인증 과정에서 가로 방향 패널 크기와 최대 주사율 정보를 전달합니다. 서버는 인증 완료 후 실제 VDD 지원 모드 중 태블릿과 PC 설정 상한을 넘지 않는 모드를 선택합니다. 기존 앱은 고정 모드를 사용합니다.
- 적응형 비트레이트는 저지연 파이프라인의 TCP/TLS 패킷 쓰기 소요 시간을 1초 단위로 관찰합니다. 연속 정체 시 목표값을 낮추고 충분히 안정된 구간에서 천천히 높입니다. 유휴 화면은 증가 판단에서 제외합니다.
- Media Foundation 인코더가 ICodecAPI의 실행 중 MeanBitRate 변경을 지원하고 읽기 확인이 성공할 때만 적용합니다. 미지원이면 고정값으로 동작하며 변경 실패 시 추가 적응을 중단합니다. 압축 프레임을 임의로 버리지 않습니다.
- 전송 시간은 혼잡의 간접 지표이지 네트워크 RTT 또는 종단 간 지연 측정값이 아닙니다. 실제 NVIDIA MFT의 동적 변경 및 태블릿 자동 모드 적용은 실기기 검증이 필요합니다.
- 정책 테스트: `TabletDisplay.Server.exe --test-adaptive`.

### GPU 색상 변환 (실험)

고급 설정 → 색상 변환 방식에서 **자동 / GPU / CPU**를 선택할 수 있습니다.
자동 모드는 D3D11 compute shader를 우선 사용하며 초기화나 실행 오류 시 같은 세션에서 CPU 경로로 전환합니다. GPU 강제 모드는 실패를 로그에 기록하고 세션을 종료합니다.

- GPU 경로: BGRA 화면을 GPU에서 NV12로 변환하고 NV12만 읽어 기존 H.264 인코더에 전달합니다. 커서 합성도 GPU에서 처리합니다.
- CPU 경로: 기존 BGRA 읽기 및 CPU 변환을 그대로 유지합니다.
- 현재는 NV12의 CPU 메모리 읽기 및 MFT 입력 복사가 남아 있어 **완전한 Zero-copy는 아닙니다**.
- GPU 로그의 읽기 시간에는 셰이더 완료 대기가 포함될 수 있습니다. CPU/GPU 비교는 읽기+변환 합계, 캡처~전송 완료와 실측 FPS를 기준으로 하세요.
- WARP 소프트웨어 D3D11에서 셰이더 결과와 CPU 변환 결과를 비교하는 테스트: `TabletDisplay.Server.exe --test-gpu` 또는 `./build.ps1 -TestGpu`. 실제 GPU 성능은 별도 측정 필요.

### 종단 간 지연 추정 (v0.3.13)

- 양쪽이 TLS ALPN `displaysc-timing-v1`을 협상하면 확장 TDSP v3로 캡처 기준 시각과 RTT 동기화 메시지를 교환합니다. 협상하지 않으면 기존 TDSP v2를 그대로 사용합니다. Android API 29 이상 필요.
- 태블릿 ≡ 통계의 캡처→수신, 캡처→Surface 평균/최대는 양쪽 단조 시계의 오프셋을 RTT 관측으로 추정한 값입니다. 5초 주기 보정(초기 1초), 20초 최소 RTT 표본 선택, 30초 오래된 표본 제외. RTT가 높거나 비대칭이면 오차가 커질 수 있으며 실제 패널 발광/입력 지연과 동일하지 않습니다.
- 저지연 모드의 디코더 및 렌더 통계 콜백 스레드에 화면 처리 우선순위를 요청합니다. OS가 우선순위를 제한할 수 있고 실제 지연 개선량은 측정 필요합니다.
- PC 로그에 캡처 GPU 및 인코더 D3D11-aware 지원 여부를 추가합니다. **GPU 직접 텍스처 입력은 아직 구현되지 않았습니다.** 기존 NV12 CPU 메모리 경로 유지. 캡처와 인코더의 어댑터 일치 및 비동기 텍스처 수명 검증 후 별도 구현 예정입니다.

### 구간별 지연 통계 (v0.3.11)

- PC 저지연 모드: 인코더 호출 시작부터 해당 PTS의 출력 관측까지, 캡처부터 TCP/TLS 쓰기 호출 완료까지, 쓰기 호출 자체의 평균과 P95를 1초마다 기록합니다. PTS 미매칭·추적 만료는 별도 표시하며 빈 표본은 `—`입니다. 인코더 시간에는 MFT 스케줄링/출력 폴링이 포함됩니다.
- 태블릿: 수신 완료→코덱 입력, 코덱 입력→출력, Surface 제출→렌더 콜백을 분리하며 수신 완료→Surface의 평균과 최대값을 표시합니다. ≡ 버튼으로 통계를 펼칩니다. Surface 콜백이 없는 경우 지연은 `--`입니다.
- TCP/TLS 쓰기 완료는 태블릿 도착 확인이 아니며 Surface 콜백은 실제 패널 발광과 동일하지 않습니다. v0.3.11에서는 두 기기의 시간 동기화가 없었으며, v0.3.13부터 위의 타이밍 확장으로 별도 추정합니다.
- 공식 APK는 v0.3.10과 동일한 인증서 지문으로 서명되었는지 CI에서 추가 검증합니다. v0.3.10 공식 APK 위에 업데이트 설치하도록 versionCode를 10으로 증가시켰습니다.

### 실측 성능

사용자 PC와 태블릿에서 2026-12-29에 측정한 **TLS 도입 이전** 서버 로그 기준입니다. v0.3.7 암호화 경로의 성능 측정값이 아닙니다.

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
    D --> E["TLS / TCP 47800<br/>USB / Wi-Fi"]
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

### Android 정식 배포 서명 (v0.3.10)

일반 개발 빌드는 디버그 APK를 유지합니다. 공식 릴리스는 서명하지 않은 release APK를 별도 배포 작업에서 영구 PKCS12 키로 서명하고 `apksigner`로 인증서 지문을 검증합니다. 키 또는 지문 설정이 없거나 일치하지 않으면 배포가 중단되며 디버그 APK로 대체하지 않습니다. 기존 디버그 설치본은 최초 정식 서명 APK 설치 시 한 번 제거해야 합니다. 이후 같은 패키지 ID와 인증서를 유지하면 업데이트 설치가 가능합니다.

저장소 소유자는 [서명 키 등록 가이드](docs/ANDROID_SIGNING.md)에 따라 로컬 PC에서 한 번 설정하세요. 키와 비밀번호를 소스·채팅·로그에 올리지 마세요.

### 설치 프로그램 및 배포

- 설치 프로그램: Inno Setup, Windows 11 x64, .NET 8 self-contained.
- 기본 설치 경로: `C:\Program Files\DisplaySC`.
- 시작 메뉴와 선택적인 바탕 화면 바로 가기를 생성합니다.
- GitHub Actions에서 Windows / Android 빌드, GPU 변환, 창 위치, 재연결, 가상 모니터 배치, TLS 페어링 및 설치·제거 테스트를 수행합니다.
- 릴리스 버전은 `installer/version.txt`에서 관리하며 의도적인 릴리스 커밋이 main에 올라가고 빌드가 성공하면 Releases에 EXE, APK, SHA256SUMS.txt가 등록됩니다.
- 개발용 포터블 빌드는 [GitHub Actions](https://github.com/SyunChann/DisplaySC/actions/workflows/build.yml)의 artifact를 이용할 수 있습니다. 포터블 빌드에서는 .NET 8 Desktop Runtime이 별도로 필요합니다.

### 설정 및 로그

| 항목 | 위치 |
| --- | --- |
| 사용자 연결 설정 | `%LOCALAPPDATA%\DisplaySC\settings.json` |
| 연결 프로필 | `%LOCALAPPDATA%\\DisplaySC\\profiles.json` |
| 가상 모니터 배치 | `%LOCALAPPDATA%\\DisplaySC\\virtual-placement.json` |
| 등록 토큰 해시 | `%LOCALAPPDATA%\\DisplaySC\\paired-device.sha256` |
| TLS 인증서 | Windows 현재 사용자 개인 인증서 저장소 |
| 서버 파일 로그 | `%LOCALAPPDATA%\DisplaySC\server.log` |
| 실행 로그 | Windows 관리창 → 실행 로그 |

저장 대상: 연결 방식, LAN 주소, 해상도/Hz, 비트레이트, 자동 화면 모드, 적응형 비트레이트, 자동 모니터, 변환, 연결 중 절전 방지 및 창 위치 보존 옵션. 6자리 연결 코드는 서버 실행마다 새로 생성하며 저장하지 않습니다. 신뢰 기기 등록은 별도 토큰 해시로 관리합니다. 프로그램을 제거해도 개인 설정은 보존됩니다. 자동 실행은 기본 설치 경로에서 현재 관리자의 작업 스케줄러 로그온 작업으로 구현하며 제거 시 현재 사용자 작업을 삭제합니다.

v0.3.3부터 새 서버 로그는 UTF-8 BOM으로 기록합니다. 기존 BOM 없는 로그는 `server.pre-v033-*.log`로 보존됩니다. 과거 로그는 `Get-Content <경로> -Encoding UTF8`로 읽으세요.

### 기존 모니터 창 위치 보존 (v0.3.4)

- 가상 화면 활성화/제거 바로 전에 물리 모니터의 보이는 일반 창을 메모리에 기록하고, 구성 변경 후 350ms 대기하여 이동된 창에 한 번만 복원 요청합니다. 연결 중 지속적으로 감시하지 않습니다.
- DisplayConfig의 실제 모니터 장치 경로로 동일한 물리 화면을 식별합니다. 모니터 크기·작업 영역이 호환되지 않거나 창 상태가 달라졌으면 건너뜁니다. 물리 모니터의 해상도/배치는 변경하지 않습니다.
- 태블릿에 있던 창, 최소화·숨겨진 창, 시스템/도구 창, 이동·크기 조절 중인 창, 일부 전체 화면 창은 제외합니다. 최대화 창은 동일 물리 화면 좌표가 유지되는 경우만 복원합니다. Windows Snap 그룹, 타 앱 자체 복원 정책, 사용자 입력과 겹치는 이동은 완벽히 구분할 수 없습니다.
- 복원 요청은 비동기로 수행하므로 성공 로그는 요청이 수락된 창 수이며 실제 반영 여부는 앱과 Windows에 달려 있습니다. 실패 시 스트리밍은 계속하며 창 제목이나 위치를 파일에 저장하지 않습니다. CI 좌표 테스트는 두 동일 모델 모니터의 실제 창 이동을 검증하지 않으므로 사용자 하드웨어에서 확인해야 합니다.

### 재연결 안정성 (v0.3.5)

- TCP 전송 제한을 12초로 조정하고 1초 이상 정체 후 재개된 전송 시간도 로그에 기록합니다. 정상 프레임에는 추가 대기하지 않습니다.
- 인증된 연결에서 TCP 오류가 발생하면 기존 독립 MTT 화면을 최대 15초 유지합니다. 같은 코드 또는 등록 토큰으로 다시 인증하고 동일 장치/모드가 확인되면 캡처와 인코더만 다시 시작합니다. 고급 설정에서 이 기능을 끌 수 있습니다.
- 태블릿의 수동 종료 제어가 서버에 도착하거나 PC 서버를 종료하면 유예 없이 가상 화면을 제거합니다. 연결이 이미 끊겨 제어를 보내지 못했다면 15초 만료 후 제거됩니다. v0.3.7부터 TLS 인증 후 수동 종료 제어를 전송하며 구형 평문 앱은 호환되지 않습니다.
- TCP 전송 정체 및 재연결 상태는 PC 로그/상태 표시, 앱 종료 사유는 Android logcat `DisplaySC` 태그에서 확인할 수 있습니다. Wi-Fi 자체의 장애를 해결하는 기능은 아닙니다. 실기기 장애 복구와 창 위치 유지 동작은 별도 확인이 필요합니다.

### 연결 안정성 (v0.3.3)

- TCP 전송 완료 제한은 v0.3.3에서 8초로 완화되었고 v0.3.5에서 12초로 변경(정상 프레임의 대기 시간을 늘리지 않음), TCP KeepAlive 및 시간 초과 원인 로그. 일부 전송된 H.264 패킷은 재전송하지 않고 세션을 끝냅니다.
- DXGI INVALID_CALL / ACCESS_LOST는 동일한 독립 가상 화면의 캡처 객체 재생성으로 최대 3회/30초 복구합니다. 화면이 사라지거나 복구가 실패하면 재연결로 전환합니다.
- Android는 이전에 인증된 세션 종료 후 2/4/8초 간격으로 최대 3회 재접속합니다. 30초 이상 재생한 경우 재시도 횟수를 초기화합니다. 서버를 수동으로 종료한 경우도 TCP 종료로 보이므로 앱에서 재시도를 취소하거나 완료될 때까지 기다릴 수 있습니다. 등록하지 않은 경우 코드가 바뀌면 직접 연결해야 합니다.
- PC 절전 방지 옵션은 인증된 세션 동안만 Windows 전원 요청을 유지하며 명시적인 사용자 잠금/절전은 막지 않습니다. 실제 장시간 연결 및 오류 재현은 사용자 PC/태블릿에서 추가 검증해야 합니다.

v0.3.1부터 가상 모니터 비활성화 소요 시간과 서버 종료 대기 시간을 로그에 기록합니다. 실제 기기에서의 종료 시간은 추가 측정이 필요합니다.

### 테스트 및 검증 현황

[v0.3.7 GitHub Actions 검증](https://github.com/SyunChann/DisplaySC/actions/runs/52820321705) 기준입니다.

| 테스트 | 상태 |
| --- | --- |
| Windows 및 Android 빌드 | 통과 |
| 설치 → 서버 WARP 테스트 → 제거 | 통과 |
| GPU NV12 및 커서 합성 | 통과 |
| 물리 모니터 창 보존 / 배치 좌표 검증 | 통과 |
| TCP 수동 종료 / EOF / 재연결 유예 | 통과 |
| TLS 인증, 연결 코드, 토큰, 등록 해제, LAN 범위 | 통과 |
| 실제 태블릿 UDP 자동 검색 및 TLS 페어링 | 실기기 검증 필요 |
| TLS 적용 후 120FPS 및 장시간 연결 | 실기기 검증 필요 |
| v0.3.8 화면 모드 선택 / 적응 정책 | 자동화 테스트 포함, 최신 Actions에서 확인 |
| v0.3.8 실제 VDD 모드 / 동적 인코더 변경 | 실기기 검증 필요 |
| v0.3.9 정리/서버 상호 배제 및 잠금 복구 | 자동화 테스트 포함, 최신 Actions에서 확인 |
| v0.3.9 실제 재부팅 후 MTT 잔류 복구 | 실기기 검증 필요 |
| v0.3.11 지연 샘플 매칭 / P95 / 추적 상한 | 자동화 테스트 포함, 최신 Actions에서 확인 |

Windows에서 `./build.ps1 -TestGpu`로 자동화 테스트를 실행합니다. CI 검증은 실제 NVIDIA GPU 또는 태블릿 구동을 보장하지 않습니다.

### 개발 로드맵

| 항목 | 상태 |
| --- | --- |
| 독립 확장 모니터, USB/Wi-Fi, GPU 변환 | 구현 |
| 연결 안정화 및 가상 모니터 유예 | 구현 (v0.3.5) |
| 프로필, 모니터 배치, 다크 모드, 업데이트 확인 | 구현 (v0.3.6) |
| 자동 검색, 신뢰 기기 페어링, TLS | 구현 (v0.3.7) |
| 태블릿 기반 자동 해상도 설정 | 구현 (v0.3.8, 실기기 검증 필요) |
| 동적 비트레이트 조절 | 실험 구현 (v0.3.8, 인코더 지원 필요) |
| 가상 모니터 잔류 복구 | 구현 (v0.3.9, 실기기 검증 필요) |
| Android 공식 영구 서명 및 업데이트 체계 | 구현 (v0.3.10) |
| PC/Android 구간별 지연 계측 | 구현 (v0.3.11, 실기기 검증 필요) |
| 기기 간 시간 동기화 및 종단 간 지연 추정 | 구현 (v0.3.13, 실기기 검증 필요) |
| 간편 지문 비교 승인, 자동 실행 상태 오류 처리, NVIDIA 우선 인코더 선택 | 구현 (v0.3.12, 실기기 검증 필요) |
| GPU 텍스처 직접 인코딩 (Zero-copy) | 지원 진단 추가, 실제 입력 경로 예정 |
| 추가 연결 안정화 및 성능 최적화 | 예정 |

### 제한 사항

- 별도 서명된 VDD 설치 필요. 자체 IddCx 드라이버 소스는 아직 실험 단계이며 설치 대상이 아님.
- 물리·주·복제 화면은 전송하지 않음. MTT 이외의 VDD는 호환 여부가 다를 수 있음.
- 144FPS 실기기 전송, GPU 완전 직접 인코딩 경로, 실제 종단 간 화면 지연은 아직 검증되지 않음.
- 오디오, 원격 터치/펜 입력, 인터넷 원격 접속, 서비스 자동 시작 미지원.
- v0.3.13은 양쪽 지원 시 TDSP v3 타이밍 확장을 사용하고, 미협상 시 기존 v2로 연결합니다. 평문 v2 서버/앱과는 호환되지 않습니다. 공식 릴리스만 영구 서명하며 개발용 디버그 APK는 업데이트 호환 대상이 아님.

[프로토콜](docs/PROTOCOL.md) · [드라이버 개발 상태](driver/README.md) · [서드파티 고지](THIRD_PARTY_NOTICES.md) · [라이선스](LICENSE)
