param(
    [string]$Source = (Join-Path (Split-Path -Parent $PSScriptRoot) "dist\CC60"),
    [string]$InstallDir = (Join-Path $env:LOCALAPPDATA "Programs\CC60"),
    [switch]$NoShortcut,
    [switch]$Launch
)

$ErrorActionPreference = "Stop"

if (-not (Test-Path (Join-Path $Source "CC60.exe"))) {
    throw "CC60.exe was not found in '$Source'. Run .\scripts\build.ps1 first."
}

New-Item -ItemType Directory -Path $InstallDir -Force | Out-Null
Copy-Item -Path (Join-Path $Source "*") -Destination $InstallDir -Recurse -Force

if (-not $NoShortcut) {
    $programs = Join-Path $env:APPDATA "Microsoft\Windows\Start Menu\Programs"
    New-Item -ItemType Directory -Path $programs -Force | Out-Null
    $shortcutPath = Join-Path $programs "CC60 Control Center.lnk"
    $shell = New-Object -ComObject WScript.Shell
    $shortcut = $shell.CreateShortcut($shortcutPath)
    $shortcut.TargetPath = Join-Path $InstallDir "CC60.exe"
    $shortcut.WorkingDirectory = $InstallDir
    $shortcut.Description = "CC60 Control Center"
    $shortcut.Save()
}

Write-Host "Installed CC60 to $InstallDir"
if ($Launch) {
    Start-Process (Join-Path $InstallDir "CC60.exe")
}
