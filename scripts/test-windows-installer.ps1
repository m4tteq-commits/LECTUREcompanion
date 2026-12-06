param(
    [Parameter(Mandatory)] [string]$Installer,
    [string]$PreviousInstaller,
    [string]$ModelFixture
)

$ErrorActionPreference = 'Stop'
$setup = (Resolve-Path -LiteralPath $Installer).Path
$previousSetup = if ($PreviousInstaller) { (Resolve-Path -LiteralPath $PreviousInstaller).Path } else { $setup }
$modelSource = if ($ModelFixture) { (Resolve-Path -LiteralPath $ModelFixture).Path } else { $null }
$uninstallKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\LectureCompanion.Windows_is1'
if (Test-Path -LiteralPath $uninstallKey) {
    throw 'Run this test in a Windows account without an existing Lecture Companion installation.'
}

$root = Join-Path ([System.IO.Path]::GetTempPath()) ('lecture-installer-test-' + [guid]::NewGuid().ToString('N'))
$program = Join-Path $root 'program'
$previousLocal = $env:LOCALAPPDATA
$previousProfile = $env:USERPROFILE
$env:USERPROFILE = $root
$env:LOCALAPPDATA = Join-Path $root 'AppData\Local'
New-Item -ItemType Directory -Force -Path $env:LOCALAPPDATA | Out-Null
$appData = Join-Path $env:LOCALAPPDATA 'LectureCompanion'
$database = Join-Path $appData 'lecturecompanion.db'
$app = $null
$engine = $null
$uninstaller = Join-Path $program 'unins000.exe'

