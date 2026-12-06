#!/bin/bash
# Build everything and install into the runtime home (~/melvor-mods-runtime). Never touches the Steam install.
set -euo pipefail
export PATH="$HOME/.dotnet:$PATH"
cd "$(dirname "$0")/.."
H="${MELVOR_MODS_HOME:-$HOME/melvor-mods-runtime}"
dotnet build -c Release -v q MelvorMods.slnx 2>&1 | grep -E "error|Build succeeded" || true
mkdir -p "$H/core" "$H/mods/task-queue"
cp src/MelvorMods.Core/bin/Release/net10.0/MelvorMods.{Core,Abstractions}.dll "$H/core/"
cp mods/TaskQueue/bin/Release/net10.0/{TaskQueue.dll,mod.json} "$H/mods/task-queue/"
clang -arch arm64 -dynamiclib -O1 -o "$H/libmelvormods.dylib" native/shim.c
codesign -f -s - "$H/libmelvormods.dylib"
echo "deployed to $H"
