#!/bin/bash
# Builds a hardware-test CIA with a freshly built runtime.
#   ./package-test.sh [--include-saves] <project>_<game>_<testname>_<revision> [game folder]
#   e.g. ./package-test.sh vxace3ds_pnc_bluetitle_1
# project: vxace3ds or rpgmv3ds. game: one of the names below (or any name, with the game folder given).
# --include-saves: put the game's PC saves in the CIA. Don't share such a CIA.
# testname: what is being tested, in lower-case letters, digits and dashes. revision: 1, 2, 3... for each
# new build of the same test; a label is never used twice.
# The label is the CIA's name, line 1 of the 3DS log and the log's folder (sd:/rpgcia/logs/<label>/).
# test-cias/ keeps only the latest test of each game: the older ones are deleted once this one is built.
set -e
here="$(cd "$(dirname "$0")" && pwd)"
saves=()
if [ "$1" = "--include-saves" ]; then saves=(--include-saves); shift; fi
label="$1"
if ! [[ "$label" =~ ^(vxace3ds|rpgmv3ds)_([a-z0-9]+)_([a-z0-9-]+)_([1-9][0-9]*)$ ]]; then
    echo "usage: package-test.sh [--include-saves] <project>_<game>_<testname>_<revision> [game folder]"
    echo "  e.g. vxace3ds_pnc_bluetitle_1 (project: vxace3ds or rpgmv3ds; lower case)"
    exit 1
fi
project="${BASH_REMATCH[1]}"; gamename="${BASH_REMATCH[2]}"

# Windows-style paths: Git Bash doesn't convert one with brackets in it for the CLI.
home="$(cygpath -m "$HOME")/Desktop/misc/Translate"
game="$2"
if [ -z "$game" ]; then
    case "$gamename" in
        lona)       game="$home/LonaRPG" ;;
        pnc)        game="$home/New folder/Rpgmaker games/[Kimochi] PnC v1.05 - Copy" ;;
        fearhunger) game="$home/New folder/Rpgmaker games/Fear.and.Hunger.v1.4.1" ;;
        *) echo "Unknown game \"$gamename\": give its folder as the second argument"; exit 1 ;;
    esac
fi
[ -d "$game" ] || { echo "No such folder: $game"; exit 1; }

# RPG Maker MV games (a www/index.html, or js/rpg_core.js) get the RpgMV3DS runtime, everything else VxAce3DS.
if [ -f "$game/www/index.html" ] || [ -f "$game/js/rpg_core.js" ]; then
    needs=rpgmv3ds; elf="$here/RpgMV3DS/runtime/rpgmv3ds.elf"
else
    needs=vxace3ds; elf="$here/VxAce3DS/runtime/vxace3ds.elf"
fi
[ "$project" = "$needs" ] || { echo "$game needs $needs, not $project"; exit 1; }

if [ -f "$here/test-cias/$label.cia" ] || grep -qF "| $label |" "$here/VxAce3DS/TEST_RESULTS.md" "$here/RpgMV3DS/TEST_RESULTS.md"; then
    echo "$label was already used: raise the revision"; exit 1
fi

# The bottom screen (Controls, Screen, Screenshot, loading bar) and the memory allocator must be the same in
# both runtimes.
differ=""
for f in source/{controls,ctlpanel,loadscreen,bootpug,screenshot,heap,pagealloc}.{c,h} data/padart.bin; do
    cmp -s <(tr -d '\r' < "$here/VxAce3DS/runtime/$f") <(tr -d '\r' < "$here/RpgMV3DS/runtime/$f") || differ="$differ $f"
done
[ -z "$differ" ] || { echo "These files must be the same in VxAce3DS/runtime and RpgMV3DS/runtime, but differ:$differ"; exit 1; }

name="$(basename "$elf")"
dist="$here/dist/RpgPug"

cp "$elf" "$here/tools/$name"
dotnet publish "$here/src/RpgPug.Cli" -c Release -r win-x64 --self-contained true -o "$dist" -p:DebugType=none -v q
mkdir -p "$dist/tools" "$dist/outputs" "$here/test-cias"
cp -r "$here/tools/." "$dist/tools/"     # the CLI reads tools from dist/RpgPug/tools, not the dist root

want=$(md5sum < "$elf" | cut -c1-32)
have=$(md5sum < "$dist/tools/$name" | cut -c1-32)
[ "$want" = "$have" ] || { echo "ERROR: packaged runtime $have != built runtime $want"; exit 1; }

cd "$dist"
./rpgcia.exe "$game" --target all --no-saves "${saves[@]}" --label "$label" -o "outputs/$label.cia"
mv -f "outputs/$label.cia" "$here/test-cias/"
for old in "$here/test-cias/${project}_${gamename}_"*.cia; do
    [ "$old" = "$here/test-cias/$label.cia" ] || { rm -f "$old"; echo "Deleted the older test $(basename "$old")"; }
done
echo "Runtime $name md5 $want -> test-cias/$label.cia"
