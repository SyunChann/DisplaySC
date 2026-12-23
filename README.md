# TabletDisplay

Sunshine + Virtual Display Driver + Moonlight를 연동해 Android 태블릿을
Windows 확장 모니터로 쓰는 무료 도구입니다.

대상 환경: Windows 11, NVIDIA RTX 4070 SUPER(NVENC), 레노버 샤오신 패드 프로 12.7 2025
(2944×1840, 최대 144Hz).

## 구성과 역할 분담 (중요)

| 구성요소 | 역할 | 라이선스 | 설치 |
|---|---|---|---|
| **TabletDisplay 관리 프로그램** (이 저장소, WPF) | 상태 확인, 프로파일/설정 파일 생성, 연결 안내, 실측 통계 | MIT | 이 저장소에서 빌드 |
| **TabletDisplay 동반 앱** (이 저장소, Kotlin) | Moonlight 실행, 연결 확인, 기기 통계 | MIT | 이 저장소에서 빌드 |
| Sunshine (LizardByte) | 화면 캡처 + NVENC 인코딩 호스트 | GPL-3.0 | **별도 설치** |
| Virtual Display Driver (VirtualDrivers) | 가상 모니터 드라이버 | MIT | **별도 설치** |
| Moonlight Android | 태블릿 디코딩 클라이언트 | GPL-3.0 | **별도 설치** (Play 스토어) |

TabletDisplay는 위 외부 프로그램의 코드를 포함하지 않습니다.
자세한 라이선스 의무는 [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md)를 보세요.

## 빠른 설치

릴리스에서 TabletDisplay.exe와 APK를 받고, PC에서 `scripts/install-all.ps1`을 실행하면 Virtual Display Driver와 Sunshine을 각 공식 릴리스에서 내려받아 설치합니다. 태블릿에는 Play 스토어에서 Moonlight를 설치하세요.

## 설치 순서

1. **Virtual Display Driver** 설치
   - https://github.com/VirtualDrivers/Virtual-Display-Driver/releases 에서
     서명된 최신 릴리스를 받아 관리자 권한으로 설치합니다.
   - 설치 후 Windows 설정 > 시스템 > 디스플레이에 가상 모니터가 보이면
     "디스플레이 확장"으로 설정하고, 해상도/주사율을 프로파일과 맞춥니다.
2. **Sunshine** 설치
   - https://github.com/LizardByte/Sunshine/releases 에서 Windows 설치 파일을 받아 설치합니다.
   - 처음 실행하면 웹 UI(https://localhost:47990)에서 계정을 만듭니다.
3. **Moonlight**를 태블릿에 설치합니다. (Play 스토어 "Moonlight Game Streaming")
4. **TabletDisplay** 빌드/실행 (아래 빌드 참고)

## 사용법

1. TabletDisplay 관리 프로그램 실행 → 구성요소 상태 확인
2. 프로파일 선택 (예: 샤오신 패드 프로 12.7 네이티브 144Hz)
3. "Sunshine 설정 적용", "VDD 설정 적용" (기존 파일은 자동 백업됨.
   Program Files 쓰기 권한이 필요하면 관리자 권한으로 실행)
4. Sunshine 재시작, 가상 디스플레이 장치 다시 시작 또는 재부팅
5. 연결
   - **Wi-Fi**: PC와 태블릿을 같은 네트워크에 연결. Moonlight에서 PC IP 추가 →
     표시되는 PIN을 Sunshine 웹 UI에 입력해 페어링.
   - **USB**: 태블릿의 **USB 테더링**을 켜면 PC와 같은 네트워크로 붙어
     UDP 스트림까지 동작합니다. `adb reverse`는 TCP만 포워딩하므로
     영상 스트림에는 쓸 수 없고, 이 앱에서는 페어링/제어 포트 확인용으로만 제공합니다.
6. Moonlight에서 해상도 2944×1840, FPS 144, 코덱 HEVC, 비트레이트 60~80Mbps 설정 후
   "Desktop" 앱을 실행하면 가상 디스플레이가 확장 모니터로 보입니다.
   (Sunshine이 가상 디스플레이를 캡처하도록 `output_name`을 맞추거나,
   Sunshine 웹 UI에서 캡처 디스플레이를 선택하세요.)

## 성능 통계에 대해

- 관리 프로그램: Sunshine 프로세스 CPU/메모리/가동 시간, 네트워크 송수신
  처리량(Mbps)을 **실측**으로 표시합니다.
- 동반 앱: 디스플레이 주사율, Wi-Fi 링크 속도/신호를 실측 표시합니다.
- **스트림 FPS·지연시간은 외부 API가 없어 표시하지 않습니다.**
  Moonlight 설정에서 "성능 통계 표시"를 켜면 스트림 중 실제 값을 볼 수 있습니다.
- 144FPS는 설정 목표값입니다. 실제 달성 여부는 Wi-Fi 품질, 디코더 성능,
  비트레이트에 따라 달라지며 이 프로젝트에서 실기기 검증되지 않았습니다.

## 빌드

요구사항: .NET 8 SDK / JDK 17 + Android SDK (APK 빌드 시)

```powershell
# Windows
.\build.ps1
```

```bash
# Linux/macOS (WPF 교차 빌드, 실행은 Windows에서만)
./build.sh
```

산출물: `dist/windows/TabletDisplay.exe`,
`dist/android/TabletDisplay-companion-debug.apk`

Android만 빌드하려면 Android Studio로 `android/` 폴더를 열어도 됩니다.
`local.properties`에 `sdk.dir`을 지정하세요.

## 알려진 제한 (MVP)

- 실제 스트리밍 디코딩/인코딩은 Sunshine/Moonlight가 담당합니다.
  이 저장소만으로는 화면이 전송되지 않습니다.
- `adb reverse`만으로는 UDP 영상 스트림이 오지 않습니다. USB는 테더링을 쓰세요.
- 가상 디스플레이 해상도/주사율 변경 후에는 장치 재시작이 필요할 수 있습니다.
- 터치/펜 입력은 Moonlight의 입력 기능을 따릅니다. 정밀 펜 필기용이 아닙니다.
- 실기기(샤오신 패드 프로 12.7 2025 + RTX 4070 SUPER) 검증은 아직 되지 않았습니다.

## 라이선스

TabletDisplay 본체: MIT (`LICENSE`).
외부 구성요소: `THIRD_PARTY_NOTICES.md` 참고.
