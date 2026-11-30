# Builds the self-contained app and the installer.
# Requires: .NET 10 SDK and Inno Setup 6 or newer (https://jrsoftware.org/isdl.php).
# Usage:  powershell -ExecutionPolicy Bypass -File .\build-installer.ps1

$ErrorActionPreference = "Stop"
Set-Location $PSScriptRoot

# Self-contained: users do not need to install .NET.
if (Test-Path publish) { Remove-Item -Recurse -Force publish }
dotnet publish -c Release -r win-x64 --self-contained true -o publish
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed" }

# Find the Inno Setup compiler (any version: 6, 7, ...).
$iscc = @("${env:ProgramFiles(x86)}", "$env:ProgramFiles", "$env:LOCALAPPDATA\Programs") |
    Where-Object { $_ -and (Test-Path $_) } |
    ForEach-Object { Get-ChildItem $_ -Directory -Filter "Inno Setup*" -ErrorAction SilentlyContinue } |
    ForEach-Object { Join-Path $_.FullName "ISCC.exe" } |
    Where-Object { Test-Path $_ } |
    Sort-Object -Descending | Select-Object -First 1
if (-not $iscc) { throw "Inno Setup not found. Install it from https://jrsoftware.org/isdl.php" }
Write-Host "Using $iscc"

& $iscc installer.iss
if ($LASTEXITCODE -ne 0) { throw "Inno Setup failed" }

Write-Host "Done: installer\" -ForegroundColor Green
Get-ChildItem installer\*.exe
