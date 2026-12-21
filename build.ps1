param(
    [ValidateSet("Debug", "Release")]
    [string]$Configuration = "Release",
    [switch]$SelfContained
)

$ErrorActionPreference = "Stop"

Write-Host "==> Restoring & Building CypherOverlay ($Configuration, win-x64)..." -ForegroundColor Cyan

$publishArgs = @(
    "publish",
    ".\CypherOverlay.csproj",
    "-c", $Configuration,
    "-r", "win-x64",
    "-o", ".\publish\win-x64"
)

if ($SelfContained) {
    $publishArgs += "--self-contained", "true"
    $publishArgs += "-p:PublishSingleFile=true"
    $publishArgs += "-p:IncludeNativeLibrariesForSelfExtract=true"
} else {
    $publishArgs += "--self-contained", "false"
}

& dotnet @publishArgs

Write-Host "==> Build hoàn tất! File chạy nằm tại: .\publish\win-x64\CypherOverlay.exe" -ForegroundColor Green
