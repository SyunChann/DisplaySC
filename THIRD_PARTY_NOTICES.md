# 서드파티 구성요소 및 라이선스 고지

TabletDisplay 본체(Windows 관리 프로그램, Android 동반 앱)는 이 저장소의
자체 코드이며 MIT 라이선스로 배포됩니다(`LICENSE` 참고).

아래 구성요소는 **이 저장소에 포함되어 있지 않으며**, 사용자가 각 프로젝트의
공식 배포처에서 별도로 설치하는 외부 프로그램입니다. TabletDisplay는 이들을
링크하거나 코드를 복사하지 않고, 설정 파일 생성·프로세스 실행·실행 인텐트
같은 외부 연동만 수행합니다.

## 1. Sunshine (LizardByte)

- 용도: PC에서 화면을 캡처해 NVENC 등으로 인코딩하는 스트리밍 호스트
- 라이선스: **GNU General Public License v3.0 (GPL-3.0)**
- 소스/배포: https://github.com/LizardByte/Sunshine
- 의무사항 요약:
  - Sunshine 자체를 수정·재배포하는 경우 GPL-3.0 조건(소스 공개 등)을 따라야 합니다.
  - TabletDisplay는 Sunshine을 번들링하지 않으므로, 배포 시 Sunshine 바이너리를
    함께 넣지 마십시오. 함께 배포하려면 GPL-3.0 의무를 별도로 이행해야 합니다.
  - 인코더(HEVC/AV1 등) 특허 라이선스는 별개 문제이며, 상업적 배포 시
    MPEG-LA 등 관련 라이선스를 직접 확인해야 합니다. (Sunshine 공식 Legal 문서 참고)

## 2. Moonlight Android (Moonlight Game Streaming Project)

- 용도: 태블릿에서 스트림을 디코딩해 표시하는 클라이언트 (패키지 `com.limelight`)
- 라이선스: **GNU General Public License v3.0 (GPL-3.0)**
- 소스/배포: https://github.com/moonlight-stream/moonlight-android
  (Google Play: https://play.google.com/store/apps/details?id=com.limelight)
- 의무사항 요약:
  - Moonlight 코드를 포크·수정해 배포하면 GPL-3.0 조건을 따라야 합니다.
  - TabletDisplay Android 앱은 Moonlight를 실행 인텐트로 여는 것만 하며,
    Moonlight 코드를 포함하지 않습니다.

## 3. Virtual Display Driver (VirtualDrivers / MikeTheTech)

- 용도: Windows에 가상 모니터를 추가하는 IddCx 드라이버
- 라이선스: **MIT License** (Microsoft Indirect Display 샘플에서 유래한 부분은
  원본 고지를 따름)
- 소스/배포: https://github.com/VirtualDrivers/Virtual-Display-Driver
- 의무사항 요약:
  - MIT 조건상 저작권 고지와 라이선스 문구를 유지하면 사용·수정·배포가 가능합니다.
  - 드라이버 설치에는 관리자 권한이 필요하며, 서명된 공식 릴리스 사용을 권장합니다.
  - TabletDisplay는 드라이버를 포함하지 않고 `vdd_settings.xml` 설정 파일만 생성합니다.

## 4. 기타

- Android SDK platform-tools(adb): Google의 SDK 라이선스를 따르며 별도 설치합니다.
- .NET / WPF: Microsoft .NET 라이선스(MIT)를 따르는 런타임을 사용합니다.
- NVIDIA NVENC: NVIDIA 드라이버에 포함된 하드웨어 인코더를 Sunshine이 사용합니다.
  TabletDisplay가 NVENC SDK를 직접 링크하지는 않습니다.

> 이 문서는 법률 자문이 아닙니다. 재배포·상업 이용 전 각 프로젝트의
> 원본 라이선스 전문을 확인하세요.

## 자체 구현 전환 이후 (2026-12-23)

- Vortice.Direct3D11 / Vortice.DXGI / Vortice.MediaFoundation (MIT License)
  - Windows 서버의 DXGI/Media Foundation COM 바인딩으로 사용. NuGet 패키지로 참조.
- Sunshine/Moonlight/Virtual Display Driver 연동 코드는 참고용으로만 남아 있으며,
  자체 서버/클라이언트 경로에서는 사용하지 않는다.
