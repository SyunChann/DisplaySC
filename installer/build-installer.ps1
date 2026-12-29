param([string]$Version, [switch]$SmokeTest)
$ErrorActionPreference = "Stop"
if (-not $Version) { $Version = (Get-Content (Join-Path $PSScriptRoot "version.txt") -Raw).Trim() }
if ($Version -notmatch '^\d+\.\d+\.\d+$') { throw "Invalid installer version: $Version" }
$root = Split-Path $PSScriptRoot -Parent
$compiler = (Get-Command ISCC.exe -ErrorAction SilentlyContinue).Source
if (-not $compiler) {
    $compiler = @(
        (Join-Path ${env:ProgramFiles(x86)} 'Inno Setup 6\ISCC.exe'),
        (Join-Path $env:ProgramFiles 'Inno Setup 6\ISCC.exe')
    ) | Where-Object { Test-Path $_ } | Select-Object -First 1
}
if (-not $compiler -and $env:GITHUB_ACTIONS -eq 'true') {
    choco install innosetup -y --no-progress
    if ($LASTEXITCODE -ne 0) { throw "Inno Setup installation failed" }
    $compiler = Join-Path ${env:ProgramFiles(x86)} 'Inno Setup 6\ISCC.exe'
}
if (-not $compiler -or -not (Test-Path $compiler)) { throw "Install Inno Setup 6.4+ first (https://jrsoftware.org/isinfo.php)." }

$temp = Join-Path ([IO.Path]::GetTempPath()) ("DisplaySC-installer-" + [Guid]::NewGuid().ToString("N"))
$payload = Join-Path $temp "payload"
$output = Join-Path $root "dist\installer"
$smoke = Join-Path $temp "smoke"
New-Item -ItemType Directory -Force $payload, $output | Out-Null
try {
    dotnet publish (Join-Path $root "windows/TabletDisplay.Manager") -c Release -r win-x64 --self-contained true -p:DebugType=None -o $payload
    if ($LASTEXITCODE -ne 0) { throw "Self-contained manager build failed" }
    dotnet publish (Join-Path $root "windows/TabletDisplay.Server") -c Release -r win-x64 --self-contained true -p:DebugType=None -o (Join-Path $payload "server")
    if ($LASTEXITCODE -ne 0) { throw "Self-contained server build failed" }
    & $compiler "/DMyAppVersion=$Version" "/DPayloadDir=$payload" "/DInstallerOutput=$output" (Join-Path $PSScriptRoot "DisplaySC.iss")
    if ($LASTEXITCODE -ne 0) { throw "Inno Setup build failed" }
    $setup = Join-Path $output "DisplaySC-Setup-x64.exe"
    if (-not (Test-Path $setup)) { throw "Installer missing" }
    if ($SmokeTest) {
        # CI only: install in an isolated temporary directory, test payload then uninstall.
        $result = Start-Process $setup -ArgumentList '/VERYSILENT','/SUPPRESSMSGBOXES','/NORESTART','/TASKS=""',('/DIR="' + $smoke + '"'),'/LANG=english' -Wait -PassThru
        if ($result.ExitCode -ne 0) { throw "Installer smoke test failed: $($result.ExitCode)" }
        if (-not (Test-Path (Join-Path $smoke 'TabletDisplay.exe')) -or -not (Test-Path (Join-Path $smoke 'coreclr.dll'))) { throw "Self-contained manager missing" }
        try {
            & (Join-Path $smoke 'server\TabletDisplay.Server.exe') --test-gpu
            if ($LASTEXITCODE -ne 0) { throw "Installed server WARP test failed" }
        } finally {
            $uninstall = Start-Process (Join-Path $smoke 'unins000.exe') -ArgumentList '/VERYSILENT','/SUPPRESSMSGBOXES','/NORESTART' -Wait -PassThru
            if ($uninstall.ExitCode -ne 0 -or (Test-Path (Join-Path $smoke 'TabletDisplay.exe'))) { throw "Uninstall smoke test failed" }
        }
        Write-Host "Installer smoke test passed (install, server self-test, uninstall)."
    }
    Get-Item $setup | Select-Object FullName, Length
} finally {
    Remove-Item -Recurse -Force $temp -ErrorAction SilentlyContinue
}
