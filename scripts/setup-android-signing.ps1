# Run locally as the repository owner. Never run in CI or share the password/key.
param([string]$KeyPath = (Join-Path $env:USERPROFILE ".displaysc-signing\displaysc-release.p12"))
$ErrorActionPreference = "Stop"
$repo = "SyunChann/DisplaySC"
$alias = "displaysc"
function Set-RepositorySecret([string]$Name, [string]$Value) {
    # Write exact bytes without PowerShell pipeline line endings or command-line password exposure.
    $psi = New-Object System.Diagnostics.ProcessStartInfo
    $psi.FileName = (Get-Command gh -ErrorAction Stop).Source
    $psi.Arguments = "secret set $Name --repo $repo"
    $psi.UseShellExecute = $false
    $psi.RedirectStandardInput = $true
    $proc = [System.Diagnostics.Process]::Start($psi)
    try {
        $proc.StandardInput.Write($Value)
        $proc.StandardInput.Close()
        $proc.WaitForExit()
        if ($proc.ExitCode -ne 0) { throw "Secret registration failed: $Name" }
    } finally { $proc.Dispose() }
}
if (-not (Get-Command gh -ErrorAction SilentlyContinue)) { throw "Install GitHub CLI (winget install --id GitHub.cli -e), reopen PowerShell, then gh auth login." }
& gh auth status --hostname github.com
if ($LASTEXITCODE -ne 0) { throw "Run gh auth login --hostname github.com first." }
$keytool = (Get-Command keytool.exe -ErrorAction SilentlyContinue).Source
if (-not $keytool) {
    $candidates = @()
    if ($env:JAVA_HOME) { $candidates += (Join-Path $env:JAVA_HOME "bin\keytool.exe") }
    $candidates += (Join-Path $env:ProgramFiles "Android\Android Studio\jbr\bin\keytool.exe")
    $keytool = $candidates | Where-Object { Test-Path $_ } | Select-Object -First 1
}
if (-not $keytool) { throw "JDK 17 keytool not found. Install a JDK or Android Studio." }
$variables = & gh variable list --repo $repo --json name,value
if ($LASTEXITCODE -ne 0) { throw "Cannot read repository variables; check admin permissions." }
$pinned = @($variables | ConvertFrom-Json | Where-Object { $_.name -eq "DISPLAYSC_ANDROID_CERT_SHA256" }) | Select-Object -First 1
$KeyPath = [IO.Path]::GetFullPath($KeyPath)
$existing = Test-Path -LiteralPath $KeyPath
if ($pinned -and -not $existing) { throw "A signer is already registered. Restore its backed-up keystore; never generate a replacement." }
if (-not $existing) {
    $directory = Split-Path -Parent $KeyPath
    New-Item -ItemType Directory -Force -Path $directory | Out-Null
    Write-Host "Creating permanent signing key at $KeyPath"
}
$secret = Read-Host "Keystore password (at least 12 ASCII characters, no whitespace; remember it)" -AsSecureString
$plain = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($secret)
$cert = Join-Path ([IO.Path]::GetTempPath()) ("displaysc-cert-" + [Guid]::NewGuid().ToString("N") + ".der")
try {
    $env:DISPLAYSC_LOCAL_KEY_PASS = [Runtime.InteropServices.Marshal]::PtrToStringBSTR($plain)
    if ($env:DISPLAYSC_LOCAL_KEY_PASS -notmatch '^[!-~]{12,}$') { throw "Use at least 12 printable ASCII characters without spaces." }
    if (-not $existing) {
        $confirm = Read-Host "Confirm new keystore password" -AsSecureString
        $confirmPtr = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($confirm)
        try {
            if ([Runtime.InteropServices.Marshal]::PtrToStringBSTR($confirmPtr) -cne $env:DISPLAYSC_LOCAL_KEY_PASS) { throw "Password mismatch." }
        } finally { [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($confirmPtr); $confirm.Dispose() }
        & $keytool -genkeypair -keystore $KeyPath -storetype PKCS12 -alias $alias -keyalg RSA -keysize 3072 -validity 10000 -dname "CN=DisplaySC Android Release" -storepass:env DISPLAYSC_LOCAL_KEY_PASS -keypass:env DISPLAYSC_LOCAL_KEY_PASS
        if ($LASTEXITCODE -ne 0) { throw "Key generation failed." }
    }
    & $keytool -exportcert -keystore $KeyPath -storetype PKCS12 -alias $alias -storepass:env DISPLAYSC_LOCAL_KEY_PASS -file $cert
    if ($LASTEXITCODE -ne 0) { throw "Cannot open keystore; check password and alias." }
    $fingerprint = (Get-FileHash -LiteralPath $cert -Algorithm SHA256).Hash.ToLowerInvariant()
    if ($pinned -and $pinned.value -ine $fingerprint) { throw "Signer fingerprint mismatch. Refusing to overwrite registered signing secrets." }
    # gh encrypts these values before upload. Pipe data via stdin, never put it in command arguments or print it.
    Set-RepositorySecret "DISPLAYSC_ANDROID_KEYSTORE_B64" ([Convert]::ToBase64String([IO.File]::ReadAllBytes($KeyPath)))
    Set-RepositorySecret "DISPLAYSC_ANDROID_KEYSTORE_PASSWORD" $env:DISPLAYSC_LOCAL_KEY_PASS
    & gh variable set DISPLAYSC_ANDROID_CERT_SHA256 --repo $repo --body $fingerprint
    if ($LASTEXITCODE -ne 0) { throw "Public fingerprint registration failed." }
    Write-Host "Android signing is configured. Public SHA-256: $fingerprint"
    Write-Host "Back up the encrypted keystore at $KeyPath and keep its password separately. Never delete or replace it."
} finally {
    Remove-Item Env:DISPLAYSC_LOCAL_KEY_PASS -ErrorAction SilentlyContinue
    [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($plain)
    $secret.Dispose()
    Remove-Item -LiteralPath $cert -Force -ErrorAction SilentlyContinue
}
