#!/bin/bash
# Launch Melvor with the mod shim injected. Steam must be running. Does not modify the game install.
set -euo pipefail
H="${MELVOR_MODS_HOME:-$HOME/melvor-mods-runtime}"
APP="$HOME/Library/Application Support/Steam/steamapps/common/Melvor Idle 2/Melvor2.app/Contents"
export SteamAppId=3218350 SteamGameId=3218350
export MELVOR_MODS_HOME="$H"
export MELVOR_GAME_DATA_DIR="$APP/Resources/data_GamesByMalcs.Melvor2_macos_arm64"
export DYLD_INSERT_LIBRARIES="$H/libmelvormods.dylib"
# a killed/crashed run makes macOS show a blocking "reopen windows?" dialog: drop the saved state
rm -f "$H/loaded.txt"
rm -rf "$HOME/Library/Saved Application State/com.gamesbymalcs.melvoridle2.savedState"
cd "$APP/MacOS" && exec ./Melvor2 "$@"
