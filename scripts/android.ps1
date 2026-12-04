# Android build/test helper for this workstation.
#
# Why this exists: the machine PATH contains literal double quotes
# (e.g. "C:\Program Files\dotnet"). The JDK copies PATH into
# java.library.path, and Gradle passes it to the test worker, where the
# stray quotes break command-line parsing:
#   Error: Could not find or load main class Files\dotnet;...
# Sanitising PATH for this process tree fixes the launch without changing
# the machine configuration. A daemon started earlier keeps the old env,
# so the script stops it and runs without a daemon.
#
# Permanent fix (recommended, manual): remove the quotes from the user PATH.
param(
    [Parameter(ValueFromRemainingArguments = $true)]
    [string[]]$GradleArgs = @("testDebugUnitTest")
)

$ErrorActionPreference = "Stop"
$env:Path = ($env:Path -replace '"', '')

Push-Location (Join-Path $PSScriptRoot "..\android")
try {
    & .\gradlew.bat --stop 2>&1 | Out-Null
    & .\gradlew.bat --no-daemon @GradleArgs
    exit $LASTEXITCODE
}
finally {
    Pop-Location
}
