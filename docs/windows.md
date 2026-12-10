# Windows

**Working (2026-12-08):** Windows 11 x64, Steam version v0.11.8-alpha.1 (`Melvor2.exe` + `data_GamesByMalcs.Melvor2_windows_x86_64`).
Loader, Task Queue and Phone Remote load, the control channel, screenshots and `deploy.ps1 -Reload` hot reload work.

Only the platform layer is new; everything else (`src/`, `mods/`, `Directory.Build.props`, the macOS shim and the
`.sh` scripts) is shared and unchanged. The runtime home and its layout are the same as on macOS:
`%USERPROFILE%\melvor-mods-runtime\` (`core\`, `host\`, `mods\<id>\`, `data\<id>\`, `control\`, `loader.log`, ...),
or `MELVOR_MODS_HOME`.

| macOS | Windows |
|---|---|
| `native/shim.c` -> `libmelvormods.dylib` | `native/shim_win.c` -> `melvormods.dll` |
| `DYLD_INSERT_LIBRARIES` (in `launch.sh`) | `native/launcher_win.c` -> `MelvorModsLauncher.exe` (starts the game, then `CreateRemoteThread` + `LoadLibraryW`) |
| `scripts/deploy.sh`, `launch.sh`, `ctl.sh`, `tq.sh` | `scripts/deploy.ps1`, `launch.ps1`, `ctl.ps1`, `tq.ps1` (same commands and arguments) |
| `~/Applications/Melvor Mods.app` | Start menu entry **Melvor Mods** (created by `deploy.ps1`) |

## Needs

- The .NET 10 SDK (`dotnet` on PATH, or in `%LOCALAPPDATA%\Microsoft\dotnet`, `%ProgramFiles%\dotnet` or `%USERPROFILE%\.dotnet`).
- A C compiler: Visual Studio or the Build Tools with **Desktop development with C++** (found with `vswhere`), or MinGW `gcc` on PATH.
  Both binaries link the C runtime statically, so players do not need the VC++ redistributable.
- Steam running (the game is started with `SteamAppId`, as on macOS).

## Use

```
powershell -ExecutionPolicy Bypass -File scripts\deploy.ps1           # build everything and install
powershell -ExecutionPolicy Bypass -File scripts\deploy.ps1 -Reload   # same, then hot-reload the mods in the running game
powershell -ExecutionPolicy Bypass -File scripts\launch.ps1           # start the game with mods (or: Start menu > Melvor Mods)
powershell -ExecutionPolicy Bypass -File scripts\ctl.ps1 mods screenshot
powershell -ExecutionPolicy Bypass -File scripts\tq.ps1 state
```

(`-ExecutionPolicy Bypass` is only needed when PowerShell blocks unsigned scripts.)

The Steam Play button still starts the game **without** mods.

## How it works

1. `deploy.ps1` finds the game through Steam (registry `SteamPath` + `libraryfolders.vdf`; override with
   `MELVOR_GAME_DIR`), builds the solution with `-p:GameDataDir=<game>\data_GamesByMalcs.Melvor2_windows_x86_64`
   (so `Directory.Build.props` keeps its macOS default), compiles the two C files into a temp folder, installs
   everything into the runtime home and writes the game folder to `game.txt`.
2. `MelvorModsLauncher.exe` sets `SteamAppId`/`SteamGameId`, `MELVOR_MODS_HOME` and `MELVOR_GAME_DATA_DIR` like
   `launch.sh`, starts `Melvor2.exe` from its own folder with `--rendering-driver d3d12` (what Steam passes; under
   Godot's default Vulkan the picture freezes after the window is minimized and restored), waits until the process has `kernel32.dll` mapped, and
   loads `melvormods.dll` into it. It refuses to start when Steam is not running or the game already runs.
3. `melvormods.dll` does exactly what `shim.c` does: a thread waits for `coreclr.dll`, waits 3 s, gets
   `hostfxr.dll`, gets `load_assembly_and_get_function_pointer` from the active context (`0x80008093` from
   `hostfxr_initialize_for_runtime_config` is expected) and calls `MelvorMods.Core.Bootstrap.NativeEntry`.
   On Windows hostfxr's `char_t` is `wchar_t`, so every path and name is passed as a wide string.

Launcher and shim log to `shim.log` (`[launcher]` / `[shim]` lines).

## Differences from macOS

- **Files in use.** While the game runs, Windows locks `core\`, `host\` and `melvormods.dll`. If the loader
  sources did not change since the game started (`loaded.txt` = the new stamp), `deploy.ps1` leaves them alone and
  only replaces the mods (loaded from bytes, never locked), so `-Reload` works as on macOS. If the loader did
  change, it says to quit the game and deploy again.
- **Building from an IDE.** `Directory.Build.props` points at the macOS game folder. Set the environment variable
  `GameDataDir` to the Windows data folder (MSBuild reads environment variables as properties), or pass
  `-p:GameDataDir=...`.
- **Phone Remote.** The first time the server starts, Windows Firewall may ask whether Melvor2 may accept
  connections: allow it for private networks.
