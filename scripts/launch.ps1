# Windows counterpart of launch.sh: start the game with the mod loader. Steam must be running. Does not modify the
# game install. This only runs MelvorModsLauncher.exe (native\launcher_win.c), which the Start menu entry
# "Melvor Mods" also points at. Extra arguments are passed on to the game.
$H = if ($env:MELVOR_MODS_HOME) { $env:MELVOR_MODS_HOME } else { Join-Path $env:USERPROFILE 'melvor-mods-runtime' }
$exe = Join-Path $H 'MelvorModsLauncher.exe'
if (-not (Test-Path $exe)) { Write-Host "not installed: run scripts\deploy.ps1 first"; exit 1 }
# Not Start-Process -Wait: that also waits for child processes, i.e. until the game quits.
$psi = New-Object System.Diagnostics.ProcessStartInfo $exe
$psi.UseShellExecute = $false
$psi.Arguments = ($args | ForEach-Object { if ("$_" -match '[\s"]') { '"' + ("$_" -replace '"', '\"') + '"' } else { "$_" } }) -join ' '
$p = [System.Diagnostics.Process]::Start($psi)
$p.WaitForExit()
if ($p.ExitCode -ne 0) { Write-Host "launcher failed (exit $($p.ExitCode)); see $H\shim.log"; exit $p.ExitCode }
Write-Host "game started with mods; logs: $H\shim.log, $H\loader.log"
