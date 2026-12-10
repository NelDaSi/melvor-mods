MELVOR MODS - Linux (x86_64, Steam)

Install
  1. Extract the archive.
  2. In the extracted folder run:   ./install.sh

Play
  - Start Steam first.
  - Open "Melvor Mods" from your app menu, or run  ~/melvor-mods-runtime/launch.sh
    The Steam Play button starts the game WITHOUT mods.
  - In the game, use the Mods menu in the top bar.
  - Game not in the default Steam library?  Set MELVOR_GAME_DIR to the folder that holds MelvorIdle2.x86_64.
  - Phone Remote: open TCP port 48731 in your firewall if the phone cannot connect. Using Tailscale on Fedora or another firewalld system, also open it in the Tailscale zone: sudo firewall-cmd --permanent --zone=<zone of tailscale0> --add-port=48731/tcp && sudo firewall-cmd --reload (see the zone with: firewall-cmd --get-active-zones).

Updating: extract the newer archive and run ./install.sh again (settings and saved data are kept).
Uninstall: delete ~/melvor-mods-runtime and ~/.local/share/applications/melvor-mods.desktop.

If something goes wrong, send ~/melvor-mods-runtime/loader.log and shim.log.
