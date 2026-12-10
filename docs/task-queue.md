# Task Queue

A list of tasks the game performs one after another, with rules for when each ends and conditions for when it runs. Open with F7 (rebindable in the F1 menu). The queue is saved to `~/melvor-mods-runtime/data/task-queue/queue.json`.

## Skills
Woodcutting, Mining, Fishing, Firemaking, Cooking, Smithing, Crafting, Fletching, Runecrafting, Herblore, Thieving, Combat (enemies per area and dungeons). Only targets you have unlocked are listed.
- **★ Best XP/h (picks for me)** is the first target of Woodcutting, Mining, Fishing and Thieving. When its turn comes the queue picks the unlocked target with the most XP per hour it has seen so far; a target it has never measured that is the highest one unlocked is tried first. The step note says what it picked. The choice gets better as the queue learns (pace is stored in `pace.json`).
- **Wait (keep doing what I do)**: a step that starts and stops nothing. Use *Run for N minutes* or *Until time (HHMM)*, for example to let the current action carry on until 07:00 before the next step.

## An entry
`Skill + target`, a **stop rule**, and an optional **condition**.

Stop rules: gain N of the target's item; until you own N of the target's item; until you own N of **any picked item**; until skill level N; **gain N XP** in the skill; **until you have N gold**; for N minutes; **until a time of day** (type it as HHMM: 2330 = 23:30, tomorrow when that time has passed); kill N enemies (combat only); until stopped.
A goal on mastery level is not offered: the game has no per-action mastery the mod can read.
Conditions (checked when the entry's turn comes; if not met the entry is skipped with a reason): always; own fewer than / at least N of the target's item or of any picked item; skill level below / at least N.
Item rules and conditions use the **Item** row: type 2+ letters, pick from the list. Counts are bank counts.
Fishing, Thieving and Combat have no single product, so use level, time, picked-item or (combat) kill rules.

## Running
Start/Pause; Reset all steps and Clear finished steps (under **⋯**); drag, or select and use ▲▼, to reorder. There is no "repeat the whole queue" switch: use a **keep-stocked group** (below) for anything that should come back. Old files that had Repeat on simply ignore it.
- Crafting that runs out of ingredients: the game stops it, the entry is marked Failed ("out of ingredients?") and the queue moves on (for "until stopped" entries this counts as Done).
- Combat that ends early (death or manual stop): Failed, the queue moves on.
- A gathering action stopped outside the queue pauses the queue instead of fighting you.
- The game refusing to start an entry (locked, level, no ingredients) fails that entry.

## Saved queues and share codes
The **Saved queues & sharing** section of the side pane (or **Queues ▾**). **Save** stores the queue (the steps and their groups, keep-stocked ones included; not run progress, not the idle action, not safety rules) under the typed name in `saved-queues.json` (same name overwrites). **Load** replaces the current queue (pausing it first; press Start), **Delete** removes one. **Copy share code** puts a `TQ1:` code (gzip+base64 JSON) on the clipboard and in the box; paste somebody's code into the box (or leave it empty to read the clipboard) and press **Import**: it is stored as a saved queue (named by the name box, else "Imported <date>"), then Load it. Steps for things the game does not have fail when reached. Action Queue (`AQ…`) codes are not readable. Dev: `save`, `load`, `saved`, `code`, `import <name> <code>`.

## Sell and Equip steps
Skills "Sell" and "Equip" add instant steps, done when their turn comes (nothing keeps running; the queue moves straight on). **Sell**: pick the item in the Item row; the value is how many to keep (0 = sell all) and it sells through the game's own bank sale. **Equip**: either "Equip picked item" (puts the whole bank stack on in the first free slot; "none in the bank" if there is none) or "Loadout: …" (switches the game's loadout; locked ones fail). More instant steps under "Equip" (all use the Item row): **Take off picked item** (back to the bank; "not worn" counts as done), **Food for Combat / Thieving / Agility: picked item** (makes it that skill's food; needs some in the bank), **Fishing bait: picked item**. **Toolbelt: equip picked item** / **Toolbelt: take off picked item** use the game's toolbelt slots (whichever skill's belt the item fits; items that stack, such as sighting logs, go on as the whole bank stack). Dev: `worn`, `belt`.

## Multiple goals per step
A step can have up to 4 goals; it ends when any one is met and the note says which. In the add form pick a rule + value and press **+ or** to stash it, repeat, then pick the last goal and press **Add**. **Clear goals** (or changing the target) discards the stash. Gain/own baselines, kills and minutes are shared by all goals of the step. Dev: 8th field of `add`, e.g. `Minutes:1;Gain:50000`.

## When the queue ends, and time left
**When the queue ends** (side pane): "Use the target picked in the editor" sets an idle action (a skill action or fight, not sell/equip). When the queue has finished (not when paused or failed, and not while a keep-stocked group is on, since the queue keeps watching it) the game's current action is replaced by it and it keeps going; "Do nothing" clears it. Kept in queue.json, not in saved queues or share codes.
**Time left**: rows show `~12m`. Minutes rules are exact; "gain N", "own N" and "kill N" use a learned speed per target (ms per item / kill, learned once a run has 15 s and 3+ items, smoothed, kept in pace.json), so a target never run before shows nothing until it has run once. A step with several goals shows its soonest estimable goal; level rules show none. The status line adds "(about 1h 20m left + more)" while running ("+ more" = some steps cannot be estimated yet). Dev: `est`, `idle Skill|Target`, `idle clear`, `stop`.

## Run from here and multi-select
Every step row has **Run**: what is running stops, the steps before it that were pending/running are marked skipped ("run from step N"), and it plus the later steps start afresh (finished ones run again). Click a row to select it (click again to deselect); Ctrl/Cmd-click toggles, Shift-click selects a range. The bar above the list acts on the selection: **All**, **▲/▼** (move the block, order kept, stops at the edge), **Duplicate** (copies go right after the last selected, fresh state) and **Remove** (stops the run if the running step is removed). Dev: `runfrom N`, `select 1,3`, `multi up|down|dup|rm 1,3`.

## Window layout
A header strip stays on top: the big **Start/Pause** button, a **NOW** line (the running step, its progress bar, what is left and the time for the whole queue; when idle, the status), then **Compact**, **Queues ▾** (load a saved queue, jump to saving/managing them) and **⋯** (Reset all steps, Clear finished steps).
Below it there are no tabs: the **steps** fill the left and a **side pane** on the right holds four folding sections, one open at a time. Each header shows a short summary on its right, so the folded ones still tell you what they hold:
- **Add a step / Edit step**: with nothing (or several steps) selected it is the add form, one line per question with the fields side by side (**Do** skill + target, **Item** search + pick, **Loadout**, **Until** rule + amount, **Only if** condition + amount), then **More goals ▸** and the ingredients switch on one line, the **What will happen** preview and **Add step**. It only shows the lines that matter (the Item line for sell/equip/item goals, Loadout for fights). Click one step and the section opens as the editor for that step (amount, Run this now / Retry, Remove; **+ New step** goes back to the add form). The pane keeps what you picked when the window is reopened.
- **Safety rules** (summary: how many are on): the rules with On/Off and ✕, and the form to add one (*When* … *drops below* N *then* pause / skip).
- **When the queue ends** (summary: the idle action or "stand still").
- **Saved queues & sharing** (summary: how many are saved): Load / ✕ per saved queue, *Save as*, *Share code* + Import, and Copy a share code.
All section headers always stay visible; when the window is small only the open section scrolls. The bar above the steps says **Steps (N)** or **N selected**; its buttons (▲ ▼ Group Duplicate Copy Remove) are greyed out until something is selected (All and Paste always work).
Each step is a card: skill badge, name, goal chip, state (Waiting / Running / Done / Failed), a progress bar with what it has reached and the time left, and a note line for conditions, loadout, extra goals or why it failed. Steps added together by the ingredients switch form a **plan** (a group; the same thing a hand-made group is, see "Groups and keep stocked"): one gold header card (name such as "Copper Dagger · own 60", state, a bar for the whole plan, "2 of 3 steps done", time left, **Run** from its first unfinished step, ✕ to remove the whole plan, ▼/▶ to fold the steps away) above its step cards. Click the header to select the whole plan, drag it to move it as one. Plans survive copy, duplicate, saved queues and share codes (copies get their own plan). If another step is dragged into the middle of a plan the plan simply becomes plain steps again (a lone step has no header). Failed and skipped steps have a **Retry** button, waiting ones **Run** (run from here). Use drag, or select and use the ▲▼ above the list. Headings use the ribbon cream. Dev: `tab 0-2` (0 = add form, 1 = safety rules, 2 = saved queues; 3 = when the queue ends), `section 0-3`, `compact on|off`, `form skill|target|rule|value|when|whenValue|on/off` (fill the add form and print the preview), `addform …` (same, then press Add), `fold` (fold/unfold the first plan), `dmove a b [before|after]` (the drag logic without a mouse; b = `h` drops on the first plan header). When the game window is in the background macOS throttles it, so screenshots and dev commands lag by seconds.

## History
The **History** section of the side pane lists the last 300 runs (newest first, `history.json`): when, what, Done / Failed / Skipped / Stopped, how long, the XP and items it brought in, and per hour. The header says today's total. **Clear** forgets it.

## Notifications
When the queue finishes, a step fails, the character dies or a safety rule pauses the queue: a banner at the top of the game (click it to open the window), a desktop notification (Windows toast, macOS notification centre, Linux `notify-send`) and, on a paired phone, a banner and a buzz on the Phone Remote page (a real phone notification only when the browser allows it). Settings: *Banner in the game*, *Desktop notification*, *Also for every finished step* (off by default).

## Mini bar
While the window is closed the running step shows as a block at the right end of the game's bottom bar (next to the music button), built like the game's own tracker blocks: the step, its time left and finish time, a progress bar and **❚❚ / ▶**. While the queue is paused or only waiting, it reads "Task Queue paused" / "N steps waiting" with **▶**. Click the block to open the window. The eye button that hides the game's trackers hides it too.

Setting *Where the mini bar goes*: **In the bottom bar** (default) or **Floating card**, the older card in the bottom right corner above the bar, with **❚❚ / ▶**, **+ Queue** and **☰** (open the window). **+ Queue** adds what your character is doing right now (any skill or fight, including one you started yourself in the game) at the end of the queue: run for 30 minutes, or 50 kills for a fight; change it in the window. Setting *Mini bar in the game* switches it off.

## Finish times, search, recent steps, examples
- Every step with an estimate shows when it should be done (`1h 20m → 23:40`), counting the steps before it; the list header and the NOW line say when the whole queue is done.
- **Find a step** above the list hides steps whose skill, name, goal or group name does not contain the text.
- **Recent** at the top of *Add a step*: the last six different single steps you added; one click adds the same step again.
- **Queues ▾ → Example:** ready-made plans built from what the character has unlocked: *Gather round* (20 minutes of Best XP/h in up to three gathering skills, repeating ∞), *Every gathering skill +1 level*, *Overnight: mine until 07:00*, *Sell junk and carry on*.

## Shortcuts and small helpers
With the window open (and not while typing in a box): **Del** removes the selected steps, **Ctrl+A** selects all, **Ctrl+C / Ctrl+V** copy / paste steps, **Ctrl+D** duplicates, **Ctrl+↑ / Ctrl+↓** move the selection, **Ctrl+Z** undoes the last change (as the toast's Undo), **Esc** clears the selection (and so goes back to the add form). **Enter** in the add form's amount boxes adds the step. The list header shows the number of steps and the estimated time for what is left ("Steps (5) · ~8h 20m"; "+" when some steps cannot be estimated yet); its tooltip lists the keys. Clicking the name on the **NOW** line scrolls the list to the running step, and opening the window does that by itself. The **Safety** chip in the header says how many safety rules are on (green), turns red when a fight is queued with none on, lists them in its tooltip and opens the Safety rules section. Drop-downs show their full text as a tooltip; long text in the window ends in "…" instead of being cut off. The open section of the side pane is remembered (fourth number in `window.json`). Drop-down texts are short ("Gain more", "Own a total of", "I own fewer than"…) because the line caption already says "Until" / "Only if"; the hint under each line spells the rule out.

## Compact view
**Compact** in the header puts every step on one short line: small badge, name, goal, a thin progress bar, time left, state, Run/Retry and ✕. Conditions, loadout, extra goals and notes move into the line's tooltip (a failed step shows why in the line itself). Group headers shrink to one line too, and the header strip drops its second line. Selecting, dragging and the editor work the same. The choice is remembered in `window.json` (third number: 1 = compact).

## Undo
Messages appear in a cream toast bar at the bottom for about nine seconds. When what just happened can be undone (adding steps or a plan, removing a step / plan / selection, grouping, duplicate, paste, loading a saved queue, Reset all, Clear finished) the toast has an **Undo** button that brings back the queue as it was (steps, groups, safety rules). Undo pauses the queue if it is running. Dev: `undo`, `metrics`.

## Resume after restart
If the queue was running when the game closed, it carries on once a character has been open for a few seconds: the running entry is adopted (if the game resumed the action itself) or started again, with its progress kept (gained-count baseline, kills, minutes; the time the game was closed counts for a timed entry when the action carried on). Progress is saved about every 10 s while running. Kills made while the game was closed are not counted by a kill rule.

## Safe combat
- **Death**: if the character dies during a fight step (or a keep-stocked fight) the queue pauses at once ("Your character died") instead of moving on to the next step and walking back in.
- **Can't attack**: out of arrows/bolts (the weapon's ammo type is not equipped), out of runes for the chosen spell, or no spell picked: a running fight is stopped and the queue paused; a fight step is not started at all in that state ("not started: out of ammo"). Without this the game keeps the fight going while the monster hits you.
- **Default HP rule**: adding a combat step when no enabled "HP below %" rule exists also adds one at 40% (visible and removable in the Safety rules section).
- Plus the existing HP / food / item safety rules below. Dev: `cant`, `death-sim`.

## Drag to reorder

Drag a step in the list: it leaves the list, the other steps slide apart to open a gold gap where it will land (upper half of a step = before it, lower half = after it), and the step drops into the gap when you let go. Dragging a selected step moves the whole selection. Letting go outside the list, or pressing Escape, cancels. The ▲/▼ buttons still work.

## Plan an item

In the add form, with a target that has ingredients (smithing, cooking, fletching…) and a goal of gain N or until you own N, **Also make the ingredients** (on by default) adds the steps for what it needs first: the planner looks at the recipe, subtracts what is in your bank, and recurses into the ingredients (for example dagger → bar → ore, or cooked fish → raw fish from a fishing spot). Ingredients come first, each as a "gain N" step (fishing: "until you own N"). Cooking adds a fifth extra raw food because cooking can burn. It only uses things you have unlocked, ignores combat drops, and reports what nothing can make ("Cannot make: …"). The preview above the Add button lists the steps and the time. It counts what you own when you press Add, not when the queue gets to it. An "only if you own fewer than N of its item" condition holds the whole chain back (the ingredient steps get the same test on the final item). With "+ or" goals the ingredients switch is ignored.

## Copy and paste steps

Select steps in the list and press **Copy**: they go to the clipboard as a `TQ1:` code. **Paste** inserts the clipboard's steps after the last selected step (or at the end), as pending steps, and selects them. The code also works across queues and with a whole-queue share code (only its steps are pasted). Bad or foreign codes are refused with a message.

## Per-monster loadouts

In the add form, the **Loadout (fights)** row (shown for fights) picks one of your unlocked combat loadouts for a fight step. When the step's turn comes the queue stops the current action, switches to that loadout, checks the new gear can attack (ammo, runes, spell), and then starts the fight. The step shows "· loadout NAME" in the queue. "keep what I wear" does nothing. If the loadout is locked or gone, the step fails with a note and the queue moves on.

## Safety rules
Guards checked about 15 times a second while the queue runs. Add them in the **Safety rules** section of the side pane. Kinds: **HP below %**, **combat food below N**, **ammo or spell casts below N**, **prayer points below N** (these four apply to fights only), **picked item below N**, **free bank slots below N**, **gold below N**. Each rule chooses what happens when it trips: **pause the queue** (the action stops and the step notes why) or **skip the running step** and carry on with the next one (a keep-stocked step that trips is rejected and retried later instead). Each rule has an On/Off toggle and ✕. Dev: `hp`, `guard hp|food|item <n> [item]`, `guard clear`, `restart-sim`.

**Sell junk first** (free bank slots only): before the rule pauses or skips, it sells every item on the **junk list** (under the rules, in the same section; search an item and press **+ Junk**). Only when that did not free enough slots does it stop anything. It tries at most every 5 seconds. The example *Sell junk and carry on* in **Queues ▾** adds such a rule (below 3 free slots).

## Groups and keep stocked
Select steps and press **Group** to put them under one header you can rename, fold, drag as a block and **Ungroup** again; **+** on the header makes the next step you add go into that group. Plans made by the ingredients switch are groups too.
A group has two switches on its header:
- **On/Off**: an Off group is ignored by the runner (its steps stay in the list).
- **Keep stocked**: instead of running its steps once, in order, the queue watches them. A step in a keep-stocked group runs whenever its "only if" condition says it is needed (for example *only if you own fewer than 200 Copper Ore*) until its own goal is met (*until you own 500*). It then goes back to waiting, noted "topped up HH:MM". Keep-stocked steps come first: while an ordered step runs, the queue checks about once a second, and if a keep-stocked step is needed it parks the current step (progress kept, note "paused while … tops up"), runs the refill, and resumes the parked step where it left off. If a keep-stocked step cannot start, it is retried after two minutes. When only keep-stocked groups are left, the idle action runs ("Keeping stocked") and they stay watched; if they are all Off the queue ends, and switching one On wakes it.
- **↻ Repeat** (ordered groups): click to cycle *1×, 2, 3, 5, 10 times, ∞*. When every step of a round is done (at least one Done, none waiting), all steps of the group go back to waiting and the next round starts; the button shows the round (`↻ 2/5`). ∞ runs until you stop it. A round in which nothing could run does not loop.

This replaces the old interrupt rules and the "Repeat queue" switch. Older queue files are converted on load: each enabled interrupt becomes a step in one "Keep stocked" group at the end ("own fewer than *Below*, run until you own *RefillTo*"), and the Repeat flag is dropped. Time spent on a keep-stocked refill does not count against a timed step.

## Window
Opaque panel. Drag the title bar to move it (kept on screen). Long step text wraps.

## Resizable window

Drag the corner grip at the bottom-right of the window to make it bigger (the queue list gets the extra height). The window is centred, so it grows in both directions and the corner follows the mouse. The size is remembered in `window.json` and is limited to the screen; the minimum is 1000×600 and the first open is 1180×780.

## Astrology

Skill "Astrology": one target per unlocked constellation. A step studies that constellation until its rule is met (minutes, forever, or reach an Astrology level). Extra rules for constellations: **gain N knowledge**, **until constellation knowledge N** and **until N minor nodes available** (the nodes that the knowledge has made unlockable). Knowledge goals get a time estimate once the queue has seen about 15 seconds of studying. Item-count rules only apply with "item at least".
