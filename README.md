# TabletDisplay (자체 구현)

Windows PC 화면을 Android 태블릿에 확장 모니터처럼 표시하는 자체 프로그램.
Sunshine/Moonlight 등 외부 스트리밍 프로그램을 사용하지 않는다. 본인 사용 전제.

대상: Windows 11 + RTX 4070 SUPER, 레노버 샤오신 패드 프로 12.7 2025 (2944x1840, 144Hz)

## 구성

| 부분 | 위치 | 역할 |
|---|---|---|
| 서버 | `windows/TabletDisplay.Server` (C# .NET 8) | DXGI Desktop Duplication 캡처 -> Media Foundation H.264 인코딩(하드웨어 우선, 소프트웨어 폴백 명시) -> TCP 전송. 실측 통계(캡처/전송 fps, 인코딩 ms, Mbps) 표시 |
| 클라이언트 | `android/` (Kotlin) | TCP 수신 -> MediaCodec H.264 디코딩 -> 전체화면 표시. 수신 fps/Mbps/지연 추정 표시 |
| 가상 모니터 드라이버 | `driver/` (C++ IddCx) | 2944x1840@144 가상 모니터 광고. **컴파일 미검증**, 테스트 서명 필요 (`driver/README.md`) |
| 프로토콜 | `docs/PROTOCOL.md` | TCP 47800, 길이 프리픽스 프레임 |

기존 `windows/TabletDisplay.Manager`(외부 프로그램 연동 관리자)는 참고용으로 남겨둔다.

## 사용 순서

1. PC에서 서버 실행:
   ```
   TabletDisplay.Server.exe --list          # 디스플레이 번호 확인
   TabletDisplay.Server.exe --display 1 --fps 120 --bitrate 60
   ```
   가상 모니터 드라이버를 켰다면 그 번호를, 아니면 기존 보조 모니터 번호를 지정한다.
   (드라이버 없이 메인 화면을 보내면 복제가 된다.)
   .NET 8 런타임 필요. 방화벽에서 TCP 47800 허용.
2. 태블릿에 클라이언트 APK 설치 후 PC IP 입력 -> 연결.
   USB 테더링이면 테더링 어댑터의 IP를 입력한다 (Wi-Fi보다 안정적).
3. 서버 콘솔과 태블릿 화면의 실측 통계를 확인한다.

옵션: `--fps 1..144`(목표치), `--bitrate Mbps`, `--width/--height`(전송 해상도, 기본 캡처 해상도), `--port`.

## 빌드

- 서버: `dotnet publish windows/TabletDisplay.Server -c Release -r win-x64 --self-contained false`
- 클라이언트: Android Studio에서 `android/` 열기, 또는 `build.sh` 참고.
- 드라이버: Windows + WDK 필요. `driver/README.md`.

## 한계 (과장 금지)

- **실기기 미검증.** 서버 EXE와 클라이언트 APK는 빌드/서명까지만 확인했고,
  실제 PC+태블릿 연결, NVENC 인코더 선택, 디코딩 표시는 아직 확인하지 못했다.
- **144FPS는 목표치**다. 캡처/인코딩/네트워크/디코딩 중 가장 느린 단계에 묶인다.
  현재 구현은 캡처 프레임을 CPU로 읽어 NV12 변환하므로 고해상도 고fps에서 CPU가 병목일 수 있다.
- 가상 모니터 드라이버는 컴파일 미검증이며 테스트 서명 모드가 필요하다.
- 터치/펜 입력 역채널 없음. 인증/암호화 없음(같은 네트워크 전제).
- 화면 변화가 없으면 프레임을 보내지 않는다(마지막 화면 유지).

## 라이선스

MIT. 사용하는 라이브러리는 `THIRD_PARTY_NOTICES.md` 참고 (Vortice, MIT).
