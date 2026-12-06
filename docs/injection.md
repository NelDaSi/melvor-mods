# Injection findings

- `DOTNET_STARTUP_HOOKS` is ignored: Godot embeds .NET via `hostfxr_get_runtime_delegate`, no `Main`.
- Steam launch options with `%command%` break on macOS (substituted with the .app folder -> OS Error 260).
- Game app is hardened-runtime signed with entitlements allow-dyld-environment-variables, disable-library-validation, allow-jit.
- Candidates: (a) Cecil-patched copy of GamesByMalcs.Melvor2.dll (module initializer) – cloning/writing into app bundle hit "Operation not permitted"; (b) DYLD_INSERT_LIBRARIES native shim; (c) Godot override.cfg + autoload; (d) Frida.
- Never modify the Steam install in place. Pristine DLL SHA-256: 7799d050e2eef8406032e896c7dc51133fa6efa9231e0d19b6518cbda880eb24 (v0.11.8-alpha.1).
