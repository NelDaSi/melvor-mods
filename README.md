# melvor-mods

A mod loader plus mods for Melvor Idle 2 (Godot / .NET, no built-in mod support). Single-player only. macOS arm64.
Nothing is written into the Steam install: a native shim is injected with `DYLD_INSERT_LIBRARIES` at launch.

| Path | What it is |
|---|---|
| `native/shim.c` | The injection shim (starts the .NET loader inside the running game). |
| `src/MelvorMods.Core` | Tiny stub the shim calls. Creates the load context and starts the host. |
| `src/MelvorMods.Host` | The loader proper: mod discovery/reload, F1 Mods menu, hotkeys, frame hook, dev control channel. |
| `src/MelvorMods.Abstractions` | `IMod`, `IModContext`, `IModWindow`, manifest: the API mods compile against. |
| `mods/TaskQueue` | The Task Queue mod (see `docs/task-queue.md`). |
| `mods/PhoneRemote` | Phone Remote: a small web server in the game plus a phone page (status, Task Queue, skills, bank). Pair by scanning a QR code; works on the home Wi-Fi or through Tailscale. Talks to the Task Queue through `IPhoneBridge` (`src/MelvorMods.Abstractions/Services.cs`). |
| `scripts/` | `launch.sh`, `deploy.sh`, `ctl.sh`, `tq.sh`. |
| `tools/` | `Patcher` (unused dead end, kept for reference) and `LoaderSmoke`. |
| `docs/` | `injection.md`, `dev-workflow.md`, `task-queue.md`, `game-api-notes.md`. |

Runtime home: `~/melvor-mods-runtime/` (`core/`, `host/`, `mods/<id>/`, `data/<id>/`, `hotkeys.json`, `loader.log`, `control/`).

## Launching
Double-click `~/Applications/Melvor Mods.app` (a wrapper around `scripts/launch.sh`). Steam must be running.
The Steam Play button starts the game **without** mods. Quit the game normally (never kill it) and wait about 10 s before relaunching, otherwise macOS shows a hidden "reopen windows?" dialog.

## In the game
- **F1** opens the Mods menu: every mod window with its hotkey (click the key to rebind, "Off" to unbind), "Reset all keys", "Reload mods".
- **F7** opens the Task Queue (rebindable). On a Mac keyboard F-keys may need `fn`.

## Building a mod
Add `mods/<Name>/` with a `mod.json` (`id`, `name`, `version`, `assembly`, optional `dependencies`) and a class implementing `IMod`. Compile against `MelvorMods.Abstractions`, `GodotSharp` and `GamesByMalcs.Melvor2` (compile-time only, see `Directory.Build.props`). Register a window with `context.AddWindow(title, toggle, defaultKey)`; do per-frame work in `context.Frame`; remove your scene nodes in `Shutdown()`. See `docs/dev-workflow.md` for the edit-deploy-reload loop.
