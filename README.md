# melvor-mods

A mod loader and a set of mods for **Melvor Idle 2** (the Godot / .NET version, which has no built-in mod support).
Single-player only. Developed on macOS arm64 with the Steam version (v0.11.8-alpha.1).

Nothing is written into the Steam install and no game files are modified or redistributed: a small native shim is
injected into the game process at launch (`DYLD_INSERT_LIBRARIES`), starts a .NET loader inside it, and the loader
loads mods from a separate folder.

## What is in here

| Part | What it does |
|---|---|
| **Mod loader** (`native/`, `src/`) | Injects into the running game, finds mods, loads each in its own collectible load context so it can be **reloaded while the game runs**, and gives mods a game-styled window API, hotkeys, a top-bar button and a per-frame hook. |
| **Task Queue** (`mods/TaskQueue`) | Queue up what your character should do, step by step, and let it run on its own. See below and `docs/task-queue.md`. |
| **Phone Remote** (`mods/PhoneRemote`) | A small web server inside the game plus a phone page: watch and control the game from your phone's browser. See below. |
| **Auto Farm** (`mods/AutoFarm`) | Harvests, waters, composts and replants your farming plots, with a seed rule per plot (highest sell value, least in bank, ...). F8. See `docs/auto-farm.md`. |
| `scripts/` | `launch.sh`, `deploy.sh`, `ctl.sh`, `tq.sh` (launch, build and install, talk to the running game, drive the queue from a terminal). |
| `tools/` | `LoaderSmoke` (loader smoke test) and `Patcher` (an unused dead end, kept for reference). |
| `docs/` | `injection.md`, `dev-workflow.md`, `task-queue.md`, `game-api-notes.md`. |

## How it works

1. `scripts/launch.sh` starts the game with `libmelvormods.dylib` injected.
2. The shim (`native/shim.c`) starts the .NET runtime hosting `MelvorMods.Core`, which creates the load context and starts the host.
3. The host (`src/MelvorMods.Host`) scans `~/melvor-mods-runtime/mods/<id>/mod.json`, orders mods by their dependencies and loads each one. An unloaded mod has its windows and scene nodes removed, so mods can be rebuilt and **hot-reloaded without restarting the game**.
4. Mods compile against `MelvorMods.Abstractions` (the API), `GodotSharp` and the game's own assembly (compile-time only).
5. Mods can offer services to each other through `ModServices` (`src/MelvorMods.Abstractions/Services.cs`). That is how Phone Remote talks to the Task Queue without referencing it.

Runtime home: `~/melvor-mods-runtime/` (`core/`, `host/`, `mods/<id>/`, `data/<id>/`, `hotkeys.json`, `disabled.json`, `loader.log`, `control/`).

## Task Queue

Add steps (a skill, a target, and a rule for when the step is done) and press Start. The queue works through them and
carries on after a restart. Highlights:

- **Every skill**, including combat and dungeons, astrology, and instant steps (sell items, equip gear, switch loadout).
- **Rules per step:** gain N of an item, own N, until a level, for N minutes, kill N, once, or forever. A step can have several goals.
- **Keep-stocked groups:** "keep 500 logs in the bank" style groups that top themselves up whenever you drop below the amount.
- **Safety rules:** pause or skip a step when HP or food runs low, the bank or bag is full, or gold, prayer points, ammo or runes run out. Combat pauses at once if the character dies.
- **Plan an item:** pick an item and it adds the steps needed to make it.
- **Also:** keep-stocked groups, safety rules, saved queues and share codes, per-monster loadouts, drag to reorder, copy and paste, undo, "run from here".

Open it with **F7** (rebindable) or the **Task Queue** button in the top bar (or Mods > Task Queue). Everything is described in `docs/task-queue.md`.

## Phone Remote

Play and manage the game from your phone's browser while the game keeps running on the computer.

