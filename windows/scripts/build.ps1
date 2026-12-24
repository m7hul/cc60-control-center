param(
    [ValidateSet("Debug", "Release")]
    [string]$Configuration = "Release",
    [switch]$FrameworkDependent
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
Push-Location $root

try {
    dotnet test "CC60.Windows.sln" -c $Configuration -v minimal
    if ($LASTEXITCODE -ne 0) {
        exit $LASTEXITCODE
    }

    $output = Join-Path $root "dist\CC60"
    if (Test-Path $output) {
        Remove-Item $output -Recurse -Force
    }

    $selfContained = if ($FrameworkDependent) { "false" } else { "true" }
    dotnet publish "src\CC60.App\CC60.App.csproj" `
        -c $Configuration `
        -r win-x64 `
        --self-contained $selfContained `
        -p:PublishSingleFile=true `
        -p:IncludeNativeLibrariesForSelfExtract=true `
        -p:DebugType=None `
        -o $output

    if ($LASTEXITCODE -ne 0) {
        exit $LASTEXITCODE
    }

    Write-Host "Published CC60 to $output"
}
finally {
    Pop-Location
}
