#!/usr/bin/env bash
# TabletDisplay 자체 구현 빌드 (Linux에서 크로스 빌드 검증용)
set -e
cd "$(dirname "$0")"
dotnet publish windows/TabletDisplay.Server -c Release -r win-x64 --self-contained false -o dist/server
echo "서버: dist/server/TabletDisplay.Server.exe"
echo "APK는 Android SDK/Gradle 환경에서 android/ 빌드 (작성 환경에서는 수동 aapt2/kotlinc/d8 빌드로 검증)."
