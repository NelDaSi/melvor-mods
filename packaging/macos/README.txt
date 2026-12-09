MELVOR MODS - macOS (Apple Silicon, Steam)

Install
  1. Drag "Melvor Mods.app" to your Applications folder (anywhere works).
  2. The first time: RIGHT-CLICK the app and choose Open, then Open again.
     If macOS still refuses ("cannot be opened" / "damaged"), open Terminal and run:
         xattr -cr "/Applications/Melvor Mods.app"
     (The app is not signed with a paid Apple certificate. It works by loading itself into the game when it starts.
     The full source is on GitHub.)

Play
  - Start Steam first.
  - Open "Melvor Mods" instead of using the Steam Play button. The Steam Play button starts the game WITHOUT mods.
  - In the game, use the Mods menu in the top bar to see the mods, change their settings, and set hotkeys.

Updating: replace the app with the newer one. Mod settings and saved data are kept (they live in ~/melvor-mods-runtime).
Uninstall: delete the app and the folder ~/melvor-mods-runtime. The game itself is never modified.

If something goes wrong, send ~/melvor-mods-runtime/loader.log and shim.log.
