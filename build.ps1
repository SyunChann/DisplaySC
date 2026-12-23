# TabletDisplay 자체 구현 빌드 (Windows)
$ErrorActionPreference = "Stop"
dotnet publish windows/TabletDisplay.Server -c Release -r win-x64 --self-contained false -o dist/server
Write-Host "서버: dist/server/TabletDisplay.Server.exe (.NET 8 런타임 필요)"
Write-Host "클라이언트 APK는 Android Studio에서 android/ 를 열어 빌드하세요."
Write-Host "드라이버는 driver/README.md 참고 (WDK + 테스트 서명)."
