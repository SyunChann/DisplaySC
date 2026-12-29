# DisplaySC (TabletDisplay)

Windows의 독립 확장 디스플레이를 Android 태블릿에 전송하는 자체 구현 MVP.
Sunshine / Moonlight는 필요하지 않습니다.

**대상:** Windows 11 x64, RTX 4070 SUPER, Lenovo Xiaoxin Pad Pro 12.7 (2025).

## 구조

- PC: 작은 WPF 관리 창 하나 + 백그라운드 C# 서버
- Windows 가상 모니터: 현재는 별도 설치한 **정식 서명된 IddCx VDD** 사용
- 영상: DXGI Desktop Duplication → BGRA/NV12 변환 → Media Foundation H.264 → TCP
- Android: Kotlin 앱 → MediaCodec → SurfaceView (전체 화면, 화면비 유지)
- USB: ADB reverse (PC 루프백), Wi-Fi: 선택한 PC IPv4
- 6자리 접속 코드, PC 캡처/인코딩/전송 통계, 태블릿 수신/디코딩 FPS 및 Mbps

## 설치 및 실행

아래는 수동 모드 절차입니다. 자동 생성 모드는 다음 절을 참조하세요.

1. [Virtual Display Driver 공식 릴리스](https://github.com/VirtualDrivers/Virtual-Display-Driver/releases)에서 호환되는 **서명된** 드라이버를 설치합니다. 가상 모니터는 하나만 추가하도록 설정합니다. 이 프로젝트는 드라이버를 번들링하거나 자동 설치하지 않습니다.
2. Windows 설정 → 시스템 → 디스플레이에서 가상 화면을 **이 디스플레이 확장**으로 설정하고 기존 두 모니터 옆에 배치하세요. 주 디스플레이로 지정하지 마세요.
3. PC 빌드 결과 `dist/pc` 전체를 한 폴더에 두고 `TabletDisplay.exe` 실행. .NET 8 Windows Desktop Runtime (x64)이 필요합니다.
4. APK 빌드 결과 `dist/android/DisplaySC-debug.apk`를 태블릿에 설치합니다.
5. PC 관리 창에서 가상 화면, 해상도/주사율, 비트레이트를 선택하고 **모드 적용**을 누릅니다. 목록에는 Windows 드라이버가 실제로 제공하는 지원 모드만 표시됩니다.
6. USB 또는 Wi-Fi를 선택하고 **서버 시작**을 누릅니다.
   - USB: [Android platform-tools](https://developer.android.com/tools/releases/platform-tools) 설치 후 adb.exe를 PATH에 등록하거나 Android SDK에 설치합니다. 태블릿 개발자 옵션 → USB 디버깅을 켜고 데이터 케이블을 연결한 뒤 RSA 승인창을 승인합니다. 단일 USB 장치만 연결하세요.
   - Wi-Fi: PC와 태블릿이 서로 연결 가능한 동일 LAN에 있어야 합니다. PC의 실제 LAN IPv4를 선택하고, 방화벽은 신뢰하는 개인 네트워크에서 TabletDisplay.Server.exe의 TCP 47800만 허용하세요. 공유기 포트 포워딩은 하지 마세요.
7. Android 앱에 관리 창 표시 주소(USB는 127.0.0.1)와 6자리 코드를 입력하고 연결합니다.
8. PC에서 창을 가상 디스플레이로 이동하세요. 종료는 앱 연결 해제 → PC 서버 종료. USB 디버깅을 사용하지 않을 때는 끄세요.

## 자동 가상 모니터 모드 (MTT VDD)

- 기존 서명된 MTT VDD를 한 번 설치하고 모니터 수를 1개로 설정합니다. 설치 후 다른 가상 모니터 프로그램을 종료합니다. 드라이버 설치를 반복하지 않습니다.
- `TabletDisplay.exe`를 **관리자 권한으로 실행**하고 기본 체크된 자동 생성 모드에서 1920×1200 / 60Hz, USB 또는 Wi-Fi를 선택합니다.
- 연결 시작: 정확한 MTT VDD 하드웨어 ID(장치 하나)를 확인하고, 유휴 상태의 MTT를 비활성화합니다. PC 주소와 코드가 표시되면 Android에서 연결하세요.
- 인증 성공 시 MTT를 활성화하고 기존 물리 화면과 독립된 보조 모니터를 확인한 뒤, 선택된 해상도/주사율을 적용하고 전송합니다. 비활성 GDI 경로가 정확한 MTT로 확인되면 해당 화면만 확장 시도합니다.
- 정상 연결 종료/서버 종료 시 자동으로 MTT를 비활성화합니다. 장치를 삭제하지 않으며 물리 GPU와 다른 드라이버는 변경하지 않습니다. 강제 종료나 시스템 오류 시 화면이 남을 수 있고, 다음 자동 시작에서 정리하거나 장치 관리자에서 MTT VDD만 비활성화할 수 있습니다.
- 가상 화면이 Windows에 독립 확장으로 올라오지 않거나 지원 모드가 없으면 오류로 중단합니다. Windows의 확장 배치를 최초 한 번 저장해야 할 수 있습니다.
- Android v2 프로토콜은 유지합니다. 자동 생성에 시간이 걸리므로 새 APK(헤더 대기 45초)를 권장합니다. 이전 APK는 8초 이내에 화면 준비가 완료될 때만 연결됩니다.
- 수동 방식을 유지하려면 자동 생성 체크를 해제하고 필요시 장치 관리자에서 MTT VDD를 활성화하세요.
- 이 모드는 실제 Windows에서 검증 전인 실험 구현입니다. 관리자 권한, 정확한 MTT 하드웨어 ID, 물리 모니터의 존재를 검사하며 복제/주 가상 모니터/여러 MTT가 있으면 자동 시작하지 않습니다.

## 추천 초기 세팅

| 모드 | 목표 FPS | 비트레이트 |
| --- | --- | --- |
| 1920×1200 | 60 | 25 Mbps |
| 2560×1600 | 60 / 120 | 40–60 Mbps |
| 2944×1840 | 120 / 144 | 60–80 Mbps |

드라이버 모드 지원 여부와 태블릿 실제 화면 모드, 디코더 능력에 따라 선택 가능 여부가 달라집니다. 144Hz 모드와 실제 144FPS 전송은 별개입니다. 우선 60Hz에서 검증 후 높이세요.

## 저지연 실험 A/B 테스트

- Android v2 APK는 그대로 사용할 수 있습니다. Windows 관리자와 서버를 함께 빌드하세요.
- SuperDisplay와 다른 캡처 앱은 연결을 종료하고, 독립 VDD 모니터 하나를 1920×1200 / 120Hz로 설정하세요.
- 첫 시험은 25~40Mbps, 동일한 USB 또는 Wi-Fi 연결, 동일한 120Hz 움직이는 테스트 화면으로 진행하세요.
- 관리자에서 저지연 모드 체크 해제 → 연결 → 30초 로그 저장 → 종료 → 체크 후 다시 연결 → 30초 로그 저장.
- PC 로그의 캡처/입력/전송 FPS, 원본 교체 수, GPU 읽기/변환, 캡처~전송 호출 완료 시간을 비교하고 Android 수신/출력 FPS도 확인하세요.
- 서버의 캡처~전송 호출 완료 시간은 태블릿 디스플레이가 실제 표시한 시점까지의 지연이 아닙니다. 실측 종단 간 지연은 별도로 고속 카메라 등으로 측정해야 합니다.
- 실제 Windows/RTX/Android로 검증하기 전까지 실험 모드입니다. 화면 손상, 끊김 또는 FPS 저하 시 기존 순차 모드로 복귀하세요.

## 빌드

Windows PowerShell, .NET 8 SDK, JDK 17, Android SDK Platform 34, Gradle 8.7 필요.
Android SDK 위치는 ANDROID_HOME 또는 android/local.properties에 설정합니다.

```powershell
.\build.ps1
.\build.ps1 -Android
```

PC만 빌드하거나 Android까지 빌드할 수 있습니다. Android Studio에서 android 폴더를 열고 assembleDebug로 APK만 생성할 수도 있습니다.
Linux 교차 빌드 스크립트는 `./build.sh --android`이며 실행 검증은 Windows에서 해야 합니다.
GitHub Actions 빌드가 성공하면 Actions 페이지에서 dist 산출물을 받을 수 있습니다.

## 검증 수준 / 제한

- 구현한 경로는 독립 간접 디스플레이만 허용하며 기본/물리/복제 화면을 서버에서 거부합니다. Windows가 간접 디스플레이로 보고하지 않는 경우, 정확한 모니터 이름이 VDD by MTT이고 복제가 아닌 경우에 한해 호환 경로를 허용합니다. 기타 드라이버 또는 DXGI Desktop Duplication으로 캡처할 수 없는 드라이버는 호환되지 않을 수 있습니다. 실기기에서 DXGI가 동작하지 않으면 Windows Graphics Capture 또는 드라이버 스왑체인 연동이 다음 개발 대상입니다.
- 별도 가상 디스플레이 드라이버 없이는 Windows에 세 번째 모니터가 생성되지 않습니다.
- 저장소의 자체 IddCx 소스는 미완성 실험 코드로, 현재 빌드/설치 대상이 아닙니다. 자세한 내용은 [driver/README.md](driver/README.md).
- Media Foundation 하드웨어 H.264 인코더를 우선 사용하고 소프트웨어 대체 경로를 유지합니다. NVIDIA 하드웨어 선택 및 실제 NVENC 이용 여부는 로그와 GPU Video Encode 사용률로 확인해야 합니다. NVENC SDK 직접 구현은 아닙니다.
- 저지연 실험 모드는 캡처/색 변환과 인코딩/전송을 분리하고 NV12 원본 최신 1장만 보관합니다. 비동기 MFT는 출력 준비를 기다리지 않고 다음 작업을 수행합니다. 인코딩된 H.264 패킷은 임의 폐기하지 않습니다. 기존 순차 모드는 관리창 체크 해제 또는 서버 `--serial` 인자로 복귀할 수 있습니다. CPU readback 및 색 변환은 아직 유지되므로 120/144FPS 실성능은 미검증입니다.
- 화면 변화가 없으면 FPS가 낮게 측정되는 것이 정상입니다.
- 영상 암호화, 원격 인터넷 접속, 오디오, 터치/펜 리모트 입력, 서비스 자동 시작은 아직 미지원.
- v2 프로토콜이므로 이전 APK/서버와 섞어 사용할 수 없습니다.
- 실제 Windows/Android 하드웨어에서 빌드 및 연결 시험 필요. 현재 수정 작업 환경에서는 SDK/WDK와 GPU 장치 접근이 없어 실기기 시험하지 못했습니다.

[프로토콜](docs/PROTOCOL.md) · [라이선스](LICENSE) · [서드파티 고지](THIRD_PARTY_NOTICES.md)
