#!/bin/bash
# Builds a hardware-test CIA with the freshly built VxAce3DS runtime.
#   ./package-test.sh <label> [game folder]
# The label (e.g. fix15b-memraise) becomes the CIA name and line 1 of the 3DS log.
set -e
label="${1:?usage: package-test.sh <label> [game folder]}"
game="${2:-/c/Users/19196/Desktop/misc/Translate/LonaRPG}"
here="$(cd "$(dirname "$0")" && pwd)"
elf="$here/../VxAce3DS/runtime/vxace3ds.elf"
dist="$here/dist/RpgCiaBuilder"

cp "$elf" "$here/tools/vxace3ds.elf"
dotnet publish "$here/src/RpgCiaBuilder.Cli" -c Release -r win-x64 --self-contained true -o "$dist" -p:DebugType=none -v q
mkdir -p "$dist/tools" "$dist/outputs" "$here/test-cias"
cp -r "$here/tools/." "$dist/tools/"     # the CLI reads tools from dist/RpgCiaBuilder/tools, not the dist root

want=$(md5sum < "$elf" | cut -c1-32)
have=$(md5sum < "$dist/tools/vxace3ds.elf" | cut -c1-32)
[ "$want" = "$have" ] || { echo "ERROR: packaged runtime $have != built runtime $want"; exit 1; }

cd "$dist"
./rpgcia.exe "$game" --target all --no-saves --label "$label" -o "outputs/$label.cia"
mv -f "outputs/$label.cia" "$here/test-cias/"
echo "Runtime md5 $want -> test-cias/$label.cia"
