#!/bin/bash
# Drive the Task Queue mod in the running game (dev/test). Each argument is one command, see mods/TaskQueue/Dev.cs
H="${MELVOR_MODS_HOME:-$HOME/melvor-mods-runtime}"; C="$H/control"; mkdir -p "$C"; rm -f "$C/tq-result.txt"
printf '%s\n' "$@" > "$C/tq.txt.tmp" && mv "$C/tq.txt.tmp" "$C/tq.txt"
for _ in $(seq 1 100); do grep -q '^done' "$C/tq-result.txt" 2>/dev/null && { cat "$C/tq-result.txt"; exit 0; }; sleep 0.2; done
echo "no response" >&2; exit 1
