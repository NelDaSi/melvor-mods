#!/bin/bash
# Linux twin of deploy.sh: build (needs the .NET 10 SDK) and install into ~/melvor-mods-runtime, then compile the shim with gcc.
# No SDK on this machine? Build on another OS and copy core/ host/ mods/ over: the managed DLLs are portable.
set -euo pipefail
export PATH="$HOME/.dotnet:$PATH"
cd "$(dirname "$0")/.."
H="${MELVOR_MODS_HOME:-$HOME/melvor-mods-runtime}"
if command -v dotnet >/dev/null; then
  if ! out=$(dotnet build -c Release -v q MelvorMods.slnx 2>&1); then echo "$out" | grep -E "error" | sort -u; echo "BUILD FAILED"; exit 1; fi
  rm -rf "$H/core" "$H/host"; mkdir -p "$H/core" "$H/host"
  cp src/MelvorMods.Core/bin/Release/net10.0/MelvorMods.Core.dll "$H/core/"
  cp src/MelvorMods.Host/bin/Release/net10.0/MelvorMods.{Host,Abstractions}.dll "$H/host/"
  for d in mods/*/; do
    out="$d/bin/Release/net10.0"; [ -f "$out/mod.json" ] || continue
    id=$(python3 -c "import json,sys;print(json.load(open(sys.argv[1]))['id'])" "$out/mod.json")
    rm -rf "$H/mods/$id"; mkdir -p "$H/mods/$id"; cp "$out"/*.dll "$out/mod.json" "$H/mods/$id/"
  done
else
  echo "dotnet not found: skipping the managed build (copy core/ host/ mods/ into $H yourself)"
fi
gcc -shared -fPIC -O1 -o "$H/libmelvormods.so" native/shim.c -ldl -lpthread
echo "deployed to $H"
if pgrep -x MelvorIdle2.x86 >/dev/null 2>&1 || pgrep -f MelvorIdle2.x86_64 >/dev/null 2>&1; then
  [ "${1:-}" = "--reload" ] && "$(dirname "$0")/ctl.sh" reload || echo "NOTE: a running game keeps the old loader/shim until restarted (mod-only changes: --reload)."
fi
