#!/bin/bash
# Installs Melvor Mods for the current user into ~/melvor-mods-runtime and adds a "Melvor Mods" app-menu entry.
# Never modifies the game install.
set -euo pipefail
SRC="$(cd "$(dirname "$0")" && pwd)"
H="${MELVOR_MODS_HOME:-$HOME/melvor-mods-runtime}"
[ -f "$SRC/payload/libmelvormods.so" ] || { echo "payload/ is missing: extract the whole archive first." >&2; exit 1; }
pgrep -f MelvorIdle2.x86_64 >/dev/null 2>&1 && { echo "Close Melvor Idle 2 first, then run this again." >&2; exit 1; }
mkdir -p "$H/mods"
rm -rf "$H/core" "$H/host"
cp -R "$SRC/payload/core" "$SRC/payload/host" "$H/"
cp "$SRC/payload/libmelvormods.so" "$SRC/payload/launch.sh" "$H/"
chmod +x "$H/launch.sh"
for d in "$SRC"/payload/mods/*/; do
  id="$(basename "$d")"; rm -rf "$H/mods/$id"; cp -R "$d" "$H/mods/$id"   # only the mods in this package; other folders stay
done
mkdir -p "$HOME/.local/share/applications"
cat > "$HOME/.local/share/applications/melvor-mods.desktop" <<DESK
[Desktop Entry]
Type=Application
Name=Melvor Mods
Comment=Melvor Idle 2 with mods
Exec=$H/launch.sh
Terminal=false
Categories=Game;
DESK
echo "Installed to $H"
echo "Play: start Steam, then open 'Melvor Mods' from your app menu (or run $H/launch.sh)."
echo "The Steam Play button starts the game WITHOUT mods."