- Open the **Phone** window in the game, pick a network address, press **Start**, and scan the QR code with your phone's camera.
- **Pairing:** the QR contains a one-time code (valid 10 minutes). The phone gets its own token; the computer stores only a hash. Five wrong codes lock pairing for a minute. "Sign out all phones" revokes every phone.
- **Controls can be switched off** ("Allow phone controls"): the phone then only watches.
- **Anywhere:** install [Tailscale](https://tailscale.com) on the computer and the phone, pick the Tailscale address in the network list, and it works away from home. The server only listens on the address you chose.
- **Auto-start** turns the server on when the game starts. Paired phones stay paired.

| Tab | Contents |
|---|---|
| **Now** | What is running with a live progress bar; in a fight, your HP, the enemy's HP, food, **Eat once** and **Stop**; warnings; the queue summary; gold and bank slots; a Farming "ready to harvest" banner. |
| **Skills** | Every skill with level and XP bar; tap one for its targets with **Play** or add to the queue; search across skills, items and monsters; **Farming** (harvest, water, plant). |
| **Combat** | **Fight** (areas and monsters, "Can fight / All"), **Gear** (loadouts and what you wear) and **Buffs** (prayers and spells). |
| **Bank** | Gold, bank space, search, and **Sell** (asks first). |
| **More** | The Task Queue (steps, groups, start/pause, add a step) and the safety rules. |

Icons are read from the game's own art at runtime; none are bundled.

## Launching

Double-click `~/Applications/Melvor Mods.app` (a wrapper around `scripts/launch.sh`). Steam must be running.
The Steam Play button starts the game **without** mods. Quit the game normally (never kill it) and wait about 10 s before relaunching, otherwise macOS shows a hidden "reopen windows?" dialog.

## In the game

- The **Mods** button in the game's top bar lists every mod window (click one to open it) and has "Mod settings…". A window can also be **pinned** (a **Pin** button in the Mods window) to give it its own top-bar button next to Mods; a mod can pin its windows by default with `"pinTopBar": true` in `mod.json` (the Task Queue does). On the character-selection page a floating **Mods** button sits next to Logout.
- **F1** (or "Mod settings…") opens the **Mods** window: every installed mod with an **On/Off** switch (remembered in `disabled.json`), then every mod window with its hotkey (click the key to rebind, "Off" to unbind) and its **Pin** switch, "Reset all keys" and "Reload mods".
- **F7** opens the Task Queue, **F8** Auto Farm. On a Mac keyboard F-keys may need `fn`.

## Building

Needs the .NET 10 SDK and a Melvor Idle 2 install (the game's assemblies are used only as compile-time references; see `Directory.Build.props`).

```
scripts/deploy.sh            # build everything and install into ~/melvor-mods-runtime
scripts/deploy.sh --reload   # same, then hot-reload the mods in the running game
scripts/launch.sh            # start the game with the loader
```

Changes to `src/`, `native/` or the Abstractions need a game restart; mod-only changes hot-reload. See `docs/dev-workflow.md`.

## Writing a mod

Add `mods/<Name>/` with a `mod.json` (`id`, `name`, `version`, `assembly`, optional `dependencies`) and a class implementing `IMod`. Register a window with `context.AddWindow(title, toggle, defaultKey)`, do per-frame work in `context.Frame`, and remove your scene nodes in `Shutdown()`. Mods that ship NuGet packages need `<CopyLocalLockFileAssemblies>true</CopyLocalLockFileAssemblies>`.

## Porting to another platform

Only a few parts are platform-specific: the injection shim (`native/shim.c`, which uses `DYLD_INSERT_LIBRARIES`), the launch and deploy scripts, and the architecture folder name in `Directory.Build.props` and `scripts/launch.sh`. The loader, Task Queue and Phone Remote are plain .NET. On Linux the equivalent of the shim would be an `LD_PRELOAD` library. See `docs/injection.md`.

**Windows** is supported: `native/shim_win.c` + `native/launcher_win.c` and `scripts/*.ps1`, next to the macOS files (which are unchanged). See `docs/windows.md`.

## Notes

A personal project, not affiliated with the game's makers. Mods are for single-player use only.

## Releases

Prebuilt downloads for Windows, macOS and Linux (no tools needed): see [docs/releasing.md](docs/releasing.md).
