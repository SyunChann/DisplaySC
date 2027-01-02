param([switch]$Android, [switch]$TestGpu, [switch]$Installer, [switch]$AndroidRelease)
$ErrorActionPreference = "Stop"
Set-Location $PSScriptRoot
if ($AndroidRelease -and -not $Android) { throw '-AndroidRelease requires -Android' }
dotnet publish windows/TabletDisplay.Manager -c Release -r win-x64 --self-contained false -o dist/pc
if ($LASTEXITCODE -ne 0) { throw "Manager build failed" }
dotnet publish windows/TabletDisplay.Server -c Release -r win-x64 --self-contained false -o dist/pc/server
if ($LASTEXITCODE -ne 0) { throw "Server build failed" }
if ($TestGpu -or $env:GITHUB_ACTIONS -eq 'true') {
    & .\dist\pc\server\TabletDisplay.Server.exe --test-clock
    if ($LASTEXITCODE -ne 0) { throw "Clock telemetry test failed" }
    & .\dist\pc\server\TabletDisplay.Server.exe --test-latency
    if ($LASTEXITCODE -ne 0) { throw "Pipeline latency test failed" }
    & .\dist\pc\server\TabletDisplay.Server.exe --test-gpu
    if ($LASTEXITCODE -ne 0) { throw "GPU shader correctness test failed" }
    & .\dist\pc\server\TabletDisplay.Server.exe --test-window-layout
    if ($LASTEXITCODE -ne 0) { throw "Window layout coordinate test failed" }
    & .\dist\pc\server\TabletDisplay.Server.exe --test-reconnect
    if ($LASTEXITCODE -ne 0) { throw "Reconnect protocol test failed" }
    & .\dist\pc\server\TabletDisplay.Server.exe --test-virtual-placement
    if ($LASTEXITCODE -ne 0) { throw "Virtual placement test failed" }
    & .\dist\pc\server\TabletDisplay.Server.exe --test-pairing
    if ($LASTEXITCODE -ne 0) { throw "Secure pairing test failed" }
    & .\dist\pc\server\TabletDisplay.Server.exe --test-adaptive
    if ($LASTEXITCODE -ne 0) { throw "Adaptive policy test failed" }
    & .\dist\pc\server\TabletDisplay.Server.exe --test-vdd-guard
    if ($LASTEXITCODE -ne 0) { throw "VDD recovery guard test failed" }
}
if ($Android) {
    Push-Location android
    try {
        if (Test-Path .\gradlew.bat) { & .\gradlew.bat assembleDebug }
        else { & gradle assembleDebug }
        if ($LASTEXITCODE -ne 0) { throw "Android build failed" }
        New-Item -Force -ItemType Directory ../dist/android | Out-Null
        Copy-Item app/build/outputs/apk/debug/app-debug.apk ../dist/android/DisplaySC-debug.apk -Force
        if ($AndroidRelease) {
            if (Test-Path .\gradlew.bat) { & .\gradlew.bat assembleRelease }
            else { & gradle assembleRelease }
            if ($LASTEXITCODE -ne 0) { throw 'Unsigned Android release build failed' }
            Copy-Item app/build/outputs/apk/release/app-release-unsigned.apk ../dist/android/DisplaySC-release-unsigned.apk -Force
        }
    } finally { Pop-Location }
}
if ($Installer -or $env:GITHUB_ACTIONS -eq 'true') {
    & .\installer\build-installer.ps1 -SmokeTest:($env:GITHUB_ACTIONS -eq 'true')
}
Write-Host "PC: dist/pc/TabletDisplay.exe (전체 pc 폴더 유지, .NET 8 Desktop Runtime 필요)"
