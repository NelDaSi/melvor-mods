# Linux

The loader runs on the native Linux build of Melvor Idle 2 (tested on Bazzite, Steam, game 0.11.7).

- Only the shim is OS-specific: `native/shim.c` builds to `libmelvormods.so` and is injected with `LD_PRELOAD` (macOS uses the same file as a `.dylib` via `DYLD_INSERT_LIBRARIES`). Core, Host and the mods are portable .NET DLLs.
- `scripts/launch_linux.sh` starts the game with the shim preloaded (finds the game in your Steam libraries, or set `MELVOR_GAME_DIR`). Steam must be running.
- `scripts/deploy_linux.sh` builds (needs the .NET 10 SDK) and installs into `~/melvor-mods-runtime`. Without the SDK, copy `core/ host/ mods/` from a build made elsewhere: it only compiles the shim with gcc.
- `scripts/ctl.sh` works unchanged (reload, screenshot, ...).
- Phone Remote: open TCP port 48731 in your firewall if the phone cannot connect. Using Tailscale on Fedora or another firewalld system, also open it in the Tailscale zone: sudo firewall-cmd --permanent --zone=<zone of tailscale0> --add-port=48731/tcp && sudo firewall-cmd --reload (see the zone with: firewall-cmd --get-active-zones). Also pick the address your phone uses (home Wi-Fi or Tailscale) in the Phone Remote window: the server listens on that address only.
