param(
    [string]$InstallDir = (Join-Path $env:LOCALAPPDATA "Programs\CC60"),
    [switch]$RemoveUserData
)

$ErrorActionPreference = "Continue"

Get-Process -Name "CC60" -ErrorAction SilentlyContinue | Stop-Process -Force

if (Test-Path $InstallDir) {
    Remove-Item -Path $InstallDir -Recurse -Force
    Write-Host "Removed $InstallDir"
}

$shortcutPath = Join-Path $env:APPDATA "Microsoft\Windows\Start Menu\Programs\CC60 Control Center.lnk"
if (Test-Path $shortcutPath) {
    Remove-Item -Path $shortcutPath -Force
}

Remove-ItemProperty `
    -Path "HKCU:\Software\Microsoft\Windows\CurrentVersion\Run" `
    -Name "CC60" `
    -ErrorAction SilentlyContinue

if ($RemoveUserData) {
    Remove-Item -Path (Join-Path $env:APPDATA "CC60") -Recurse -Force -ErrorAction SilentlyContinue
    Remove-Item -Path (Join-Path $env:LOCALAPPDATA "CC60") -Recurse -Force -ErrorAction SilentlyContinue
    Write-Host "Removed CC60 user data"
}
