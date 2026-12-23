# TabletDisplay 빌드 스크립트 (Windows PowerShell)
# 요구사항: .NET 8 SDK, (Android 빌드 시) JDK 17 + Android SDK
$ErrorActionPreference = "Stop"
$Root = Split-Path -Parent $MyInvocation.MyCommand.Path

Write-Host "== Windows 관리 프로그램 (WPF) 빌드 =="
dotnet publish "$Root\windows\TabletDisplay.Manager\TabletDisplay.Manager.csproj" `
    -c Release -r win-x64 --self-contained false `
    -o "$Root\dist\windows"
Write-Host "산출물: $Root\dist\windows\TabletDisplay.exe"

if (Get-Command java -ErrorAction SilentlyContinue) {
    Write-Host "== Android 동반 앱 (APK) 빌드 =="
    Push-Location "$Root\android"
    try {
        if (Test-Path ".\gradlew.bat") {
            .\gradlew.bat assembleDebug
        } elseif (Get-Command gradle -ErrorAction SilentlyContinue) {
            gradle assembleDebug
        } else {
            Write-Warning "Gradle이 없습니다. Android Studio로 android 폴더를 열어 빌드하거나 Gradle을 설치하세요."
        }
        $apk = "app\build\outputs\apk\debug\app-debug.apk"
        if (Test-Path $apk) {
            New-Item -ItemType Directory -Force "$Root\dist\android" | Out-Null
            Copy-Item $apk "$Root\dist\android\TabletDisplay-companion-debug.apk"
            Write-Host "산출물: $Root\dist\android\TabletDisplay-companion-debug.apk"
        }
    } finally { Pop-Location }
} else {
    Write-Warning "JDK가 없어 Android 빌드를 건너뜁니다."
}
