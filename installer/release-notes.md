## DisplaySC v0.3.1

- 창 X / 최소화: 시스템 트레이로 숨기고 태블릿 연결 유지
- 트레이에서 서버 종료 / 프로그램 종료 / 창 복원
- 마지막 연결 설정 자동 저장
- 가상 디스플레이 제어 시 반복 PowerShell 조회 제거, 종료 대기 로그 추가
- GPU 색상 변환 및 저지연 스트리밍, Android 소형 연결 종료 버튼과 통계 토글
- Windows 11 x64 설치 프로그램 (.NET 8 런타임 포함)

### 설치
- Windows: DisplaySC-Setup-x64.exe
- Android: DisplaySC-Android.apk (기존 앱이 연결된다면 재설치 불필요)
- MTT VDD는 서명된 공식 드라이버를 최초 1회 설치하세요. USB 연결에는 ADB가 필요합니다.
- 업데이트/제거 전 트레이에서 프로그램 종료를 선택하세요.
- Windows 설치 파일은 코드 서명되지 않았으며 Android APK도 디버그 서명 상태입니다.
- SHA256SUMS.txt에서 빌드 파일의 해시를 확인할 수 있습니다.

CI에서 Windows 설치 및 제거, WARP GPU 변환 테스트, Android 빌드를 검증합니다.
실제 VDD 종료 속도 및 태블릿 표시 지연은 사용자 기기에서 확인이 필요합니다.
