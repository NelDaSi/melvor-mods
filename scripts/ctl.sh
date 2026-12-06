#!/bin/bash
# Send commands to the running game's control channel and print the result.
#   ctl.sh reload            reload all mods from ~/melvor-mods-runtime/mods
#   ctl.sh reload task-queue reload one mod
#   ctl.sh screenshot | mods | windows | "toggle task-queue/Task Queue"
# Several commands: ctl.sh "reload" "screenshot"
set -euo pipefail
H="${MELVOR_MODS_HOME:-$HOME/melvor-mods-runtime}"
C="$H/control"; mkdir -p "$C"; rm -f "$C/result.txt"
printf '%s\n' "$@" > "$C/cmd.txt.tmp" && mv "$C/cmd.txt.tmp" "$C/cmd.txt"
for _ in $(seq 1 100); do
  if grep -q '^done ' "$C/result.txt" 2>/dev/null; then cat "$C/result.txt"; exit 0; fi
  sleep 0.2
done
echo "no response from the game in 20s (is it running via Melvor Mods.app, with a host that has the control channel?)" >&2; exit 1
