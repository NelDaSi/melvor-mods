# MelvorModLoader compatibility layer

`mods/MelvorModLoaderCompat` builds an assembly named `MelvorModLoader` that re-implements the public API used by mods written for the Nexus "Melvor Mod Loader": `IMod.OnLoad`, `ModContext` (Name, Directory, Tree, Log, AddWindow, Frame), `ModWindow`, `KeyChord`, `GameAccess` (FindNode, FindGameView, CurrentGame, IsComputingOffline). Written from the API surface the mods reference; no code from that loader.

Such mods go in `~/melvor-mods-runtime/compat-mods/<Name>/<Name>.dll` (not in this repo: third-party files). Install by copying the mod folder there.

Done: Action Queue 0.23.0 loads and registers its F6 window (verified in loader.log).
Missing: Mods menu / F1, hotkey rebinding + persistence (hotkeys.json), slow-frame warnings, offline-progress detection, save "rescue" items.
Hotkeys are polled with Godot `Input.IsKeyPressed` and skipped while a LineEdit/TextEdit has focus. On a Mac keyboard F-keys may need the fn key.
