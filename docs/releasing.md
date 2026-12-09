# Releasing

One GitHub Release carries three downloads: `MelvorMods-Windows-x64-vX.zip`, `MelvorMods-macOS-arm64-vX.zip`, `MelvorMods-Linux-x64-vX.tar.gz`.
Each holds the prebuilt loader and mods plus a README for non-technical users; nothing is compiled on the player's PC.

## Why two stages

The managed code (`src/`, `mods/`) is compiled against the game's own DLLs (`GodotSharp.dll`, `GamesByMalcs.Melvor2.dll`), which cannot be
committed or downloaded on GitHub's runners. So it is built **locally on the Mac**. The OS-specific native pieces need no game files, so
the `natives` workflow (`.github/workflows/natives.yml`) compiles them on real Windows and Linux runners.

## Steps

```
gh workflow run natives.yml          # only needed when native/ changed; wait until it is green (gh run watch)
scripts/release.sh v0.1.0            # builds dist/release/* (zips + SHA256SUMS.txt) and stops
scripts/release.sh v0.1.0 --publish --prerelease   # same, then creates the GitHub Release (drop --prerelease for a real one)
```

`release.sh` refuses to run when `native/` changed since the last green natives run.

## Sharing with someone (private repo)

Build the zips (`scripts/release.sh v0.1.0`, no `--publish` needed) and send `dist/release/MelvorMods-Windows-x64-v0.1.0.zip` directly:
Dropbox / Google Drive link, Discord, USB. The friend never needs GitHub. `--publish` is optional: it only archives the same files on the
private Release page for you. Send the zip, not a loose `.exe`: the zip holds the installer, the loader and the README, and the README
tells him how to get past the SmartScreen warning.

## What is in each package

| | Windows | macOS | Linux |
|---|---|---|---|
| Installer | `Install.bat` -> `install.ps1` (finds the game via Steam, copies to `%USERPROFILE%\melvor-mods-runtime`, Start menu + Desktop shortcut; `Uninstall.bat`) | `Melvor Mods.app`: copies the bundled loader to `~/melvor-mods-runtime` on every launch, then starts the game with `DYLD_INSERT_LIBRARIES` | `install.sh` (copies to `~/melvor-mods-runtime`, adds an app-menu entry); launcher = `launch_linux.sh` |
| Native | `melvormods.dll`, `MelvorModsLauncher.exe` | `libmelvormods.dylib` (ad-hoc signed) | `libmelvormods.so` (built on Ubuntu 22.04 for old-glibc compatibility) |

Updating a mod-only change for players still means a new release; users re-run the installer (settings and data are kept; only the mods that
ship in the package are replaced, other folders in `mods/` stay).

## Known limits

- Nothing is code-signed: Windows SmartScreen and macOS Gatekeeper warn on first run (the READMEs explain how to continue). Signing needs a paid certificate / Apple developer account.
- The repo stays private, so GitHub Release download links only work for accounts with access. Share the zip itself instead (see Sharing).
- macOS is Apple Silicon only (the game's data folder is `macos_arm64`).
- The loader hooks game internals, so a game update can break it. Tested: Windows game v0.11.8-alpha.1, Linux 0.11.7 (Bazzite), macOS current.
- Windows and Linux packaging has been built but not run on a clean machine from here: the first real run is the test.
