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

## Interrupt rules
"If you own fewer than N of item X, run target T until you own M of X, then resume." Checked while the queue runs; the interrupted entry resumes afterwards and time spent in the interrupt does not count against a timed entry.
Add one: pick skill/target and the item in the add form, set the two amounts, **Add interrupt**. Each rule has an On/Off toggle and ✕. If an interrupt cannot start or is stopped by the game it is paused for 2 minutes. It never fires while the current entry already is its target.
Not handled: food, prayer, equipment and loadouts (left to the game and the player).

## Window
Opaque panel. Drag the title bar to move it (kept on screen). Interrupt and entry rows wrap long text.