try {
    $resolvedLocal = & (Get-Process -Id $PID).Path -NoProfile -Command '[Environment]::GetFolderPath("LocalApplicationData")'
    if ($resolvedLocal -ne $env:LOCALAPPDATA) { throw 'The test application profile could not be isolated.' }

    $installArguments = @('/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', '/NOCLOSEAPPLICATIONS',
        '/NOICONS', "/DIR=`"$program`"")
    $installerRun = Start-Process -FilePath $previousSetup -ArgumentList $installArguments -PassThru -Wait -WindowStyle Hidden
    if ($installerRun.ExitCode -ne 0) { throw "Install failed with exit code $($installerRun.ExitCode)." }

    $app = Start-Process -FilePath (Join-Path $program 'LectureCompanion.App.exe') `
        -WorkingDirectory $program -PassThru -WindowStyle Hidden
    $deadline = (Get-Date).AddSeconds(45)
    do {
        $app.Refresh()
        if ($app.HasExited) { throw "Application exited with code $($app.ExitCode)." }
        if ((Test-Path -LiteralPath $database) -and $app.MainWindowHandle -ne 0) { break }
        Start-Sleep -Milliseconds 500
    } while ((Get-Date) -lt $deadline)
    if (-not (Test-Path -LiteralPath $database) -or $app.MainWindowHandle -eq 0) {
        throw 'Application startup did not create its window and isolated database.'
    }
    if (-not $app.CloseMainWindow() -or -not $app.WaitForExit(15000)) { throw 'Application did not close normally.' }

    if ($PreviousInstaller) {
        $previousVersion = (Get-ItemProperty -LiteralPath $uninstallKey).DisplayVersion
        $seed = @'
import sqlite3, sys
with sqlite3.connect(sys.argv[1]) as db:
    assert not db.execute("select 1 from sqlite_master where name='study_material_sync'").fetchone()
    db.execute("insert into lectures (id,title,recorded_at,duration_ms,state,interrupted,created_at,updated_at,rev) values ('upgrade-fixture','Curs păstrat',1,1000,'Recorded',0,1,1,1)")
    db.execute("insert into notes (id,lecture_id,body,timestamp_ms,kind,created_at,updated_at,rev) values ('upgrade-note','upgrade-fixture','Notiță păstrată',750,'quick',1,1,1)")
'@
        $seed | py - $database
        if ($LASTEXITCODE) { throw 'Could not seed the database of the previous build.' }
        if ($modelSource) {
            $modelDir = Join-Path $appData 'LocalAI\models\whisper-small-q5_1'
            New-Item -ItemType Directory -Force $modelDir | Out-Null
            $installedModel = Join-Path $modelDir (Split-Path -Leaf $modelSource)
            Copy-Item -LiteralPath $modelSource -Destination $installedModel
            $modelHash = (Get-FileHash -LiteralPath $installedModel).Hash
        }
        $databaseHash = (Get-FileHash -LiteralPath $database).Hash
        $upgrade = Start-Process -FilePath $setup -ArgumentList $installArguments -PassThru -Wait -WindowStyle Hidden
        if ($upgrade.ExitCode -ne 0 -or (Get-FileHash -LiteralPath $database).Hash -ne $databaseHash) {
            throw 'The update installer did not preserve the previous database file.'
        }
        $app = Start-Process -FilePath (Join-Path $program 'LectureCompanion.App.exe') `
            -WorkingDirectory $program -PassThru -WindowStyle Hidden
        $deadline = (Get-Date).AddSeconds(45)
        do {
            $app.Refresh()
            if ($app.HasExited) { throw "Updated app exited with code $($app.ExitCode)." }
            if ($app.MainWindowHandle -ne 0) { break }
            Start-Sleep -Milliseconds 500
        } while ((Get-Date) -lt $deadline)
        if ($app.MainWindowHandle -eq 0 -or -not $app.CloseMainWindow() -or -not $app.WaitForExit(15000)) {
            throw 'The updated app did not open and close normally.'
        }
        $verify = @'
import sqlite3, sys
with sqlite3.connect(sys.argv[1]) as db:
    assert db.execute("pragma integrity_check").fetchone() == ('ok',)
    assert db.execute("select 1 from __EFMigrationsHistory where MigrationId like '%Phase8StudyMaterialSync'").fetchone()
    assert db.execute("select lecture_id,timestamp_ms from notes where id='upgrade-note'").fetchone() == ('upgrade-fixture',750)
print('WINDOWS_UPGRADE_MIGRATION_AND_LIBRARY_OK')
'@
        $verify | py - $database
        if ($LASTEXITCODE) { throw 'The migrated database did not preserve the fixture.' }
        if ($modelSource -and (Get-FileHash -LiteralPath $installedModel).Hash -ne $modelHash) {
            throw 'The model file changed after the upgrade.'
        }
        "WINDOWS_UPGRADE_PREVIOUS=$previousVersion CURRENT=$((Get-ItemProperty -LiteralPath $uninstallKey).DisplayVersion)"
        if ($modelSource) { "WINDOWS_UPGRADE_MODEL_SHA256=$modelHash" }
    }

    $listener = [Net.Sockets.TcpListener]::new([Net.IPAddress]::Loopback, 0)
    try { $listener.Start(); $port = $listener.LocalEndpoint.Port } finally { $listener.Stop() }
    $engineRoot = Join-Path $root 'engine-data'
    $engine = Start-Process -FilePath (Join-Path $program 'LocalAI\LectureCompanion.LocalAI.exe') `
        -ArgumentList '--root', "`"$engineRoot`"", '--port', $port -PassThru -WindowStyle Hidden
    $url = "http://127.0.0.1:$port"
    $deadline = (Get-Date).AddSeconds(45)
    do {
        if ($engine.HasExited) { throw "Local AI engine exited with code $($engine.ExitCode)." }
        try { $health = Invoke-RestMethod "$url/v1/health" -TimeoutSec 2; break } catch { Start-Sleep -Milliseconds 500 }
    } while ((Get-Date) -lt $deadline)
    if ($health.status -ne 'ok') { throw 'The installer did not provide a working local engine.' }

    $protectedKey = [Convert]::FromBase64String((Get-Content -LiteralPath (Join-Path $engineRoot 'engine.key') -Raw).Trim())
    $key = [Text.Encoding]::UTF8.GetString([Security.Cryptography.ProtectedData]::Unprotect(
        $protectedKey, $null, [Security.Cryptography.DataProtectionScope]::CurrentUser))
    $headers = @{ 'X-Engine-Key' = $key }
    $unauthorized = Invoke-WebRequest "$url/v1/models" -SkipHttpErrorCheck
    if ($unauthorized.StatusCode -ne 401) { throw 'A protected engine route accepted an anonymous request.' }
    $model = (Invoke-RestMethod "$url/v1/models" -Headers $headers) |
        Where-Object Id -eq 'qwen2.5-3b-instruct-q4_k_m'
    if ($model.License -ne 'Qwen Research License') { throw 'The installed model catalog has incorrect license metadata.' }
    Invoke-RestMethod "$url/v1/shutdown" -Method Post -Headers $headers | Out-Null
    if (-not $engine.WaitForExit(15000)) { throw 'Local AI engine did not shut down.' }

    $before = (Get-FileHash -LiteralPath $database).Hash
    $repeat = Start-Process -FilePath $setup -ArgumentList $installArguments -PassThru -Wait -WindowStyle Hidden
    if ($repeat.ExitCode -ne 0 -or (Get-FileHash -LiteralPath $database).Hash -ne $before) {
        throw 'Installing over the same version did not preserve the library.'
    }
    $removed = Start-Process -FilePath $uninstaller -ArgumentList '/VERYSILENT','/SUPPRESSMSGBOXES','/NORESTART' `
        -PassThru -Wait -WindowStyle Hidden
    if ($removed.ExitCode -ne 0 -or (Test-Path -LiteralPath (Join-Path $program 'LectureCompanion.App.exe')) -or
        (Get-FileHash -LiteralPath $database).Hash -ne $before) {
        throw 'Uninstall did not remove the binary and preserve the library.'
    }
    'WINDOWS_INSTALLER_SMOKE_OK'
    if ($PreviousInstaller) { "WINDOWS_UPGRADE_PROFILE=$appData" }
}
finally {
    foreach ($process in @($app, $engine)) {
        if ($process -and -not $process.HasExited) { Stop-Process -InputObject $process -ErrorAction SilentlyContinue }
    }
    if ((Test-Path -LiteralPath $uninstallKey) -and (Test-Path -LiteralPath $uninstaller)) {
        Start-Process -FilePath $uninstaller -ArgumentList '/VERYSILENT','/SUPPRESSMSGBOXES','/NORESTART' `
            -Wait -WindowStyle Hidden
    }
    $env:LOCALAPPDATA = $previousLocal
    $env:USERPROFILE = $previousProfile
}
