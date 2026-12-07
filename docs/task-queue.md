# Task Queue

A list of tasks the game performs one after another, with rules for when each ends and conditions for when it runs. Open with F7 (rebindable in the F1 menu). The queue is saved to `~/melvor-mods-runtime/data/task-queue/queue.json`.

## Skills
Woodcutting, Mining, Fishing, Firemaking, Cooking, Smithing, Crafting, Fletching, Runecrafting, Herblore, Thieving, Combat (enemies per area and dungeons). Only targets you have unlocked are listed.

## An entry
`Skill + target`, a **stop rule**, and an optional **condition**.

Stop rules: gain N of the target's item; until you own N of the target's item; until you own N of **any picked item**; until skill level N; for N minutes; kill N enemies (combat only); until stopped.
Conditions (checked when the entry's turn comes; if not met the entry is skipped with a reason): always; own fewer than / at least N of the target's item or of any picked item; skill level below / at least N.
Item rules and conditions use the **Item** row: type 2+ letters, pick from the list. Counts are bank counts.
Fishing, Thieving and Combat have no single product, so use level, time, picked-item or (combat) kill rules.

## Running
Start/Pause; "Repeat queue" loops (a lap that ran nothing ends the loop); Reset all; Clear finished; ▲▼✕ per row.
- Crafting that runs out of ingredients: the game stops it, the entry is marked Failed ("out of ingredients?") and the queue moves on (for "until stopped" entries this counts as Done).
- Combat that ends early (death or manual stop): Failed, the queue moves on.
- A gathering action stopped outside the queue pauses the queue instead of fighting you.
- The game refusing to start an entry (locked, level, no ingredients) fails that entry.

## Saved queues and share codes
Bottom of the window. **Save current** stores the queue (steps, repeat flag, interrupt rules; not run progress, not safety rules) under the typed name in `saved-queues.json` (same name overwrites). **Load** replaces the current queue (pausing it first; press Start), **Delete** removes one. **Copy share code** puts a `TQ1:` code (gzip+base64 JSON) on the clipboard and in the box; paste somebody's code into the box (or leave it empty to read the clipboard) and press **Import**: it is stored as a saved queue (named by the name box, else "Imported <date>"), then Load it. Steps for things the game does not have fail when reached. Action Queue (`AQ…`) codes are not readable. Dev: `save`, `load`, `saved`, `code`, `import <name> <code>`.

## Sell and Equip steps
Skills "Sell" and "Equip" add instant steps, done when their turn comes (nothing keeps running; the queue moves straight on). **Sell**: pick the item in the Item row; the value is how many to keep (0 = sell all) and it sells through the game's own bank sale. **Equip**: either "Equip picked item" (puts the whole bank stack on in the first free slot; "none in the bank" if there is none) or "Loadout: …" (switches the game's loadout; locked ones fail). A lap of a repeating queue that holds only instant steps ends the queue instead of looping forever. More instant steps under "Equip" (all use the Item row): **Take off picked item** (back to the bank; "not worn" counts as done), **Food for Combat / Thieving / Agility: picked item** (makes it that skill's food; needs some in the bank), **Fishing bait: picked item**. **Toolbelt: equip picked item** / **Toolbelt: take off picked item** use the game's toolbelt slots (whichever skill's belt the item fits; items that stack, such as sighting logs, go on as the whole bank stack). Dev: `worn`, `belt`.

## Multiple goals per step
A step can have up to 4 goals; it ends when any one is met and the note says which. In the add form pick a rule + value and press **+ or** to stash it, repeat, then pick the last goal and press **Add**. **Clear goals** (or changing the target) discards the stash. Gain/own baselines, kills and minutes are shared by all goals of the step. Dev: 8th field of `add`, e.g. `Minutes:1;Gain:50000`.

## When the queue ends, and time left
**Rules tab → When the queue ends**: "Use the target picked in the editor" sets an idle action (a skill action or fight, not sell/equip). When the queue has finished (not when paused or failed, and never in repeat mode) the game's current action is replaced by it and it keeps going; "Do nothing" clears it. Kept in queue.json, not in saved queues or share codes.
**Time left**: rows show `~12m`. Minutes rules are exact; "gain N", "own N" and "kill N" use a learned speed per target (ms per item / kill, learned once a run has 15 s and 3+ items, smoothed, kept in pace.json), so a target never run before shows nothing until it has run once. A step with several goals shows its soonest estimable goal; level rules show none. The status line adds "(about 1h 20m left + more)" while running ("+ more" = some steps cannot be estimated yet). Dev: `est`, `idle Skill|Target`, `idle clear`, `stop`.

## Run from here and multi-select
Every step row has **Run**: what is running stops, the steps before it that were pending/running are marked skipped ("run from step N"), and it plus the later steps start afresh (finished ones run again). Click a row to select it (click again to deselect); Ctrl/Cmd-click toggles, Shift-click selects a range. The bar above the list acts on the selection: **All**, **▲/▼** (move the block, order kept, stops at the edge), **Duplicate** (copies go right after the last selected, fresh state) and **Remove** (stops the run if the running step is removed). Dev: `runfrom N`, `select 1,3`, `multi up|down|dup|rm 1,3`.

## Window layout
A header strip stays on top: the big **Start/Pause** button, a **NOW** line (the running step, its progress bar, what is left and the time for the whole queue; when idle, the status), **Repeat** and a **⋯** menu (Reset all steps, Clear finished steps). The header also has a **Queues ▾** menu (load a saved queue, jump to saving/managing them). Three tabs below: **Queue**, **Rules** (interrupts and safety rules with On/Off and ✕) and **Saved** (saved queues, share codes). The Queue tab has the steps on the left and an **editor pane** on the right: with nothing (or several steps) selected it is the add form (**Step**, **Interrupt** or **Safety rule**; it only shows the boxes that matter, e.g. the Item box for sell/equip/item goals, the Loadout box for fights); select one step and it becomes the editor for that step (amount, Run this now / Retry, Remove; **New step** goes back to the add form). The pane keeps what you picked when the window is reopened. Each step is a card: skill badge, name, goal chip, state (Waiting / Running / Done / Failed), a progress bar with what it has reached and the time left, and a note line for conditions, loadout, extra goals or why it failed. Steps added together by the ingredients switch form a **plan**: one gold header card (name such as "Copper Dagger · own 60", state, a bar for the whole plan, "2 of 3 steps done", time left, **Run** from its first unfinished step, ✕ to remove the whole plan, ▼/▶ to fold the steps away) above its step cards. Click the header to select the whole plan, drag it to move it as one. Plans survive copy, duplicate, saved queues and share codes (copies get their own plan). If another step is dragged into the middle of a plan the plan simply becomes plain steps again (a lone step has no header). Failed and skipped steps have a **Retry** button, waiting ones **Run** (run from here). The ▲▼ buttons per card are gone; use drag, or select and use the ▲▼ above the list. Headings use the ribbon cream. Dev: `tab 0-2`, `form skill|target|rule|value|when|whenValue|on/off` (fill the add form and print the preview), `addform …` (same, then press Add), `fold` (fold/unfold the first plan), `dmove a b [before|after]` (the drag logic without a mouse; b = `h` drops on the first plan header). When the game window is in the background macOS throttles it, so screenshots and dev commands lag by seconds.

## Footer and undo
A footer under the tabs shows one chip per safety rule (green = on; click to switch it on or off; more than three collapse into "+N more"), **Interrupts: N** and **Saved queues: N** (both jump to their tab) and **+ Add rule** (opens the add form on "Safety rule"). Messages appear in a cream toast bar at the bottom for about nine seconds. When what just happened can be undone (adding steps or a plan, removing a step / plan / selection, duplicate, paste, loading a saved queue, Reset all, Clear finished) the toast has an **Undo** button that brings back the queue as it was (steps, repeat, interrupts). Undo pauses the queue if it is running. Dev: `undo`, `metrics`.

## Resume after restart
If the queue was running when the game closed, it carries on once a character has been open for a few seconds: the running entry is adopted (if the game resumed the action itself) or started again, with its progress kept (gained-count baseline, kills, minutes; the time the game was closed counts for a timed entry when the action carried on). Progress is saved about every 10 s while running. Kills made while the game was closed are not counted by a kill rule.

## Safe combat
- **Death**: if the character dies during a fight step (or a combat interrupt) the queue pauses at once ("Your character died") instead of moving on to the next step and walking back in.
- **Can't attack**: out of arrows/bolts (the weapon's ammo type is not equipped), out of runes for the chosen spell, or no spell picked: a running fight is stopped and the queue paused; a fight step is not started at all in that state ("not started: out of ammo"). Without this the game keeps the fight going while the monster hits you.
- **Default HP rule**: adding a combat step when no enabled "HP below %" rule exists also adds one at 40% (visible and removable on the Rules tab).
- Plus the existing HP / food / item safety rules below. Dev: `cant`, `death-sim`.

## Drag to reorder

Drag a step on the Queue tab: it leaves the list, the other steps slide apart to open a gold gap where it will land (upper half of a step = before it, lower half = after it), and the step drops into the gap when you let go. Dragging a selected step moves the whole selection. Letting go outside the list, or pressing Escape, cancels. The ▲/▼ buttons still work.

## Plan an item

In the add form, with a target that has ingredients (smithing, cooking, fletching…) and a goal of gain N or until you own N, **Also make the ingredients** (on by default) adds the steps for what it needs first: the planner looks at the recipe, subtracts what is in your bank, and recurses into the ingredients (for example dagger → bar → ore, or cooked fish → raw fish from a fishing spot). Ingredients come first, each as a "gain N" step (fishing: "until you own N"). Cooking adds a fifth extra raw food because cooking can burn. It only uses things you have unlocked, ignores combat drops, and reports what nothing can make ("Cannot make: …"). The preview above the Add button lists the steps and the time. It counts what you own when you press Add, not when the queue gets to it. An "only if you own fewer than N of its item" condition holds the whole chain back (the ingredient steps get the same test on the final item). With "+ or" goals the ingredients switch is ignored.

## Copy and paste steps

Select steps on the Queue tab and press **Copy**: they go to the clipboard as a `TQ1:` code. **Paste** inserts the clipboard's steps after the last selected step (or at the end), as pending steps, and selects them. The code also works across queues and with a whole-queue share code (only its steps are pasted). Bad or foreign codes are refused with a message.

## Per-monster loadouts

In the add form, the **Loadout (fights)** row (shown for fights) picks one of your unlocked combat loadouts for a fight step. When the step's turn comes the queue stops the current action, switches to that loadout, checks the new gear can attack (ammo, runes, spell), and then starts the fight. The step shows "· loadout NAME" in the queue. "keep what I wear" does nothing. If the loadout is locked or gone, the step fails with a note and the queue moves on. Interrupts do not switch loadouts.

## Safety rules
Guards checked ~15 times a second while the queue runs: **HP below %** and **combat food below N** (combat entries only), and **picked item below N** (any entry). When one trips, the queue pauses, the action stops and the entry notes why. Dev: `hp`, `guard hp|food|item <n> [item]`, `guard clear`, `restart-sim`.

## Interrupt rules
"If you own fewer than N of item X, run target T until you own M of X, then resume." Checked while the queue runs; the interrupted entry resumes afterwards and time spent in the interrupt does not count against a timed entry.
Add one: pick skill/target and the item in the add form, set the two amounts, **Add interrupt**. Each rule has an On/Off toggle and ✕. If an interrupt cannot start or is stopped by the game it is paused for 2 minutes. It never fires while the current entry already is its target.
Not handled: food, prayer, equipment and loadouts (left to the game and the player).

## Window
Opaque panel. Drag the title bar to move it (kept on screen). Interrupt and entry rows wrap long text.

## Resizable window

Drag the corner grip at the bottom-right of the window to make it bigger (the queue list gets the extra height). The window is centred, so it grows in both directions and the corner follows the mouse. The size is remembered in `window.json` and is limited to the screen; the minimum is 720×560.

## Astrology

Skill "Astrology": one target per unlocked constellation. A step studies that constellation until its rule is met (minutes, forever, or reach an Astrology level). Extra rules for constellations: **gain N knowledge**, **until constellation knowledge N** and **until N minor nodes available** (the nodes that the knowledge has made unlockable). Knowledge goals get a time estimate once the queue has seen about 15 seconds of studying. Item-count rules only apply with "item at least".
