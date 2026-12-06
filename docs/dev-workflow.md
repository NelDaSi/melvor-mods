# Dev workflow

## Hot reload (no game restart)
`scripts/deploy.sh --reload` builds everything, installs into `~/melvor-mods-runtime`, and reloads mods in the running game.
Changes to a **mod** hot-reload. Changes to **Core, Host or Abstractions** need a full game restart (the deploy script prints a NOTE when the running game's loader differs from what is on disk: deploy.sh stamps a hash of the loader sources into `deployed.stamp`, the Host copies it to `loaded.txt` at startup, and deploy.sh compares the two (compiled bytes are not used, they vary with how dotnet was invoked); no game running = never a note).
If a hot reload does not seem to apply: `scripts/ctl.sh reload task-queue`, then check the log.

## Logs
`~/melvor-mods-runtime/loader.log` (loader + every mod, via `IModContext.Log`), `shim.log` (native shim), `fatal.log` (unhandled exceptions).

## Control channel (`scripts/ctl.sh`)
Host commands, one argument per command (quote commands that contain spaces):
`reload [id]`, `mods`, `windows`, `"toggle <windowId>"`, `screenshot` (writes `control/screenshot.png`). Several commands in one call run a few frames apart, so `ctl.sh "toggle x" screenshot` shows the effect of the toggle.

## Task Queue driver (`scripts/tq.sh`, `mods/TaskQueue/Dev.cs`)
Drives the real queue in the running game, so changes can be tested without clicking:
`clear`, `start`, `pause`, `state`, `loop on|off`, `targets <Skill>`, `items <text>`,
`add Skill|Target|RuleType|Value|WhenType|WhenValue|Item name` (e.g. `add Mining|Copper Ore|Gain|3|Always|0|`),
`intr Item|Below|RefillTo|Skill|Target` / `intr clear`, `ui-search <text>`, `ui-move dx dy`, `ui-info`.
Results are in `control/tq-result.txt` (the script prints them). Long runs: poll with `tq.sh state` until `runner=Idle`.

## Gotchas
- Mods load from byte streams into a collectible context, so rebuilding never hits file locks.
- Never call Godot from a background thread; everything runs on the frame hook (main thread).
- Custom Godot node subclasses do not work from mods (script virtuals are not registered): use plain controls and signals.
- Synthetic mouse events via `Input.ParseInputEvent` did not reach the UI in testing; `ui-move` emits the title bar's `gui_input` signal instead.
