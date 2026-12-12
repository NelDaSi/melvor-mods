# Melvor Mods

**A mod loader and a set of mods for Melvor Idle 2** (the Godot / .NET version, which has no built-in mod support).
Queue up what your character should do, let your farm run itself, and check on the game from your phone.

Single-player only · Windows, macOS (Apple Silicon) and Linux · Steam version · game v0.11.8-alpha.1

<p align="center">
  <img src="docs/images/task-queue.png" alt="The Task Queue window inside the game" width="820">
</p>

Nothing is written into the Steam install and no game files are modified or redistributed. A small native library is
loaded into the game when it starts, it starts a .NET loader inside the game, and the loader runs mods from a separate folder.

---

## Contents

- [What you get](#what-you-get)
- [Install](#install) (Windows, macOS, Linux)
- [Playing with mods](#playing-with-mods)
- [The mods](#the-mods)
- [The Mods window](#the-mods-window)
- [How it works](#how-it-works)
- [Building from source](#building-from-source)
- [Writing a mod](#writing-a-mod)
- [Repository layout and docs](#repository-layout-and-docs)
- [Limits and notes](#limits-and-notes)

## What you get

| | |
|---|---|
| **Task Queue** | A to-do list for your character: "chop 500 logs, then fish until level 60, then fight until 100 kills". Carries on after a restart, with safety rules and saved queues. |
| **Auto Farm** | Harvests, waters, composts and replants your farm plots, with a seed rule per plot. |
| **Auto Eat** | Eats your food when health drops below a limit you set: in combat, when thieving goes wrong, or during any other skill that hurts. Never wastes a bite unless health is critical. |
| **Auto Load** | Opens your last character on start-up and dismisses the "Welcome Back" popup after a countdown. |
| **Auto Sort** | Sorts the bank into a tab for each kind of item (Weapons, Food, Farming, Raw Material, ...) and files new items into the right tab. |
| **Game Speed** | Runs the game at 1x, 4x or 16x speed from a small window. |
| **Phone Remote** | A web page served by the game: watch and control it from your phone's browser, at home or away. |
| **Mods window** | Every mod in one place: on/off switch, settings, hotkeys, reload without restarting, and a log. |
| **Hot reload** | Rebuild a mod and reload it while the game runs. |

## Install

Download the file for your system from the **Releases** page, then follow the README inside it.

| System | Download | Install |
|---|---|---|
| **Windows** (x64) | `MelvorMods-Windows-x64-<version>.zip` | Extract, double-click **Install.bat**. If Windows warns "protected your PC": *More info → Run anyway*. |
| **macOS** (Apple Silicon) | `MelvorMods-macOS-arm64-<version>.zip` | Drag **Melvor Mods.app** anywhere. The first time, right-click it → *Open*. If macOS still refuses, run `xattr -cr "/path/to/Melvor Mods.app"`. |
| **Linux** (x86_64) | `MelvorMods-Linux-x64-<version>.tar.gz` | Extract, run `./install.sh`. |

Needs the **Steam version** of Melvor Idle 2 and Steam running. No other software is needed: the packages contain everything.
The builds are not code-signed (that needs paid certificates), so Windows and macOS show a warning once. Your antivirus may also
dislike the loader because it works by loading itself into another program; the full source is in this repository.

Updating: install the newer package over the old one. Your settings and saved data are kept.
Uninstalling: Windows has **Uninstall.bat**; on macOS and Linux delete the app and `~/melvor-mods-runtime`. The game is never modified.

## Playing with mods

**Start the game from Melvor Mods, not from the Steam Play button.** The Play button starts the game without mods.

| System | Start with |
|---|---|
| Windows | the **Melvor Mods** shortcut on the Desktop / Start menu |
| macOS | **Melvor Mods.app** |
| Linux | **Melvor Mods** in the app menu, or `~/melvor-mods-runtime/launch.sh` |

In the game:

- The **Mods** button in the Esc menu (and on the character-selection page) opens the Mods window, which lists every mod window. **F1** opens it too.
- **F7** Task Queue · **F8** Auto Farm · **F9** Game Speed · **F10** Auto Sort · **F4** Auto Eat · **F6** Phone Remote. Every key can be changed in the Mods window. (On a Mac keyboard the F-keys may need `fn`.)
- On macOS, quit the game normally (not by killing it) and wait about 10 seconds before relaunching, otherwise macOS shows a hidden "reopen windows?" dialog.

## The mods

### Task Queue

Add steps (a skill, a target, and a rule for when the step is done) and press **Start**. The queue works through them and carries on after a restart.

- **Every skill**, including combat and dungeons, astrology, and instant steps (sell items, equip gear, switch loadout).
- **Rules per step:** gain N of an item, own N, until a level, for N minutes, kill N, once, or forever. A step can have several goals.
- **Keep-stocked groups:** "keep 500 logs in the bank" style groups that top themselves up whenever you drop below the amount.
- **Safety rules:** pause or skip a step when HP or food runs low, the bank or bag is full, or gold, prayer points, ammo or runes run out. Combat pauses at once if the character dies.
- **Plan an item:** pick an item and it adds the steps needed to make it.
- **Also:** saved queues and share codes, per-monster loadouts, drag to reorder, copy and paste, undo, "run from here".

The window has no tabs: the steps stay on the left, and the right pane has four folding sections (add or edit a step, safety rules, what happens when the queue ends, saved queues). **Compact** puts each step on one line, which suits long queues.

<p align="center">
  <img src="docs/images/task-queue-compact.png" alt="The Task Queue in Compact view with the Safety rules section open" width="720">
</p>

Details: [docs/task-queue.md](docs/task-queue.md).

### Auto Eat

Eats for you when your health is low, whatever you are doing: fighting, thieving or any other skill that can hurt you. Off until you
switch it on. The **F4** window shows what it is doing and holds your **favorite food**; the rest is in the Mods window:

- **Eat below:** a health limit for each activity (fighting, thieving, other skills, doing nothing).
- **Which food:** your favorite first, the strongest, the strongest that does not overheal, the most or the least plentiful. When the
  favorite runs out it can fall back to other food. Below the **critical health** the strongest food is always used.
- **How much:** one piece, several pieces until health reaches a target, or as many as fit to fill the bar.
- **Don't waste food:** waits until a whole piece fits in the health you are missing, unless health is critical.

It puts the game's selected food back after eating, so the Task Queue's food guard keeps counting the food you chose.

### Auto Farm

<img src="docs/images/auto-farm.png" alt="The Auto Farm window" width="420" align="right">

Harvests, waters, composts and replants your allotments, herb patches and trees, with a seed rule per plot (highest sell value,
least in the bank, a fixed seed, ...). It can also buy new plots. What it automates (harvest, replant, water, compost, buy plots)
and the default seed rule are switches in the Mods window; the window shows each plot and what it just did.

Details: [docs/auto-farm.md](docs/auto-farm.md).

<br clear="right">

### Auto Load

Opens your last character automatically when the game starts (hold **Shift** to skip it), and presses the "Welcome Back" offline-progress
popup for you after a countdown (10 seconds by default, a setting in the Mods window; Shift cancels it).

### Auto Sort

Keeps the bank in category tabs. Press **Tidy now** in its window (**F10**) and the whole bank is sorted into one tab per kind of item, each
with an icon, in a fixed order after the Backpack. Tabs left empty are removed, so you start fresh. Turn on **Auto-file new items** in the Mods
window and anything that lands in the Backpack afterwards is filed into its tab by itself (tabs you made yourself are left alone then).

| Tab | What goes in it |
|---|---|
| Weapons, Ammo, Armour | Things you equip: weapons, arrows and bolts, and everything else you wear |
| Tools | Toolbelt items: skill gloves and boots, belts, keys |
| Food | Food, raw fish and meat, cooking goods |
| Farming | Seeds, compost, crops |
| Herblore | Herbs and potions |
| Runes, Bones | Runes and rune essence; things you bury |
| Containers | Nests, chests, boxes and other things you open |
| Traps & Bait | Hunting traps and fishing bait |
| Raw Material | Logs, ores, stone and other gathered materials |
| Crafting | Bars, shafts, bowstrings and other craft ingredients |
| Loot | Monster drops and trophies |

Each category can be switched off in the Mods window, and a tab you already have with a matching name ("Seeds", "Raw Material", "Food"...) is reused.
The mod uses the game's own bank tabs, so the tabs stay in your save even if the mod is switched off. Items that fit no category stay in the Backpack.

### Game Speed

A small window (**F9**, or the Game Speed button in the top bar) with **1x**, **4x** and **16x** buttons. Everything speeds up together: actions,
timers, combat, growing crops, so a long queue finishes sooner.

- The game counts its own physics ticks and ignores Godot's time scale, so the mod runs more physics ticks per second instead (240 at 4x, 960 at 16x).
- Enemies hit as often as everything else speeds up, so keep an eye on your health and food at 16x.
- The game starts at normal speed every time, unless "Keep speed after a restart" is on in the Mods window. Unloading the mod puts it back to 1x.

### Phone Remote

Play and manage the game from your phone's browser while the game keeps running on the computer.

- Open the **Phone** window in the game, pick a network address, press **Start**, and scan the QR code with your phone's camera.
- **Pairing:** the QR contains a one-time code (valid 10 minutes). The phone gets its own token; the computer stores only a hash. Five wrong codes lock pairing for a minute. "Sign out all phones" revokes every phone.
- **Controls can be switched off** ("Allow phone controls", in the Mods window): the phone then only watches.
- **Anywhere:** install [Tailscale](https://tailscale.com) on the computer and the phone, pick the Tailscale address in the network list, and it works away from home. The server only listens on the address you chose.
- **Auto-start** turns the server on when the game starts. Paired phones stay paired.
- **Live:** the computer pushes changes to the phone as they happen (about once a second while something runs, nothing while idle), instead of the phone asking over and over. If the connection drops (phone asleep, Wi-Fi change) the page shows *Reconnecting to your computer…* and picks up again by itself; browsers that cannot stream fall back to asking every 1.5 s.
- **Like an app:** use the browser's *Add to Home Screen* and it opens full screen with its own icon. Buttons answer at once (no tap delay). The ☰ menu at the top left opens every page; on a tablet or a phone held sideways it stays open as a sidebar. Over HTTPS the app shell is also kept on the phone, so it opens instantly even when the computer is off.
- **Your game on the phone:** besides the Task Queue, Skills, Combat and Bank pages, the menu has
  - **Shop:** browse by category, see what you can afford, buy with a confirmation.
  - **Gear:** on Combat > Gear, tap a slot to wear an item from the bank or take it off.
  - **Time & completion, Quests, Mastery guild, Pets, Guide, Statistics:** the in-game clock and weather, completion log, quest details, Mastery guild per skill, pets found, what unlocks at which level, and statistics by area and per item (with search).
  These pages use the same "Allow phone controls" switch; with it off, they show a message instead of loading.
- **Several computers, one app:** tap the name at the top of the app to add another computer (its address and code) and switch between them. If the one you used last is off, the app moves to one that answers. Alerts work for all of them.
- **Alerts:** over HTTPS (the Tailscale address with certificates turned on for your tailnet) the phone gets notifications when it is closed: low HP, out of food, queue finished or failed, bank almost full, and optionally farm ready or idle. Setup and details: [docs/phone-alerts.md](docs/phone-alerts.md).
- If the phone cannot reach the page, your firewall may block port 48731 (macOS asks once; on Linux open the port).

| Tab | Contents |
|---|---|
| **Now** | What is running with a live progress bar; in a fight, your HP, the enemy's HP, food, **Eat once** and **Stop**; warnings; the queue summary; gold and bank slots; a Farming "ready to harvest" banner. |
| **Skills** | Every skill with level and XP bar; tap one for its targets with **Play** or add to the queue; search across skills, items and monsters; **Farming** (harvest, water, plant). |
| **Combat** | **Fight** (areas and monsters), **Gear** (loadouts and what you wear) and **Buffs** (prayers and spells). |
| **Bank** | Gold, bank space, search, and **Sell** (asks first). |
| **More** | The Task Queue (steps, groups, start/pause, add a step) and the safety rules. |

Icons are read from the game's own art at runtime; none are bundled.

## The Mods window

<p align="center">
  <img src="docs/images/mods-window.png" alt="The Mods window: mod settings on the left, the list of mods on the right" width="820">
</p>

Open it with **F1** or the **Mods** button. It is resizable (drag the corner) and remembers its size.

- **Mods tab:** pick a mod on the right. The left shows its description, an **On/Off** switch, **Reload this mod**, its **settings** (sliders, switches and choices, each with a Reset button; a gold edge marks values you changed), its windows, and its folder.
- **Hotkeys tab:** click a key to change it, then press the new one. Esc cancels. **Pin** gives a window its own button in the top bar. Warns when two windows share a key.
- **Log tab:** the loader and mod log, filtered by level and mod, for this game session or all of them, with Copy and Open the file.
- **Reload all mods** applies a change to a mod's files without restarting the game.
- **Updates:** once a day the game asks GitHub whether a newer release exists (nothing else is sent; switch it off with **Check daily**, or press **Check now**). When there is one, the **Mods** button gets a gold dot and the Mods window shows a bar with **Update mods now**, **What's new** and **Skip this version**. Updating downloads the package for your system, checks it against the release's checksums, swaps the mod files and reloads them: no restart. If a mod fails to start afterwards, the old files are put back. A release that changes the loader itself cannot be swapped while the game runs; the bar then says so and opens the download page. Only releases that include the updater can do this (an older install needs the newer package installed once). Development installs never update themselves.

## How it works

```mermaid
flowchart LR
    L["Launcher<br/>Melvor Mods shortcut / app"] -->|starts the game with the library loaded| G["Melvor Idle 2<br/>Godot + .NET"]
    G --> S["Native shim<br/>melvormods.dll / .dylib / .so"]
    S -->|attaches to the game's .NET runtime| C[MelvorMods.Core]
    C --> H["MelvorMods.Host<br/>windows, hotkeys, settings, log"]
    H --> M1[Task Queue]
    H --> M2[Auto Farm]
    H --> M3[Auto Load]
    H --> M4[Phone Remote]
    H --> M5[Game Speed]
    H --> M6[Auto Sort]
```

1. The **launcher** starts the game with the native shim injected (`DYLD_INSERT_LIBRARIES` on macOS, `LD_PRELOAD` on Linux, `CreateRemoteThread` + `LoadLibrary` on Windows). It also sets `SteamAppId`, because without it the game hands over to Steam and exits.
2. The **shim** (`native/`) waits for the game's own .NET runtime and starts `MelvorMods.Core` inside it.
3. **Core** creates an isolated load context and starts the **host** (`src/MelvorMods.Host`).
4. The host scans `~/melvor-mods-runtime/mods/<id>/mod.json`, orders mods by their dependencies and loads each in its own *collectible* load context. Unloading a mod removes its windows and scene nodes, which is why mods can be rebuilt and **hot-reloaded without restarting the game**.
5. Mods compile against `MelvorMods.Abstractions` (the API), `GodotSharp` and the game's own assembly (compile-time only). Mods can offer services to each other through `ModServices`; that is how Phone Remote talks to the Task Queue without referencing it.

Runtime home: `~/melvor-mods-runtime/` (`%USERPROFILE%\melvor-mods-runtime\` on Windows): `core/`, `host/`, `mods/<id>/`, `data/<id>/`, `settings/<id>.json`, `hotkeys.json`, `disabled.json`, `loader.log`, `shim.log`.
More: [docs/injection.md](docs/injection.md).

## Building from source

You need the **.NET 10 SDK** and a Steam install of Melvor Idle 2 (the game's DLLs are used only as compile-time references and are never copied; see `Directory.Build.props`). The native shim needs a C compiler: `clang` on macOS, `gcc` on Linux, Visual Studio Build Tools ("Desktop development with C++") or MinGW on Windows.

| | macOS | Linux | Windows (PowerShell) |
|---|---|---|---|
| Build and install | `scripts/deploy.sh` | `scripts/deploy_linux.sh` | `scripts\deploy.ps1` |
| Same, then hot-reload mods | `scripts/deploy.sh --reload` | `scripts/deploy_linux.sh --reload` | `scripts\deploy.ps1 -Reload` |
| Start the game with mods | `scripts/launch.sh` | `scripts/launch_linux.sh` | `scripts\launch.ps1` |
| Talk to the running game | `scripts/ctl.sh` | `scripts/ctl.sh` | `scripts\ctl.ps1` |

Changes to `src/` or `native/` need a game restart; changes to a mod hot-reload. See [docs/dev-workflow.md](docs/dev-workflow.md) for the control channel (reload, screenshots, driving the queue from a terminal) and [docs/windows.md](docs/windows.md) / [docs/linux.md](docs/linux.md) for platform notes.

**Making a release** (the three downloads above): [docs/releasing.md](docs/releasing.md).

## Writing a mod

Add `mods/<Name>/` with a `mod.json` and a class implementing `IMod`:

```json
{ "id": "my-mod", "name": "My Mod", "version": "0.1.0", "description": "What it does.", "assembly": "MyMod.dll" }
```

```csharp
public sealed class MyMod : IMod
{
    public void Initialize(IModContext context)
    {
        // a window with a default hotkey (listed in the Mods window)
        context.AddWindow("My Mod", Toggle, Godot.Key.F9);

        // settings: drawn on the mod's page in the Mods window and saved by the loader
        context.Settings.Toggle("loud", "Loud mode", "Make it louder.", false);
        context.Settings.Number("delay", "Delay", "Seconds to wait.", 5, 1, 60, 1, " s");

        // per-frame work on the main thread
        context.Frame += () => { if (context.Settings.GetBool("loud")) { /* ... */ } };
    }

    public void Shutdown() { /* remove your scene nodes */ }
    void Toggle() { /* show or hide the window */ }
}
```

`scripts/deploy.sh --reload` rebuilds and reloads it in the running game. Mods that ship NuGet packages need `<CopyLocalLockFileAssemblies>true</CopyLocalLockFileAssemblies>`. The API is in `src/MelvorMods.Abstractions`; what has been learned about the game's internals is in [docs/game-api-notes.md](docs/game-api-notes.md). The existing mods in `mods/` are the best examples.

## Repository layout and docs

| Path | Contents |
|---|---|
| `native/` | The injection shims (`shim.c` for macOS/Linux, `shim_win.c` + `launcher_win.c` for Windows) |
| `src/` | `MelvorMods.Core` (bootstrap), `MelvorMods.Host` (windows, hotkeys, settings, Mods window, control channel), `MelvorMods.Abstractions` (the mod API) |
| `mods/` | Task Queue, Auto Farm, Auto Eat, Auto Load, Auto Sort, Game Speed, Phone Remote |
| `scripts/` | Build, launch, control and release scripts for all three systems |
| `packaging/`, `.github/` | Release packages and the workflow that builds the native pieces |
| `tools/` | `LoaderSmoke` (loader smoke test) and `Patcher` (an unused dead end, kept for reference) |
| `docs/` | `task-queue.md`, `auto-farm.md`, `injection.md`, `dev-workflow.md`, `windows.md`, `linux.md`, `releasing.md`, `game-api-notes.md`, `backlog.md` |

## Limits and notes

- **Single-player only.** Mods are for your own offline play.
- A game update can break the loader (it hooks game internals) until it is updated. Tested with v0.11.8-alpha.1 on Windows and macOS, 0.11.7 on Linux.
- Not signed (see [Install](#install)); macOS is Apple Silicon only.

## Help

- **Something does not work?** Open an issue on GitHub and attach `loader.log` and `shim.log` from `~/melvor-mods-runtime` (`%USERPROFILE%\melvor-mods-runtime` on Windows). The Mods window's **Log** tab has a Copy button.
- Say which system you use and the game version (shown at the top of the game screen).

## Disclaimer

This is an unofficial, fan-made project. It is **not affiliated with, endorsed by or sponsored by Games by Malcs or Jagex, the makers and publisher of Melvor Idle**.
"Melvor Idle" and related names, logos and game content are the property of their owners; this repository contains none of the game's files
(the mods read the game's own art from your install while it runs). Use it only with your own copy of the game, for single-player play, and at
your own risk: modding can break the game or your save, and a game update can break the mods. Back up your saves. If the game's makers ask for
changes or removal, this project will comply.

## License

[MIT](LICENSE): free to use, copy, modify and share, with no warranty. Third-party components: [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
