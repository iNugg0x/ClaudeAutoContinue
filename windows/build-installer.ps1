
# ============================================
# Claude Auto Continue - Installer Builder
# Version 1.0.0
# Inno Setup 7.1.1 + .NET 10
# ============================================

$ErrorActionPreference = "Stop"

# Project directory
$ProjectRoot = Split-Path -Parent $PSScriptRoot
Set-Location $ProjectRoot

Write-Host ""
Write-Host "============================================" -ForegroundColor Cyan
Write-Host " Claude Auto Continue - Installer Builder" -ForegroundColor Cyan
Write-Host "============================================" -ForegroundColor Cyan
Write-Host ""

# --------------------------------------------
# 1. Find Inno Setup
# --------------------------------------------

Write-Host "[1/4] Searching for Inno Setup..." -ForegroundColor Yellow

$isccCandidates = @(
    "$env:LOCALAPPDATA\Programs\Inno Setup 7\ISCC.exe",
    "$env:ProgramFiles(x86)\Inno Setup 7\ISCC.exe",
    "$env:ProgramFiles\Inno Setup 7\ISCC.exe",
    "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe",
    "$env:ProgramFiles(x86)\Inno Setup 6\ISCC.exe",
    "$env:ProgramFiles\Inno Setup 6\ISCC.exe"
)

$iscc = $isccCandidates |
    Where-Object { Test-Path $_ } |
    Select-Object -First 1

if (-not $iscc) {
    throw "Inno Setup not found. Install it from https://jrsoftware.org/isdl.php"
}

Write-Host "Found: $iscc" -ForegroundColor Green

# --------------------------------------------
# 2. Check .NET SDK
# --------------------------------------------

Write-Host ""
Write-Host "[2/4] Checking .NET SDK..." -ForegroundColor Yellow

$dotnet = Get-Command dotnet -ErrorAction SilentlyContinue

if (-not $dotnet) {
    throw ".NET 10 SDK not found. Install it from https://dotnet.microsoft.com/download/dotnet/10.0"
}

dotnet --version

if ($LASTEXITCODE -ne 0) {
    throw "Unable to verify .NET SDK."
}

# --------------------------------------------
# 3. Read application version
# --------------------------------------------

Write-Host ""
Write-Host "[3/4] Reading application version..." -ForegroundColor Yellow

$projectFile = Join-Path $ProjectRoot "ClaudeAutoContinue.csproj"

if (-not (Test-Path $projectFile)) {
    throw "ClaudeAutoContinue.csproj not found."
}

[xml]$projectXml = Get-Content $projectFile -Raw

$versionNode = $projectXml.SelectSingleNode(
    "//*[local-name()='Version']"
)

if (-not $versionNode -or [string]::IsNullOrWhiteSpace($versionNode.InnerText)) {
    throw "Application version not found in project file."
}

$version = $versionNode.InnerText.Trim()

Write-Host "Application version: $version" -ForegroundColor Green

# --------------------------------------------
# 4. Publish application
# --------------------------------------------

Write-Host ""
Write-Host "[4/4] Publishing application..." -ForegroundColor Yellow

$publishDir = Join-Path $ProjectRoot "publish"
$artifactsDir = Join-Path $ProjectRoot "artifacts"

if (Test-Path $publishDir) {
    Remove-Item $publishDir -Recurse -Force
}

New-Item -ItemType Directory -Path $publishDir -Force | Out-Null
New-Item -ItemType Directory -Path $artifactsDir -Force | Out-Null

& dotnet publish ".\ClaudeAutoContinue.csproj" `
    -c Release `
    -r win-x64 `
    --self-contained true `
    /p:PublishSingleFile=true `
    /p:DebugType=none `
    -o $publishDir

if ($LASTEXITCODE -ne 0) {
    throw "Application publishing failed."
}

$exePath = Join-Path $publishDir "ClaudeAutoContinue.exe"

if (-not (Test-Path $exePath)) {
    throw "ClaudeAutoContinue.exe was not generated."
}

Write-Host "Application published successfully." -ForegroundColor Green

# --------------------------------------------
# 5. Compile installer
# --------------------------------------------

Write-Host ""
Write-Host "Compiling Windows installer..." -ForegroundColor Yellow

$installerScript = Join-Path $ProjectRoot "windows\installer.iss"

if (-not (Test-Path $installerScript)) {
    throw "windows\installer.iss not found."
}

& $iscc "/DAppVersion=$version" $installerScript

if ($LASTEXITCODE -ne 0) {
    throw "Inno Setup compilation failed."
}

# --------------------------------------------
# 6. Verify installer
# --------------------------------------------

$installerPath = Join-Path $artifactsDir "ClaudeAutoContinue-$version-Setup.exe"

if (-not (Test-Path $installerPath)) {
    throw "Installer file was not found after compilation."
}

# --------------------------------------------
# Finished
# --------------------------------------------

Write-Host ""
Write-Host "============================================" -ForegroundColor Green
Write-Host " INSTALLER CREATED SUCCESSFULLY!" -ForegroundColor Green
Write-Host "============================================" -ForegroundColor Green
Write-Host ""
Write-Host "Version:   $version" -ForegroundColor White
Write-Host "Installer: $installerPath" -ForegroundColor White
Write-Host ""

Start-Process explorer.exe -ArgumentList "/select,`"$installerPath`""
