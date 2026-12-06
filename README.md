# melvor-mods

Mod loader + mods for Melvor Idle 2 (Godot/.NET, no built-in mod support). Single-player only.

- `src/MelvorMods.Abstractions` – `IMod`, `IModContext`, manifest: the API mods compile against.
- `src/MelvorMods.Core` – the loader. `Bootstrap.Initialize()` discovers `mods/*/mod.json`, orders by dependency, loads each mod isolated from failures.
- `mods/TaskQueue` – first module: a task queue with conditions/rules.
- `tools/Patcher` – Cecil patcher that injects a module initializer calling the Core bootstrap into a game DLL copy.
- `docs/` – design notes and findings.

Runtime home: `~/melvor-mods-runtime/` (`mods/`, `data/`, `loader.log`).

Status: loader + placeholder module scaffolded. **Injection into the game is unsolved** (see docs/injection.md).

## Launching
Double-click `~/Applications/Melvor Mods.app` (a tiny wrapper that runs `scripts/launch.sh`; Steam must be running). The Steam Play button starts the game *without* mods.
