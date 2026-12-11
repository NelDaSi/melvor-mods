# Auto Farm

A separate mod (`mods/AutoFarm`, id `auto-farm`) that looks after the farming plots for you. Open its window with **F8** (rebindable in the F1 menu) or Esc menu > Mods > Auto Farm (pin it in the Mods window for its own top bar button). Settings are saved at once to `~/melvor-mods-runtime/data/auto-farm/settings.json`.

## What it does
About twice a second, while the switch at the top is **ON** and a character is open, it goes through every plot you own:
- **Harvest**: harvests a ready plot. Skipped (with a note in the status line) when the bank has fewer than 2 free slots.
- **Water**: waters a plot whenever the game allows it.
- **Compost**: just before planting, puts the chosen compost on the plot, if you own some.
- **Replant**: plants a crop in an empty plot, chosen by that plot's seed rule (below). It tries the candidates in order until one can be planted (level, seeds and gold all count).
- **Buy plots**: buys the next plot as soon as the game says it can be bought. It spends gold with no limit, so it is **off** until you switch it on.

For any plot where the game's own automation switch (Auto Harvest, Auto Water, Auto Plant, Auto Compost) is on, the mod leaves that action to the game. It works through the same calls the Phone page uses, so it does not depend on the game's automation unlocks or costs.

## Seed rules
Each plot has a dropdown; **Same as default** follows "Plant by default" at the top.
| Rule | Plants |
|---|---|
| A seed I pick | the seed you choose in the second dropdown |
| Highest sell value | the crop whose harvest sells for the most (price per item x amount) |
| Best value per hour | sell value divided by growing time |
| Least in my bank | the crop you own the least of (ties go to the higher sell value) |
| Most XP | the crop with the highest base XP |
| Fastest to grow | the shortest growing time |
| Do not replant | nothing: the plot is left empty after harvest |

## Safety and limits
- After acting on a plot it waits 4 seconds before touching it again, in case the game has not updated yet.
- Errors it carries on from are logged to `loader.log` (first one at once, then at most one line a minute per place). Actions are logged as `auto-farm: harvested / planted / watered / composted / bought ...` and shown under RECENT in the window.
- It does not talk to the Task Queue; farming runs in the background in this game, so the two do not compete.
- Not done yet: a gold reserve for buying plots, a Phone Remote page for it, and per-category defaults. See `docs/backlog.md`.

## Files
`Farmer.cs` (the loop and actions), `Strategies.cs` (seed ordering), `Settings.cs` (saved settings), `Window.cs` (F8 window), `AutoFarmMod.cs` (entry point).
