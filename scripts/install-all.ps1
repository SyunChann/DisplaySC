# TabletDisplay 전체 설치 도우미
# Sunshine(GPL-3.0)과 Virtual Display Driver(MIT)는 재배포하지 않고
# 각 프로젝트의 공식 GitHub 릴리스에서 직접 내려받아 설치합니다.
$ErrorActionPreference = "Stop"
$dl = Join-Path $env:TEMP "TabletDisplay-setup"
New-Item -ItemType Directory -Force $dl | Out-Null

function Get-LatestAsset($repo, $pattern) {
    $rel = Invoke-RestMethod "https://api.github.com/repos/$repo/releases/latest" -Headers @{ "User-Agent" = "TabletDisplay" }
    $asset = $rel.assets | Where-Object { $_.name -like $pattern } | Select-Object -First 1
    if (-not $asset) { throw "$repo 릴리스에서 $pattern 파일을 찾지 못했습니다." }
    $path = Join-Path $dl $asset.name
    Write-Host "다운로드: $($asset.name)"
    Invoke-WebRequest $asset.browser_download_url -OutFile $path
    return $path
}

Write-Host "1/3 Virtual Display Driver 설치"
$vdd = Get-LatestAsset "VirtualDrivers/Virtual-Display-Driver" "*.exe"
Start-Process $vdd -Wait

Write-Host "2/3 Sunshine 설치"
$sun = Get-LatestAsset "LizardByte/Sunshine" "*windows*.exe"
Start-Process $sun -Wait

Write-Host "3/3 .NET 8 Desktop Runtime 확인"
$rt = & dotnet --list-runtimes 2>$null | Select-String "Microsoft.WindowsDesktop.App 8"
if (-not $rt) {
    Write-Host ".NET 8 Desktop Runtime이 없습니다. 다운로드 페이지를 엽니다."
    Start-Process "https://dotnet.microsoft.com/download/dotnet/8.0"
} else {
    Write-Host "설치되어 있습니다."
}

Write-Host ""
Write-Host "태블릿에는 Play 스토어에서 Moonlight Game Streaming을 설치하세요."
Write-Host "그다음 TabletDisplay.exe를 실행해 프로파일을 적용하면 됩니다."
