# Builds a self-contained, single-file release of PelletTester for the lab PC (no .NET install needed).
# Usage:  .\publish.ps1            -> output in .\publish\PelletTester
#         .\publish.ps1 -SkipTests

param(
    [switch]$SkipTests,
    [string]$Output = "publish\PelletTester"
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

Copy-Item INSTALL.md $Output
Copy-Item plc "$Output\PLC_blocks" -Recurse
Write-Host ""
Write-Host "Done. Copy the folder '$Output' to the lab PC (see INSTALL.md)." -ForegroundColor Green
