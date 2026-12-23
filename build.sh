#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")"
dotnet publish windows/TabletDisplay.Manager -c Release -r win-x64 --self-contained false -o dist/pc
dotnet publish windows/TabletDisplay.Server -c Release -r win-x64 --self-contained false -o dist/pc/server
if [[ "${1:-}" == "--android" ]]; then
  (cd android; if [[ -f gradlew ]]; then bash gradlew assembleDebug; else gradle assembleDebug; fi)
  mkdir -p dist/android
  cp android/app/build/outputs/apk/debug/app-debug.apk dist/android/DisplaySC-debug.apk
fi
