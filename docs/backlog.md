# Backlog

Ideas for the mods, newest first. Each says what it touches and what is still undecided.

## Auto Farm (in progress)
New mod `auto-farm`, see `docs/auto-farm.md`. First version: harvest, water, compost, replant and buy plots, with per-plot seed rules (a seed you pick, highest sell value, value per hour, least in bank, most XP, fastest, none).
- Tested live: loading, window, watching growing plots, harvest, replant and water (growth finished with the dev command `tq.sh farmgrow`). **Not yet tested live:** composting (needs fertiliser in the bank), buying plots, per-plot overrides and the strategies other than "Highest sell value".
- Open: a gold reserve for "Buy plots"; a Phone Remote page for it (the Task Queue's phone code already has plot buttons); per-category defaults; stop replanting when a crop's stock passes a limit.

## Auto Load (done)
Adds an "Auto-load" toggle to each character on the select page (`mods/AutoLoad`). One character at a time; opens ~1.5 s after the page first shows after game start; hold Shift to skip. "Already ran" is remembered per game process (`data/auto-load/ran-in-process.txt`), so reloads and returning to the select page never re-open it. Tested live: toggle shows, auto-load opens the character. Not tested: clicking the toggle, two characters at once, a cold game start.
