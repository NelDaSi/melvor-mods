#!/bin/bash
# Build everything and install into the runtime home (~/melvor-mods-runtime). Never touches the Steam install.
set -euo pipefail
export PATH="$HOME/.dotnet:$PATH"
cd "$(dirname "$0")/.."
H="${MELVOR_MODS_HOME:-$HOME/melvor-mods-runtime}"
if ! out=$(dotnet build -c Release -v q MelvorMods.slnx 2>&1); then echo "$out" | grep -E "error" | sort -u; echo "BUILD FAILED"; exit 1; fi
HOST_BEFORE=$(cat "$H"/host/*.dll "$H"/core/*.dll 2>/dev/null | shasum | cut -c1-12)
rm -rf "$H/core" "$H/host"
mkdir -p "$H/core" "$H/host"
cp src/MelvorMods.Core/bin/Release/net10.0/MelvorMods.Core.dll "$H/core/"
cp src/MelvorMods.Host/bin/Release/net10.0/MelvorMods.{Host,Abstractions}.dll "$H/host/"
# every mods/<Dir> project: install its output into $H/mods/<id>/ (id from mod.json)
for d in mods/*/; do
  out="$d/bin/Release/net10.0"
  [ -f "$out/mod.json" ] || continue
  id=$(python3 -c "import json,sys;print(json.load(open(sys.argv[1]))['id'])" "$out/mod.json")
  rm -rf "$H/mods/$id"; mkdir -p "$H/mods/$id"
  cp "$out"/*.dll "$out/mod.json" "$H/mods/$id/"
done
HOST_AFTER=$(cat "$H"/host/*.dll "$H"/core/*.dll | shasum | cut -c1-12)
clang -arch arm64 -dynamiclib -O1 -o "$H/libmelvormods.dylib" native/shim.c
codesign -f -s - "$H/libmelvormods.dylib" 2>/dev/null
echo "deployed to $H"
# Does the running game need a restart? Compare what it loaded (loaded.txt, written by the Host at startup)
# with what is on disk now. Not running -> never. Old host without loaded.txt -> fall back to the last-deploy hash.
restart_needed() {
  pgrep -x Melvor2 >/dev/null 2>&1 || return 1
  if [ -f "$H/loaded.txt" ]; then
    while read -r sum file; do
      [ -f "$H/$file" ] && [ "$(shasum -a 256 "$H/$file" | cut -d' ' -f1)" = "$sum" ] || return 0
    done < "$H/loaded.txt"
    return 1
  fi
  [ "$HOST_BEFORE" != "$HOST_AFTER" ]
}
if restart_needed; then echo "NOTE: the running game has an older loader (core/host/shim): restart it to pick up the change."; fi
if [ "${1:-}" = "--reload" ]; then
  if restart_needed; then
    echo "the loader changed: a full game restart is needed; mods NOT reloaded."
  else
    "$(dirname "$0")/ctl.sh" reload || true
  fi
fi
