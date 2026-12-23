#!/usr/bin/env bash
# TabletDisplay 빌드 스크립트 (Linux/macOS)
# WPF는 EnableWindowsTargeting으로 교차 빌드되며, 실행은 Windows에서만 가능합니다.
set -euo pipefail
ROOT="$(cd "$(dirname "$0")" && pwd)"

echo "== Windows 관리 프로그램 (WPF) 교차 빌드 =="
dotnet publish "$ROOT/windows/TabletDisplay.Manager/TabletDisplay.Manager.csproj" \
  -c Release -r win-x64 --self-contained false \
  -o "$ROOT/dist/windows"
echo "산출물: $ROOT/dist/windows/TabletDisplay.exe (Windows에서 실행)"

if command -v java >/dev/null 2>&1; then
  echo "== Android 동반 앱 (APK) 빌드 =="
  cd "$ROOT/android"
  if [ -x ./gradlew ]; then
    ./gradlew assembleDebug
  elif command -v gradle >/dev/null 2>&1; then
    gradle assembleDebug
  else
    echo "Gradle이 없습니다. Android Studio로 android 폴더를 열어 빌드하거나 Gradle을 설치하세요." >&2
    exit 1
  fi
  mkdir -p "$ROOT/dist/android"
  cp app/build/outputs/apk/debug/app-debug.apk "$ROOT/dist/android/TabletDisplay-companion-debug.apk"
  echo "산출물: $ROOT/dist/android/TabletDisplay-companion-debug.apk"
else
  echo "JDK가 없어 Android 빌드를 건너뜁니다." >&2
fi
