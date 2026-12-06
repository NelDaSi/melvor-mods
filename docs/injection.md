# Injection

**Working (2026-12-06):** `DYLD_INSERT_LIBRARIES` native shim -> attaches to Godot's already-running .NET runtime -> Core -> mods. No change to the Steam install.

Flow (`native/shim.c`): constructor spawns a thread; waits for `libcoreclr.dylib` (RTLD_NOLOAD), sleeps 3s; loads game's `libhostfxr`; `hostfxr_initialize_for_runtime_config` returns 0x80008093 (invalid state, expected: Godot owns the context) so we pass a NULL handle (= active context) to `hostfxr_get_runtime_delegate(load_assembly_and_get_function_pointer)`; loads `core/MelvorMods.Core.dll` and calls `Bootstrap.NativeEntry` (UnmanagedCallersOnly).

Launch: `scripts/deploy.sh` (build + install to ~/melvor-mods-runtime) then `scripts/launch.sh`, which runs the game binary directly with `DYLD_INSERT_LIBRARIES`, `SteamAppId=3218350` (without it the game relaunches itself via Steam and exits) and `MELVOR_GAME_DATA_DIR`. Steam must be running. Launching from the Steam Play button does NOT load mods.

Mods load into Core's AssemblyLoadContext so they share the same Abstractions types.

## Dead ends
- `DOTNET_STARTUP_HOOKS` ignored (Godot embeds via hostfxr_get_runtime_delegate, no Main).
- Steam launch options with `%command%` break on macOS (substituted with the .app folder -> OS Error 260).
- Patched copy of GamesByMalcs.Melvor2.dll: writing into a cloned app bundle hit "Operation not permitted". Patcher kept in tools/ but unused.

Pristine DLL SHA-256 (v0.11.8-alpha.1): 7799d050e2eef8406032e896c7dc51133fa6efa9231e0d19b6518cbda880eb24
Arm64 only for now (shim built `-arch arm64`).
