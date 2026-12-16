#!/bin/bash
# Builds a hardware-test CIA with a freshly built runtime.
#   ./package-test.sh <label> [game folder]
# The label (e.g. fix15b-memraise) becomes the CIA name and line 1 of the 3DS log.
# RPG Maker MV games (a www/index.html, or js/rpg_core.js) get the RpgMV3DS runtime, everything
# else the VxAce3DS runtime.
set -e
label="${1:?usage: package-test.sh <label> [game folder]}"
game="${2:-$HOME/Desktop/misc/Translate/LonaRPG}"
here="$(cd "$(dirname "$0")" && pwd)"
if [ -f "$game/www/index.html" ] || [ -f "$game/js/rpg_core.js" ]; then
    elf="$here/RpgMV3DS/runtime/rpgmv3ds.elf"
else
    elf="$here/VxAce3DS/runtime/vxace3ds.elf"
fi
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
./rpgcia.exe "$game" --target all --no-saves --label "$label" -o "outputs/$label.cia"
mv -f "outputs/$label.cia" "$here/test-cias/"
echo "Runtime $name md5 $want -> test-cias/$label.cia"
