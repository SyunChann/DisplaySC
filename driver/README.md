# 가상 디스플레이 드라이버

## 현재 MVP에서 사용하는 방식

Windows가 태블릿을 독립적인 추가 모니터로 인식하려면 IddCx 같은 가상 디스플레이 드라이버가 필요하다. 일반 C# 프로그램만으로 독립 모니터를 생성할 수는 없다.

기존 `TabletDisplayDriver/Driver.cpp`, INF는 초기 실험 코드로 보존했다. **스왑체인 처리 및 WDK 프로젝트가 미완성이며 컴파일, 서명, 설치, 정상 영상 출력이 검증되지 않았다. 사용하지 말 것.** build.ps1에도 포함하지 않는다.

현재 MVP에서는 [서명된 VDD 공식 릴리스](https://github.com/VirtualDrivers/Virtual-Display-Driver/releases)를 별도 설치하고 디스플레이 확장을 설정한다. 자동 모드는 설치된 MTT 장치의 정확한 하드웨어 ID를 확인해 관리자 권한으로 연결 시 활성화/종료 시 비활성화한다. 서명된 드라이버를 한 번 설치해야 하며 자체 드라이버는 아직 아니다. Sunshine/Moonlight는 필요 없다. 드라이버가 Windows QueryDisplayConfig에 간접 디스플레이로 표시되는지 확인해야 한다.

## 자체 드라이버 후속 개발

[Microsoft IddCx 샘플](https://github.com/microsoft/Windows-driver-samples/tree/main/video/IndirectDisplay)을 기준으로 WDK 프로젝트 및 INF 구성, 실제 스왑체인 acquire/release 루프, 디스플레이 모드 검증, 장치 제거 및 절전 처리를 구현하고 테스트해야 한다. 다음으로 사용자 모드 서버의 프레임 경로를 검증하고, 적절한 드라이버 서명 절차를 진행한다. 보안 설정을 변경하거나 Secure Boot를 해제하는 것을 MVP의 요구 사항으로 삼지 않는다.
