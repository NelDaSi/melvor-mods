# Releasing

One GitHub Release carries three downloads: `MelvorMods-Windows-x64-vX.zip`, `MelvorMods-macOS-arm64-vX.zip`, `MelvorMods-Linux-x64-vX.tar.gz`.
Each holds the prebuilt loader and mods plus a README for non-technical users; nothing is compiled on the player's PC.

## Why two stages

The managed code (`src/`, `mods/`) is compiled against the game's own DLLs (`GodotSharp.dll`, `GamesByMalcs.Melvor2.dll`), which cannot be
committed or downloaded on GitHub's runners. So it is built **locally on the Mac**. The OS-specific native pieces need no game files, so
the `natives` workflow (`.github/workflows/natives.yml`) compiles them on real Windows and Linux runners.

## Steps

1. **Natives** (only when `native/` changed since the last green run; `release.sh` refuses otherwise):
   ```
   gh workflow run natives.yml && gh run watch
   ```
   The workflow also runs on every push that touches `native/` or the workflow file.
2. **Build the zips** (needs the game installed and `gh` logged in, on the Mac):
   ```
   scripts/release.sh v0.2.0
   ```
   Output: `dist/release/` (`dist/` is git-ignored) with the three packages and `SHA256SUMS.txt`.
3. **Send it** to a friend (private repo, see Sharing), and/or **publish** the same build to the repo's Releases page as an archive:
   ```
   scripts/release.sh v0.2.0 --publish              # real release
   scripts/release.sh v0.2.0-test --publish --prerelease
   ```
   `--publish` rebuilds first, then runs `gh release create` with all four files. Builds are not byte-for-byte reproducible, so the checksums
   differ on every run: send/publish files from the **same** run, and don't hand out a zip from an earlier run as if it were the release.
4. Pick the version tag as `vMAJOR.MINOR.PATCH` (`-test` suffix for trial builds). It is stamped into `VERSION.txt` and the macOS `Info.plist`.
   Release tags are not git tags in the repo's history until `gh release create` makes them; commit and push your changes first so the tag points at the code that was built.

Fix a bad release: `gh release delete vX --cleanup-tag --yes`, then run step 3 again.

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

Every package also carries `core/release.json`: `{"version": "v0.1.2", "loader": "<hash of src/ and native/>"}` (written by `release.sh`; the
loader hash is the same one `deploy.sh` uses as `deployed.stamp`). It is what the in-game updater compares.

## Updating from inside the game

`src/MelvorMods.Host/Updater.cs`. Installed releases (those with `core/release.json`) check GitHub's `releases/latest` for this repo at most once a
day and show an update bar in the Mods window plus a dot on the Mods button. **Update mods now** downloads the package for the OS, verifies it
against the release's `SHA256SUMS.txt`, and if the package's `loader` hash equals the installed one, swaps the `mods/<id>` folders (the old ones
go to `update-backup/`), hot-reloads them, and writes the new `core/release.json`. If a mod does not start, everything is put back. If the
loader hash differs (any change under `src/` or `native/`), nothing is installed and the bar offers the release page: Core, Host and the native
library cannot be replaced in a running game. Mods that are switched off stay off. The macOS app keeps an installed release that is newer than the
one it carries.

So: a release that only changes mods can be installed in-game; a release that touches `src/` or `native/` needs the installer. Say which it is in
the release notes. A development install (`deploy.sh`) has no `release.json` and never updates itself. Dev/test: `scripts/ctl.sh "update check"`,
`"update now"`, `"update status"`, and a file `update-source.txt` in the runtime folder with another "latest release" JSON URL (`file://` works),
which is how the flow was tested end to end.

## Known limits

- Nothing is code-signed: Windows SmartScreen and macOS Gatekeeper warn on first run (the READMEs explain how to continue). Signing needs a paid certificate / Apple developer account.
- The repo stays private, so GitHub Release download links only work for accounts with access. Share the zip itself instead (see Sharing).
- macOS is Apple Silicon only (the game's data folder is `macos_arm64`).
- The loader hooks game internals, so a game update can break it. Tested: Windows game v0.11.8-alpha.1, Linux 0.11.7 (Bazzite), macOS current.
- Windows and Linux packaging has been built (v0.1.0-test) but not run on a clean machine from here: the first real run is the test.
