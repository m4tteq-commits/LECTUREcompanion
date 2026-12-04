# Starts the Phase 3 server locally with SQLite for the Android E2E test.
#
# Run this in one terminal:
#   powershell -ExecutionPolicy Bypass -File scripts/run-phase3-e2e.ps1
#
# Then run the instrumented test in another terminal (emulator-5554):
#   cd android
#   .\gradlew.bat :core:data:connectedDebugAndroidTest `
#     "-Pandroid.testInstrumentationRunnerArguments.class=com.lecturecompanion.core.data.sync.SyncE2ETest"
#
# The Android test targets http://10.0.2.2:5199 and uses the same admin token.
# SQLite data and blobs are written under %LOCALAPPDATA%\Temp\opencode\lc-e2e.

param(
    [int]$Port = 5199,
    [string]$AdminToken = "e2e-admin-token-0123456789abcdef",
    [string]$DataDir = (Join-Path $env:LOCALAPPDATA "Temp\opencode\lc-e2e")
)

$ErrorActionPreference = "Stop"
$repoRoot = Split-Path -Parent $PSScriptRoot
$project = Join-Path $repoRoot "server\src\LectureCompanion.Server\LectureCompanion.Server.csproj"

New-Item -ItemType Directory -Force -Path $DataDir | Out-Null
$dbPath = Join-Path $DataDir "e2e.db"
$blobRoot = Join-Path $DataDir "blobs"

$env:ASPNETCORE_ENVIRONMENT = "Development"
$env:LC_ADMIN_TOKEN = $AdminToken
$env:Database__Provider = "sqlite"
$env:ConnectionStrings__Sqlite = "Data Source=$dbPath"
$env:Storage__BlobRoot = $blobRoot
$env:ASPNETCORE_URLS = "http://0.0.0.0:$Port"

Write-Host "Building server..."
dotnet build $project -c Debug | Out-Host
if ($LASTEXITCODE -ne 0) {
    throw "Server build failed."
}

Write-Host "Starting server on http://0.0.0.0:$Port"
Write-Host "SQLite: $dbPath"
Write-Host "Blobs:  $blobRoot"
Write-Host "Press Ctrl+C to stop."

dotnet run --project $project --no-build --no-launch-profile --urls "http://0.0.0.0:$Port"
