# Builds the download: dist\RpgCiaBuilder\ (app + CLI + tools + outputs) and dist\RpgCiaBuilder-win-x64.zip.
# Self-contained, so users don't need to install .NET. Run from the repo root: powershell -File publish.ps1
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$dist = Join-Path $root 'dist'
$out  = Join-Path $dist 'RpgCiaBuilder'
$zip  = Join-Path $dist 'RpgCiaBuilder-win-x64.zip'

$required = 'makerom.exe', 'bannertool.exe', 'easyrpg-player.elf', 'vxace3ds.elf', 'ffmpeg.exe', 'ffprobe.exe'
foreach ($f in $required) {
    if (-not (Test-Path (Join-Path $root "tools\$f"))) { throw "tools\$f is missing; the download must be complete." }
}

if (Test-Path $out) { Remove-Item $out -Recurse -Force }
if (Test-Path $zip) { Remove-Item $zip -Force }

foreach ($proj in 'RpgCiaBuilder.App', 'RpgCiaBuilder.Cli') {
    dotnet publish (Join-Path $root "src\$proj") -c Release -r win-x64 --self-contained true -o $out -p:DebugType=none
    if ($LASTEXITCODE -ne 0) { throw "dotnet publish $proj failed" }
}

Copy-Item (Join-Path $root 'tools') (Join-Path $out 'tools') -Recurse
New-Item -ItemType Directory -Force (Join-Path $out 'outputs') | Out-Null
Copy-Item (Join-Path $root 'README.md') $out

Compress-Archive -Path $out -DestinationPath $zip -CompressionLevel Optimal
'{0}  ({1:N0} MB)' -f $zip, ((Get-Item $zip).Length / 1MB)
