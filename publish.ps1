# Builds the download: dist\RpgPug\ and dist\RpgPug-win-x64.zip, with everything needed to build CIAs:
# app + CLI (self-contained, so users don't need .NET), tools, licence texts and an empty outputs folder.
# Run from the repo root: powershell -ExecutionPolicy Bypass -File publish.ps1
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$dist = Join-Path $root 'dist'
$out  = Join-Path $dist 'RpgPug'
$zip  = Join-Path $dist 'RpgPug-win-x64.zip'

# Everything in tools\ that the download needs. Only these are packaged, so stray files stay out.
$tools = 'makerom.exe', 'bannertool.exe', 'easyrpg-player.elf', 'vxace3ds.elf', 'rpgmv3ds.elf', 'ffmpeg.exe', 'ffprobe.exe',
         'ffmpeg-LICENSE.txt', 'easyrpg-rpgcia-savepath.patch', 'README.md'

$missing = @($tools | Where-Object { -not (Test-Path (Join-Path $root "tools\$_")) })
if ($missing) {
    throw "The download must be complete, but tools\ is missing: $($missing -join ', '). See tools\README.md for where to get each one."
}

# The runtimes in tools\ are what ships. Say so when a submodule holds a different build, instead of swapping it in unseen.
foreach ($runtime in 'VxAce3DS\runtime\vxace3ds.elf', 'RpgMV3DS\runtime\rpgmv3ds.elf') {
    $name    = Split-Path $runtime -Leaf
    $shipped = Join-Path $root "tools\$name"
    $built   = Join-Path $root $runtime
    if ((Test-Path $built) -and (Get-FileHash $built).Hash -ne (Get-FileHash $shipped).Hash) {
        Write-Warning "tools\$name differs from $runtime. Packaging the one in tools\; copy the other over it to ship that build."
    }
}

# CIAs built with the packaged app are in its outputs folder: move them aside, and back once the zip is made.
$outputs = Join-Path $out 'outputs'
$kept    = Join-Path $dist 'outputs-kept'
if (Test-Path $kept) { throw "$kept is left from a publish that failed. Move its files somewhere safe and delete it, then run this again." }
if ((Test-Path $outputs) -and (Get-ChildItem $outputs -Force)) { Move-Item $outputs $kept }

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

if (Test-Path $kept) { Remove-Item $outputs; Move-Item $kept $outputs }

'{0}  ({1} files, {2:N0} MB)' -f $zip, $files.Count, ((Get-Item $zip).Length / 1MB)
