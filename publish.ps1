# Builds the download: dist\RpgPug\ and dist\RpgPug-win-x64.zip, with everything needed to build CIAs:
# app + CLI (self-contained, so users don't need .NET), tools, licence texts and an empty outputs folder.
# Run from the repo root: powershell -ExecutionPolicy Bypass -File publish.ps1
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$dist = Join-Path $root 'dist'
$out  = Join-Path $dist 'RpgPug'
$zip  = Join-Path $dist 'RpgPug-win-x64.zip'

# Everything in tools\ that the download needs. Only these are packaged, so stray files stay out.
$tools = 'makerom.exe', 'bannertool.exe', 'easyrpg-player.elf', 'vxace3ds.elf', 'ffmpeg.exe', 'ffprobe.exe',
         'ffmpeg-LICENSE.txt', 'easyrpg-rpgcia-savepath.patch', 'README.md'

$missing = @($tools | Where-Object { -not (Test-Path (Join-Path $root "tools\$_")) })
if ($missing) {
    throw "The download must be complete, but tools\ is missing: $($missing -join ', '). See tools\README.md for where to get each one."
}

# tools\vxace3ds.elf is what ships. Say so when the submodule holds a different build, instead of swapping it in unseen.
$shipped = Join-Path $root 'tools\vxace3ds.elf'
$built   = Join-Path $root 'VxAce3DS\runtime\vxace3ds.elf'
if ((Test-Path $built) -and (Get-FileHash $built).Hash -ne (Get-FileHash $shipped).Hash) {
    Write-Warning 'tools\vxace3ds.elf differs from VxAce3DS\runtime\vxace3ds.elf. Packaging the one in tools\; copy the other over it to ship that build.'
}

if (Test-Path $out) { Remove-Item $out -Recurse -Force }
if (Test-Path $zip) { Remove-Item $zip -Force }

foreach ($proj in 'RpgPug.App', 'RpgPug.Cli') {
    dotnet publish (Join-Path $root "src\$proj") -c Release -r win-x64 --self-contained true -o $out -p:DebugType=none
    if ($LASTEXITCODE -ne 0) { throw "dotnet publish $proj failed" }
}

New-Item -ItemType Directory -Force (Join-Path $out 'tools'), (Join-Path $out 'outputs') | Out-Null
foreach ($f in $tools) { Copy-Item (Join-Path $root "tools\$f") (Join-Path $out 'tools') }
Copy-Item (Join-Path $root 'licenses') (Join-Path $out 'licenses') -Recurse
Copy-Item (Join-Path $root 'README.md') $out

Compress-Archive -Path $out -DestinationPath $zip -CompressionLevel Optimal

# Check the zip itself: every packaged file must be in it at its full size.
Add-Type -AssemblyName System.IO.Compression.FileSystem
$archive = [IO.Compression.ZipFile]::OpenRead($zip)
try {
    $sizes = @{}
    foreach ($e in $archive.Entries) { $sizes[$e.FullName.Replace('\', '/')] = $e.Length }
} finally { $archive.Dispose() }
$files = @(Get-ChildItem $out -Recurse -File)
$bad = @($files | Where-Object { $sizes[$_.FullName.Substring($dist.Length + 1).Replace('\', '/')] -ne $_.Length })
foreach ($f in 'RpgPug.exe', 'rpgcia.exe') { if (-not (Test-Path (Join-Path $out $f))) { $bad += $f } }
if ($bad) { throw "The zip is incomplete: $($bad -join ', ')" }

'{0}  ({1} files, {2:N0} MB)' -f $zip, $files.Count, ((Get-Item $zip).Length / 1MB)
