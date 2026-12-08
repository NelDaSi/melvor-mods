#!/bin/bash
# Launch Melvor 2 on Linux with the mod shim preloaded. Steam must be running. Does not modify the game install.
# Game location: MELVOR_GAME_DIR, else the default Steam library, else any library listed in libraryfolders.vdf.
set -euo pipefail
H="${MELVOR_MODS_HOME:-$HOME/melvor-mods-runtime}"
find_game() {
  [ -n "${MELVOR_GAME_DIR:-}" ] && { echo "$MELVOR_GAME_DIR"; return; }
  local lib
  for lib in "$HOME/.local/share/Steam" "$HOME/.steam/steam" $(grep -o '"path"[[:space:]]*"[^"]*"' "$HOME/.local/share/Steam/steamapps/libraryfolders.vdf" 2>/dev/null | sed 's/.*"\(.*\)"/\1/'); do
    [ -d "$lib/steamapps/common/Melvor Idle 2" ] && { echo "$lib/steamapps/common/Melvor Idle 2"; return; }
  done
  echo "Melvor Idle 2 not found: set MELVOR_GAME_DIR" >&2; exit 1
}
GAME="$(find_game)"
export SteamAppId=3218350 SteamGameId=3218350
export MELVOR_MODS_HOME="$H"
export MELVOR_GAME_DATA_DIR="$GAME/data_GamesByMalcs.Melvor2_linuxbsd_x86_64"
export LD_PRELOAD="$H/libmelvormods.so${LD_PRELOAD:+:$LD_PRELOAD}"
rm -f "$H/loaded.txt"
cd "$GAME" && exec ./MelvorIdle2.x86_64 "$@"
