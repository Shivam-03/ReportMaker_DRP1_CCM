# Builds a self-contained, single-file release of PelletTester for the lab PC (no .NET install needed).
# Usage:  .\publish.ps1            -> output in .\publish\PelletTester
#         .\publish.ps1 -SkipTests

param(
    [switch]$SkipTests,
    [string]$Output = "publish\PelletTester",
    # Code signing (removes "Unknown publisher"; see docs/CODE_SIGNING.md). Use ONE of:
    [string]$CertThumbprint = "",   # certificate in the Windows store / USB token (EV certificates)
    [string]$PfxPath = "",          # certificate file (.pfx); the password is asked for
    [string]$TimestampUrl = "http://timestamp.digicert.com"
)

$ErrorActionPreference = "Stop"
Set-Location $PSScriptRoot

if (-not $SkipTests) {
    Write-Host "Running unit tests..." -ForegroundColor Cyan
    dotnet test PelletTester.Tests -c Release
    if ($LASTEXITCODE -ne 0) { throw "Unit tests failed - not publishing." }
}

if (Test-Path $Output) { Remove-Item $Output -Recurse -Force }

Write-Host "Publishing to $Output ..." -ForegroundColor Cyan
dotnet publish PelletTester\PelletTester.csproj `
    -c Release `
    -r win-x64 `
    --self-contained true `
    -p:PublishSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:EnableCompressionInSingleFile=true `
    -p:DebugType=embedded `
    -o $Output
if ($LASTEXITCODE -ne 0) { throw "Publish failed." }

$exe = Join-Path $Output "PelletTester.exe"
if ($CertThumbprint -or $PfxPath) {
    $signtool = Get-ChildItem "${env:ProgramFiles(x86)}\Windows Kits\10\bin\*\x64\signtool.exe" -ErrorAction SilentlyContinue |
        Sort-Object FullName -Descending | Select-Object -First 1
    if (-not $signtool) { throw "signtool.exe not found - install the Windows SDK (Signing Tools for Desktop Apps)." }
    $signArgs = @("sign", "/fd", "SHA256", "/tr", $TimestampUrl, "/td", "SHA256", "/d", "PelletTester")
    if ($CertThumbprint) { $signArgs += @("/sha1", $CertThumbprint) }
    else {
        $pwd = Read-Host "Password of $PfxPath" -AsSecureString
        $plain = [Runtime.InteropServices.Marshal]::PtrToStringAuto([Runtime.InteropServices.Marshal]::SecureStringToBSTR($pwd))
        $signArgs += @("/f", $PfxPath, "/p", $plain)
    }
    Write-Host "Signing $exe ..." -ForegroundColor Cyan
    & $signtool.FullName @signArgs $exe
    if ($LASTEXITCODE -ne 0) { throw "Signing failed." }
    & $signtool.FullName verify /pa /v $exe | Select-String "Issued to|Signing Certificate Chain" | Write-Host
}
else {
    Write-Host "Not signed (no -CertThumbprint / -PfxPath): Windows will show 'Unknown publisher'." -ForegroundColor Yellow
}

Copy-Item INSTALL.md $Output
Copy-Item plc "$Output\PLC_blocks" -Recurse
Write-Host ""
Write-Host "Done. Copy the folder '$Output' to the lab PC (see INSTALL.md)." -ForegroundColor Green
