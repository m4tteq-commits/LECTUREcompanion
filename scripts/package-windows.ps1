param(
    [Parameter(Mandatory)] [string]$InnoCompiler,
    [ValidatePattern('^\d+\.\d+\.\d+$')] [string]$Version = '0.8.0',
    [string]$OutputDirectory = 'release/phase8'
)

$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$release = [IO.Path]::GetFullPath($OutputDirectory, $repo)
$stage = Join-Path $release ('build-' + [guid]::NewGuid().ToString('N'))
$app = Join-Path $stage 'app'
$engine = Join-Path $stage 'engine'
$compiler = (Resolve-Path -LiteralPath $InnoCompiler).Path

dotnet publish (Join-Path $repo 'windows/src/LectureCompanion.App/LectureCompanion.App.csproj') `
    -c Release -r win-x64 --self-contained true -p:PackageStandaloneApp=true "-p:Version=$Version" -o $app
if ($LASTEXITCODE -ne 0) { throw 'Windows application publish failed.' }
foreach ($resource in 'App.xbf', 'MainWindow.xbf', 'LectureCompanion.App.pri') {
    if (-not (Test-Path -LiteralPath (Join-Path $app $resource))) {
        throw "The Windows publish output is missing $resource."
    }
}

dotnet publish (Join-Path $repo 'windows/src/LectureCompanion.LocalAI/LectureCompanion.LocalAI.csproj') `
    -c Release -r win-x64 --self-contained true "-p:Version=$Version" -o $engine
if ($LASTEXITCODE -ne 0) { throw 'Local AI engine publish failed.' }

& $compiler "/DReleaseVersion=$Version" "/DAppPublishDir=$app" "/DEnginePublishDir=$engine" `
    "/DReleaseDir=$release" (Join-Path $repo 'windows/installer/LectureCompanion.iss')
if ($LASTEXITCODE -ne 0) { throw 'Inno Setup compilation failed.' }
