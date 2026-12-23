# 가상 디스플레이 드라이버 (IddCx)

Windows에 2944x1840@144Hz 가상 모니터 1개를 만들어 "확장" 화면을 얻기 위한 최소 드라이버 소스.

## 상태 (중요)

- **컴파일 검증 안 됨.** 작성 환경(Linux)에 WDK/IddCx 헤더가 없어 빌드하지 못했다.
  Microsoft IddCx 샘플(IndirectDisplayDriverSample) 구조를 따랐으나, 콜백 시그니처와
  스왑체인 프레임 수신 부분(TODO 표시)은 빌드 환경에서 샘플과 대조해 조정해야 한다.
- 드라이버 없이도 서버는 기존 디스플레이(메인/보조 모니터)를 캡처해 전송할 수 있다.
  즉 드라이버는 "태블릿 전용 확장 화면"을 만들기 위한 것이고, 복제/기존 화면 전송은 드라이버 없이 된다.

## 빌드 (Windows에서)

1. Visual Studio 2022 + Windows Driver Kit(WDK) 설치.
2. IddCx 샘플 프로젝트를 열고 `Driver.cpp`/`TabletDisplayDriver.inf`를 교체하는 방식이 가장 빠르다.
   (프로젝트 설정: UMDF2, IddCx 라이브러리 링크, 타깃 Windows 10 17763+)
3. 빌드하면 `TabletDisplayDriver.dll` + `.inf` + `.cat` 생성.

## 설치 (본인 PC 전용, 테스트 서명)

서명되지 않은 드라이버는 일반 모드에서 설치되지 않는다. 본인 사용 전제로 테스트 서명 모드를 쓴다.

1. 관리자 PowerShell: `bcdedit /set testsigning on` 후 재부팅.
   - 화면 오른쪽 아래 "테스트 모드" 워터마크가 생긴다. 끄려면 `bcdedit /set testsigning off`.
   - Secure Boot가 켜져 있으면 테스트 서명 모드가 거부될 수 있다. 그 경우 UEFI에서 Secure Boot를 꺼야 한다(보안 약화, 본인 판단).
2. 테스트 인증서로 서명: `signtool sign /fd SHA256 /a TabletDisplayDriver.cat` (WDK의 makecert/signtool 사용, 인증서를 로컬 컴퓨터 "신뢰할 수 있는 루트 인증 기관"과 "신뢰할 수 있는 게시자"에 등록).
3. 장치 관리자 -> 동작 -> 레거시 하드웨어 추가 -> INF 선택, 또는
   `pnputil /add-driver TabletDisplayDriver.inf /install` 후
   `devcon install TabletDisplayDriver.inf Root\TabletDisplayDriver` (devcon은 WDK 포함).
4. 디스플레이 설정에 모니터가 하나 더 뜨면 성공. 서버 `--list`에도 나타난다.

## 서명 없이 안 되는 부분

- 일반 모드(테스트 서명 꺼짐)에서는 설치 자체가 차단된다.
- 배포하려면 Microsoft 하드웨어 개발자 센터의 드라이버 서명(EV 인증서 등)이 필요하다. 본인 전용이면 테스트 서명으로 충분하다.
