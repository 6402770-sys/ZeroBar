# Origen: ZeroStart/installer/build.ps1
# Publica ZeroBar y arma los dos archivos de la release en dist\:
#   ZeroBar-Setup-<versión>.exe  (instalador, Inno Setup 6)
#   ZeroBar-<versión>-win-x64.zip (portable: exe + DLL nativas)
# más un .sha256 de cada uno. La versión sale de Directory.Build.props.
# Requiere Inno Setup 6 (winget install JRSoftware.InnoSetup).
param([string]$OutputDir = (Join-Path $PSScriptRoot '..\dist'))

$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$version = ([xml](Get-Content (Join-Path $root 'Directory.Build.props'))).Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1
if (-not $version) { throw 'No encontré <Version> en Directory.Build.props.' }

$iscc = @(
    (Get-Command iscc.exe -ErrorAction SilentlyContinue).Source,
    (Join-Path $env:LOCALAPPDATA 'Programs\Inno Setup 6\ISCC.exe'),
    (Join-Path ${env:ProgramFiles(x86)} 'Inno Setup 6\ISCC.exe'),
    (Join-Path $env:ProgramFiles 'Inno Setup 6\ISCC.exe')
) | Where-Object { $_ -and (Test-Path $_) } | Select-Object -First 1
if (-not $iscc) { throw 'Falta Inno Setup 6: winget install JRSoftware.InnoSetup' }

$publish = Join-Path $root 'artifacts\publish'
if (Test-Path $publish) { Remove-Item -Recurse -Force $publish }
dotnet publish (Join-Path $root 'src\ZeroBar.App') -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -o $publish
if ($LASTEXITCODE -ne 0) { throw "dotnet publish falló ($LASTEXITCODE)" }

New-Item -ItemType Directory -Force $OutputDir | Out-Null
$OutputDir = (Resolve-Path $OutputDir).Path

& $iscc /Q "/DAppVersion=$version" "/DPublishDir=$publish" "/DOutputDir=$OutputDir" (Join-Path $PSScriptRoot 'ZeroBar.iss')
if ($LASTEXITCODE -ne 0) { throw "ISCC falló ($LASTEXITCODE)" }

# Portable: el exe con su nombre final, las DLL nativas y la licencia.
$stage = Join-Path $root 'artifacts\portable'
if (Test-Path $stage) { Remove-Item -Recurse -Force $stage }
New-Item -ItemType Directory $stage | Out-Null
Copy-Item (Join-Path $publish 'ZeroBar.App.exe') (Join-Path $stage 'ZeroBar.exe')
Copy-Item (Join-Path $publish '*.dll') $stage
Copy-Item (Join-Path $root 'LICENSE') $stage
$zip = Join-Path $OutputDir "ZeroBar-$version-win-x64.zip"
if (Test-Path $zip) { Remove-Item $zip }
Compress-Archive -Path (Join-Path $stage '*') -DestinationPath $zip -CompressionLevel Optimal

foreach ($f in @((Join-Path $OutputDir "ZeroBar-Setup-$version.exe"), $zip)) {
    $hash = (Get-FileHash $f -Algorithm SHA256).Hash.ToLowerInvariant()
    "$hash  $(Split-Path $f -Leaf)" | Out-File -Encoding ascii "$f.sha256"
    '{0}  {1:N1} MB' -f (Split-Path $f -Leaf), ((Get-Item $f).Length / 1MB)
}
