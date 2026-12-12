#!/bin/bash
# Builds the three release zips (Windows x64, macOS arm64, Linux x64) into dist/ and optionally publishes a GitHub Release.
#   scripts/release.sh v0.1.0              build the zips only
#   scripts/release.sh v0.1.0 --publish    ...and create the GitHub Release (add --prerelease for a test build)
# Run on the Mac: the managed code needs the game's DLLs (compile-time only), which only a machine with the game has.
# The Windows/Linux native pieces come from the "natives" GitHub Actions workflow (run it first: `gh workflow run natives.yml`).
set -euo pipefail
export PATH="$HOME/.dotnet:$PATH"
cd "$(dirname "$0")/.."
VER="${1:?usage: scripts/release.sh vX.Y.Z [--publish] [--prerelease]}"; shift
PUBLISH=0; PRE=""
for a in "$@"; do case "$a" in --publish) PUBLISH=1;; --prerelease) PRE="--prerelease";; *) echo "unknown option $a" >&2; exit 1;; esac; done
D="$PWD/dist"; rm -rf "$D"; mkdir -p "$D/natives" "$D/managed"

echo "== managed build"
if ! out=$(dotnet build -c Release -v q MelvorMods.slnx 2>&1); then echo "$out" | grep -E "error" | sort -u; echo "BUILD FAILED"; exit 1; fi
mkdir -p "$D/managed/core" "$D/managed/host" "$D/managed/mods"
cp src/MelvorMods.Core/bin/Release/net10.0/MelvorMods.Core.dll "$D/managed/core/"
cp src/MelvorMods.Host/bin/Release/net10.0/MelvorMods.{Host,Abstractions}.dll "$D/managed/host/"
for d in mods/*/; do
  o="$d/bin/Release/net10.0"; [ -f "$o/mod.json" ] || continue
  id=$(python3 -c "import json,sys;print(json.load(open(sys.argv[1]))['id'])" "$o/mod.json")
  mkdir -p "$D/managed/mods/$id"; cp "$o"/*.dll "$o/mod.json" "$D/managed/mods/$id/"
done

echo "== natives"
clang -arch arm64 -dynamiclib -O1 -o "$D/natives/libmelvormods.dylib" native/shim.c
codesign -f -s - "$D/natives/libmelvormods.dylib" 2>/dev/null
RUN=$(gh run list --workflow natives.yml --status success --limit 1 --json databaseId,headSha -q '.[0] | "\(.databaseId) \(.headSha)"' || true)
[ -n "$RUN" ] || { echo "no successful 'natives' workflow run: run  gh workflow run natives.yml  and wait for it" >&2; exit 1; }
set -- $RUN; RUN_ID=$1; RUN_SHA=$2
if ! git diff --quiet "$RUN_SHA" HEAD -- native 2>/dev/null; then echo "native/ changed since the last natives run ($RUN_SHA): re-run the workflow" >&2; exit 1; fi
gh run download "$RUN_ID" -D "$D/natives-dl"
cp "$D"/natives-dl/natives-windows/* "$D"/natives-dl/natives-linux/* "$D/natives/"
for f in melvormods.dll MelvorModsLauncher.exe libmelvormods.so libmelvormods.dylib; do [ -f "$D/natives/$f" ] || { echo "missing native $f" >&2; exit 1; }; done

# loader stamp: the same hash deploy.sh uses (loader sources). The in-game updater only swaps mods when the release's stamp equals the installed one.
STAMP=$({ find src native Directory.Build.props -type f \( -name '*.cs' -o -name '*.csproj' -o -name '*.c' -o -name '*.props' \) -not -path '*/obj/*' -not -path '*/bin/*' | sort | xargs shasum -a 256; } | shasum -a 256 | cut -c1-16)
stage() { # stage <dir> : core/ host/ mods/ copied from the managed build, plus core/release.json (what version this is, for the updater)
  mkdir -p "$1"; cp -R "$D/managed/core" "$D/managed/host" "$D/managed/mods" "$1/"
  printf '{"version":"%s","loader":"%s"}\n' "$VER" "$STAMP" > "$1/core/release.json"
}
N="${VER#v}"
# --- Windows
W="$D/MelvorMods-Windows-x64-$VER"; mkdir -p "$W"
stage "$W/payload"; cp "$D/natives/melvormods.dll" "$D/natives/MelvorModsLauncher.exe" "$W/payload/"
cp packaging/windows/{Install.bat,Uninstall.bat,install.ps1,README.txt,LICENSE.txt} THIRD-PARTY-NOTICES.md "$W/"; echo "$VER" > "$W/VERSION.txt"
# --- Linux
L="$D/MelvorMods-Linux-x64-$VER"; mkdir -p "$L"
stage "$L/payload"; cp "$D/natives/libmelvormods.so" "$L/payload/"; cp scripts/launch_linux.sh "$L/payload/launch.sh"; chmod +x "$L/payload/launch.sh"
cp packaging/linux/{install.sh,README.txt,LICENSE.txt} THIRD-PARTY-NOTICES.md "$L/"; echo "$VER" > "$L/VERSION.txt"
# --- macOS
M="$D/MelvorMods-macOS-arm64-$VER"; APP="$M/Melvor Mods.app"; mkdir -p "$APP/Contents/MacOS" "$APP/Contents/Resources"
sed "s/@VERSION@/$N/g" packaging/macos/Info.plist > "$APP/Contents/Info.plist"
cp packaging/macos/MelvorMods.sh "$APP/Contents/MacOS/MelvorMods"; chmod +x "$APP/Contents/MacOS/MelvorMods"
stage "$APP/Contents/Resources/runtime"; cp "$D/natives/libmelvormods.dylib" "$APP/Contents/Resources/runtime/"
cp packaging/macos/{README.txt,LICENSE.txt} THIRD-PARTY-NOTICES.md "$M/"; echo "$VER" > "$M/VERSION.txt"
codesign -f -s - --deep "$APP" 2>/dev/null || echo "(codesign skipped)"

echo "== zips"
OUT="$D/release"; mkdir -p "$OUT"
(cd "$D" && zip -qr "$OUT/$(basename "$W").zip" "$(basename "$W")")
# --no-xattrs / --no-mac-metadata: without them bsdtar stores macOS extended attributes (com.apple.provenance) in the archive and GNU tar on Linux warns about them
(cd "$D" && COPYFILE_DISABLE=1 tar --no-xattrs --no-mac-metadata -czf "$OUT/$(basename "$L").tar.gz" "$(basename "$L")")
ditto -c -k --keepParent "$M" "$OUT/$(basename "$M").zip"
(cd "$OUT" && shasum -a 256 * > SHA256SUMS.txt && cat SHA256SUMS.txt)

if [ "$PUBLISH" = 1 ]; then
  NOTES="Mods for Melvor Idle 2: a loader plus Task Queue, Auto Farm, Auto Eat, Auto Load, Auto Sort, Game Speed and Phone Remote.

**Install:** download the file for your system, then follow the README inside.
- Windows: \`MelvorMods-Windows-x64-$VER.zip\`, extract, double-click Install.bat
- macOS (Apple Silicon): \`MelvorMods-macOS-arm64-$VER.zip\`, drag the app anywhere, right-click > Open the first time
- Linux (x86_64): \`MelvorMods-Linux-x64-$VER.tar.gz\`, extract, run ./install.sh

Needs the Steam version of Melvor Idle 2. Start Steam, then start the game from Melvor Mods (not the Steam Play button).
The builds are not code-signed: Windows SmartScreen and macOS Gatekeeper will warn (the READMEs say how to continue).
A game update can break the loader until it is updated."
  gh release create "$VER" $PRE --title "Melvor Mods $VER" --notes "$NOTES" "$OUT"/*
else
  echo "built in $OUT (add --publish to create the GitHub Release)"
fi
