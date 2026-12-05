$ErrorActionPreference = "Stop"
Set-Location (Split-Path -Parent $PSScriptRoot)
dotnet publish ".\ClaudeAutoContinue.csproj" -c Release -r win-x64 --self-contained true /p:PublishSingleFile=true
if ($LASTEXITCODE -ne 0) { throw "A compilação falhou." }
Write-Host "Concluido. Executavel em bin\Release\net10.0-windows\win-x64\publish\ClaudeAutoContinue.exe" -ForegroundColor Green
