#!/bin/bash
# Build everything and install into the runtime home (~/melvor-mods-runtime). Never touches the Steam install.
set -euo pipefail
export PATH="$HOME/.dotnet:$PATH"
cd "$(dirname "$0")/.."
H="${MELVOR_MODS_HOME:-$HOME/melvor-mods-runtime}"
dotnet build -c Release -v q MelvorMods.slnx 2>&1 | tee /dev/stderr | grep -q "error" && { echo "BUILD FAILED"; exit 1; } || true
rm -rf "$H/core" "$H/host" "$H/mods/compat"; mkdir -p "$H/core" "$H/host" "$H/mods/task-queue" "$H/mods/compat"
cp src/MelvorMods.Core/bin/Release/net10.0/MelvorMods.Core.dll "$H/core/"
cp src/MelvorMods.Host/bin/Release/net10.0/MelvorMods.{Host,Abstractions}.dll "$H/host/"
cp mods/TaskQueue/bin/Release/net10.0/{TaskQueue.dll,mod.json} "$H/mods/task-queue/"
clang -arch arm64 -dynamiclib -O1 -o "$H/libmelvormods.dylib" native/shim.c
codesign -f -s - "$H/libmelvormods.dylib"
cp mods/MelvorModLoaderCompat/bin/Release/net10.0/{MelvorModLoader.dll,mod.json} "$H/mods/compat/"
mkdir -p "$H/compat-mods"
echo "deployed to $H"
