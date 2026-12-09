#!/bin/bash
# Melvor Mods.app: installs the bundled loader and mods into ~/melvor-mods-runtime, then starts the game with the
# mod shim injected (DYLD_INSERT_LIBRARIES). Steam must be running. Never modifies the game install.
RES="$(cd "$(dirname "$0")/../Resources/runtime" && pwd)"
H="${MELVOR_MODS_HOME:-$HOME/melvor-mods-runtime}"
alert() { osascript -e "display dialog \"$1\" buttons {\"OK\"} default button 1 with icon caution with title \"Melvor Mods\"" >/dev/null 2>&1 || echo "$1" >&2; exit 1; }

pgrep -x Melvor2 >/dev/null 2>&1 && alert "Melvor Idle 2 is already running. Quit it first, then open Melvor Mods again."
pgrep -x steam_osx >/dev/null 2>&1 || alert "Steam is not running. Open Steam first, then open Melvor Mods again."

find_game() {
  [ -n "${MELVOR_GAME_DIR:-}" ] && [ -d "$MELVOR_GAME_DIR/Melvor2.app" ] && { echo "$MELVOR_GAME_DIR"; return; }
  local steam="$HOME/Library/Application Support/Steam" lib
  while IFS= read -r lib; do
    [ -d "$lib/steamapps/common/Melvor Idle 2/Melvor2.app" ] && { echo "$lib/steamapps/common/Melvor Idle 2"; return; }
  done < <({ echo "$steam"; grep -o '"path"[[:space:]]*"[^"]*"' "$steam/steamapps/libraryfolders.vdf" 2>/dev/null | sed 's/.*"\(.*\)"/\1/'; })
  return 1
}
GAME="$(find_game)" || alert "Melvor Idle 2 was not found in your Steam libraries. Install it in Steam first."
APP="$GAME/Melvor2.app/Contents"

# install/update the loader (only the mods bundled here are replaced; other folders in mods/ stay, as do settings and data)
mkdir -p "$H/mods" || alert "Cannot create $H"
# If the in-game updater already installed a newer release than this app carries, keep it instead of copying the older bundled files over it.
ver_of() { sed -n 's/.*"version"[[:space:]]*:[[:space:]]*"v\{0,1\}\([^"]*\)".*/\1/p' "$1" 2>/dev/null | head -1; }
NEWV="$(ver_of "$RES/core/release.json")"; CURV="$(ver_of "$H/core/release.json")"
if [ -n "$NEWV" ] && [ -n "$CURV" ] && [ "$NEWV" != "$CURV" ] && [ "$(printf '%s\n%s\n' "$NEWV" "$CURV" | sort -V | tail -1)" = "$CURV" ]; then
  [ -f "$H/libmelvormods.dylib" ] || cp "$RES/libmelvormods.dylib" "$H/"
else
  rm -rf "$H/core" "$H/host"
  cp -R "$RES/core" "$RES/host" "$H/"
  cp "$RES/libmelvormods.dylib" "$H/"
  for d in "$RES"/mods/*/; do id="$(basename "$d")"; rm -rf "$H/mods/$id"; cp -R "$d" "$H/mods/$id"; done
fi
xattr -cr "$H" 2>/dev/null   # a downloaded app's files carry a quarantine mark that would block the injected library

export SteamAppId=3218350 SteamGameId=3218350
export MELVOR_MODS_HOME="$H"
export MELVOR_GAME_DATA_DIR="$APP/Resources/data_GamesByMalcs.Melvor2_macos_arm64"
export DYLD_INSERT_LIBRARIES="$H/libmelvormods.dylib"
rm -f "$H/loaded.txt"
rm -rf "$HOME/Library/Saved Application State/com.gamesbymalcs.melvoridle2.savedState"   # avoids a blocking "reopen windows?" dialog
cd "$APP/MacOS" && exec ./Melvor2 "$@"
