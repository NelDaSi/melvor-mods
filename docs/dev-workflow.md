# Dev workflow

## Hot reload (no game restart)
`scripts/deploy.sh --reload` builds everything, installs into `~/melvor-mods-runtime`, and reloads mods in the running game.
Changes to a **mod** hot-reload. Changes to **Core, Host or Abstractions** need a full game restart (the deploy script prints a NOTE when the running game's loader differs from what is on disk: deploy.sh stamps a hash of the loader sources into `deployed.stamp`, the Host copies it to `loaded.txt` at startup, and deploy.sh compares the two (compiled bytes are not used, they vary with how dotnet was invoked); no game running = never a note).
If a hot reload does not seem to apply: `scripts/ctl.sh reload task-queue`, then check the log.

## Logs
`~/melvor-mods-runtime/loader.log` (loader + every mod, via `IModContext.Log`), `shim.log` (native shim), `fatal.log` (unhandled exceptions).

## Control channel (`scripts/ctl.sh`)
Host commands, one argument per command (quote commands that contain spaces). Files are in `~/melvor-mods-runtime/control/`.

| Command | What it does |
|---|---|
| `reload [id]` | unload and reload all mods, or one |
| `mods` / `windows` | loaded mod ids / every window id with its key |
| `"toggle <windowId>"` | same as the window's hotkey, e.g. `"toggle task-queue/Task Queue"`, `"toggle host/Mods"` |
| `screenshot` | game window to `control/screenshot.png` |
| `"modstab <0\|1\|2> [modId]"` | open the F1 Mods window on a tab (0 Mods, 1 Hotkeys, 2 Log), optionally with a mod selected, e.g. `"modstab 0 auto-farm"` |
| `"modssize <w> <h>"` | set the F1 Mods window size, as if dragged (saved in `mods-window.json`) |
| `modsmenu`, `modsmenushot` | open the top bar's Mods dropdown; save its image to `control/modsmenu.png` (popups are separate windows, so `screenshot` does not show them; use both in one call) |
| `"tree <text>"` | dump the node holding that text (a Label or Button), its ancestors and its siblings: for finding where to attach UI |
| `"subtree <TypeName>"` | dump the first node of that C# type, 7 levels deep: scene path, visibility, texture, rect, anchors, panel stylebox |

Several commands in one call run a few frames apart, so `ctl.sh "toggle x" screenshot` shows the effect of the toggle. Capture a window and crop it with Python PIL (the screenshot is full retina size).

## Task Queue driver (`scripts/tq.sh`, `mods/TaskQueue/Dev.cs`)
Drives the real queue in the running game, so changes can be tested without clicking:
`clear`, `start`, `pause`, `state`, `loop on|off`, `targets <Skill>`, `items <text>`,
`add Skill|Target|RuleType|Value|WhenType|WhenValue|Item name` (e.g. `add Mining|Copper Ore|Gain|3|Always|0|`),
`intr Item|Below|RefillTo|Skill|Target` / `intr clear`, `ui-search <text>`, `ui-move dx dy`, `ui-info`.
Test helpers: `timescale <1-60> [real seconds]` speeds the whole game up and resets itself (default 60 s, max 300), `farmgrow` finishes every growing plot's timer (for Auto Farm), `farmrank` lists each farming recipe with its sell value, stock and whether the plot could plant it now.
Results are in `control/tq-result.txt` (the script prints them). Long runs: poll with `tq.sh state` until `runner=Idle`.

## Restarting the game
Needed after Host, Core or Abstractions changes:
`pkill -x Melvor2; sleep 4; (nohup ./scripts/launch.sh >/dev/null 2>&1 &); sleep 60` (Steam must be running; the game takes about 40 s to reach the character). Then check `loader.log`: errors from earlier sessions stay in the file, the Mods window's Log tab shows only the current session.

## Mod settings
A mod declares its options once in `Initialize` (`context.Settings.Toggle / Number / Choice`) and reads them with `GetBool / GetNumber / GetChoice` whenever needed (`SetBool / SetNumber` change a value from the mod). The Mods window draws them on the mod's page; values are saved by the loader in `~/melvor-mods-runtime/settings/<mod-id>.json` (only values that differ from the default). To move an old option into settings, keep the old JSON key as a nullable "legacy" property, apply it with `SetBool/SetNumber` once and null it (see `mods/AutoFarm/Settings.cs`).

## Gotchas
- Mods load from byte streams into a collectible context, so rebuilding never hits file locks.
- Never call Godot from a background thread; everything runs on the frame hook (main thread).
- Custom Godot node subclasses do not work from mods (script virtuals are not registered): use plain controls and signals.
- Synthetic mouse events via `Input.ParseInputEvent` did not reach the UI in testing; `ui-move` emits the title bar's `gui_input` signal instead.
