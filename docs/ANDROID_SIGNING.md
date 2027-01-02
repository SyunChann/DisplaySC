# Android 공식 APK 서명

기존 디버그 APK는 CI마다 서명이 다를 수 있습니다. 공식 배포는 영구 키로 서명한 release APK만 사용합니다. 최초 전환 시 기존 디버그 앱을 제거해야 하며 앱 설정·페어링 정보가 삭제될 수 있습니다. 이후 동일 서명과 패키지 ID 및 증가된 versionCode로 업데이트합니다.

## 저장소 소유자: 최초 설정

Windows PowerShell에서 JDK 17 및 GitHub CLI가 필요합니다. Android Studio의 내장 JDK도 지원합니다.

```powershell
winget install --id GitHub.cli -e
# 새 PowerShell을 열고 실행
& gh auth login --hostname github.com
cd C:\Dev\DisplaySC
git pull --ff-only
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\setup-android-signing.ps1
```

스크립트는 기존 키가 있으면 재사용하고, 등록된 지문과 다른 키는 거부합니다. 새로운 키는 사용자 홈의 `.displaysc-signing\displaysc-release.p12`에 생성됩니다. 암호는 직접 입력하고 안전한 곳에 별도로 보관하세요. 키 파일은 암호화된 상태로 오프라인 백업하고 저장소에 올리지 마세요. GitHub Secrets에 키(Base64)와 암호를 등록하며 공개 SHA-256 지문은 Actions variable에 등록합니다. 비밀 값은 채팅에 붙여 넣지 마세요.

## 빌드 및 검증

- 일반 개발 빌드: `build.ps1 -Android` (debug APK, 배포 금지).
- CI 빌드: `build.ps1 -Android -AndroidRelease` (debug 및 서명되지 않은 release APK).
- 공식 릴리스: main의 `Release vX.Y.Z ...` 커밋에서 release 작업이 unsigned APK를 zipalign, apksigner sign, apksigner verify 합니다. 배포는 등록된 인증서 지문과 일치하는 경우에만 진행합니다. 키가 없을 때 디버그 APK로 대체하지 않습니다.
- 배포 산출물 `DisplaySC-Android.apk`, `ANDROID-SIGNER-SHA256.txt`, `SHA256SUMS.txt`. 향후 업데이트도 동일 지문이어야 합니다.

키 분실 시 기존 설치본을 업데이트할 수 없으므로 재생성하지 말고 백업에서 복원하세요. GitHub Actions Secrets는 값을 다시 읽을 수 있는 백업 수단이 아닙니다.
