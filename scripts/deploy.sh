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
# Does the running game need a restart? deployed.stamp = hash of the loader sources (src/, native/, build props) as deployed;
# the Host copies it to loaded.txt when the game starts. Compiled bytes are not used: they vary with how dotnet was invoked.
# Not running -> never. Old host without a matching loaded.txt -> assume yes if the loader changed since the last deploy.
stamp_now() { { find src native Directory.Build.props -type f \( -name '*.cs' -o -name '*.csproj' -o -name '*.c' -o -name '*.props' \) -not -path '*/obj/*' -not -path '*/bin/*' | sort | xargs shasum -a 256; } | shasum -a 256 | cut -c1-16; }
OLD_STAMP=$(cat "$H/deployed.stamp" 2>/dev/null || true)
NEW_STAMP=$(stamp_now)
echo "$NEW_STAMP" > "$H/deployed.stamp"
restart_needed() {
  pgrep -x Melvor2 >/dev/null 2>&1 || return 1
  if [ -f "$H/loaded.txt" ] && [ "$(wc -l < "$H/loaded.txt")" -le 1 ]; then [ "$(cat "$H/loaded.txt")" != "$NEW_STAMP" ]; return; fi
  return 0   # the running Host predates the stamp: it needs one restart to start using it
}
if restart_needed; then echo "NOTE: the running game has an older loader (core/host/shim): restart it to pick up the change."; fi
if [ "${1:-}" = "--reload" ]; then
  if restart_needed; then
    echo "the loader changed: a full game restart is needed; mods NOT reloaded."
  else
    "$(dirname "$0")/ctl.sh" reload || true
  fi
fi
