# Installs Melvor Mods for the current user: copies the loader and mods to %USERPROFILE%\melvor-mods-runtime, finds the
# game through Steam, and adds a "Melvor Mods" shortcut (Start menu + Desktop). Never modifies the game install.
param([switch]$Uninstall)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Windows.Forms
$Title = 'Melvor Mods'
$H = if ($env:MELVOR_MODS_HOME) { $env:MELVOR_MODS_HOME } else { Join-Path $env:USERPROFILE 'melvor-mods-runtime' }
$GameExe = 'Melvor2.exe'
$lnkStart = Join-Path ([Environment]::GetFolderPath('Programs')) 'Melvor Mods.lnk'
$lnkDesk = Join-Path ([Environment]::GetFolderPath('Desktop')) 'Melvor Mods.lnk'

function Say([string]$text, [string]$icon = 'Information') {
    [void][System.Windows.Forms.MessageBox]::Show($text, $Title, 'OK', $icon)
}
function Ask([string]$text) {
    return ([System.Windows.Forms.MessageBox]::Show($text, $Title, 'YesNo', 'Question') -eq 'Yes')
}
function Fail([string]$text) { Say $text 'Error'; exit 1 }

if ($Uninstall) {
    if (Get-Process -Name Melvor2 -ErrorAction SilentlyContinue) { Fail 'Close Melvor Idle 2 first, then run Uninstall again.' }
    if (-not (Ask "Remove Melvor Mods and its shortcuts?`n`nThis deletes $H (including mod settings and the Task Queue's saved data). The game itself is not touched.")) { exit 0 }
    Remove-Item -Force -ErrorAction SilentlyContinue $lnkStart, $lnkDesk
    if (Test-Path $H) { Remove-Item -Recurse -Force $H }
    Say 'Melvor Mods was removed.'
    exit 0
}

function Find-GameDir {
    if ($env:MELVOR_GAME_DIR -and (Test-Path (Join-Path $env:MELVOR_GAME_DIR $GameExe))) { return $env:MELVOR_GAME_DIR }
    $libs = New-Object System.Collections.Generic.List[string]
    $steam = $null
    try { $steam = (Get-ItemProperty 'HKCU:\Software\Valve\Steam' -ErrorAction Stop).SteamPath } catch { }
    if (-not $steam) { $steam = "${env:ProgramFiles(x86)}\Steam" }
    $libs.Add($steam)
    $vdf = Join-Path $steam 'steamapps\libraryfolders.vdf'
    if (Test-Path $vdf) {
        foreach ($m in (Select-String -Path $vdf -Pattern '"path"\s+"([^"]+)"')) { $libs.Add(($m.Matches[0].Groups[1].Value -replace '\\\\', '\')) }
    }
    foreach ($l in $libs) {
        $d = Join-Path $l 'steamapps\common\Melvor Idle 2'
        if (Test-Path (Join-Path $d $GameExe)) { return (Resolve-Path $d).Path }
    }
    return $null
}

$payload = Join-Path $PSScriptRoot 'payload'
if (-not (Test-Path (Join-Path $payload 'melvormods.dll'))) { Fail 'The zip was not fully extracted. Right-click it, choose Extract All, and run Install.bat from the extracted folder.' }
if (Get-Process -Name Melvor2 -ErrorAction SilentlyContinue) { Fail 'Close Melvor Idle 2 first, then run Install again.' }
Get-ChildItem -Recurse -File $PSScriptRoot | Unblock-File -ErrorAction SilentlyContinue   # files from a downloaded zip carry a "from the internet" mark

$game = Find-GameDir
if (-not $game) {
    Say "Melvor Idle 2 was not found in your Steam libraries.`n`nIn the next window, pick the folder that contains Melvor2.exe (usually ...\steamapps\common\Melvor Idle 2)." 'Warning'
    $dlg = New-Object System.Windows.Forms.FolderBrowserDialog
    $dlg.Description = 'Select the Melvor Idle 2 folder (the one that contains Melvor2.exe)'
    if ($dlg.ShowDialog() -ne 'OK') { exit 1 }
    if (-not (Test-Path (Join-Path $dlg.SelectedPath $GameExe))) { Fail "$GameExe is not in that folder." }
    $game = $dlg.SelectedPath
}

try {
    New-Item -ItemType Directory -Force $H | Out-Null
    foreach ($d in 'core', 'host') {
        if (Test-Path (Join-Path $H $d)) { Remove-Item -Recurse -Force (Join-Path $H $d) }
        Copy-Item -Recurse -Force (Join-Path $payload $d) (Join-Path $H $d)
    }
    foreach ($f in 'melvormods.dll', 'MelvorModsLauncher.exe') { Copy-Item -Force (Join-Path $payload $f) $H }
    New-Item -ItemType Directory -Force (Join-Path $H 'mods') | Out-Null
    foreach ($m in Get-ChildItem -Directory (Join-Path $payload 'mods')) {   # only the mods in this package; other folders in mods\ stay
        $dest = Join-Path $H "mods\$($m.Name)"
        if (Test-Path $dest) { Remove-Item -Recurse -Force $dest }
        Copy-Item -Recurse -Force $m.FullName $dest
    }
    [System.IO.File]::WriteAllText((Join-Path $H 'game.txt'), "$game`n")
    $ws = New-Object -ComObject WScript.Shell
    foreach ($l in $lnkStart, $lnkDesk) {
        $sc = $ws.CreateShortcut($l)
        $sc.TargetPath = Join-Path $H 'MelvorModsLauncher.exe'
        $sc.WorkingDirectory = $H
        $sc.IconLocation = (Join-Path $game $GameExe) + ',0'
        $sc.Description = 'Melvor Idle 2 with mods'
        $sc.Save()
    }
} catch {
    Fail "Install failed: $($_.Exception.Message)"
}
Say "Melvor Mods is installed.`n`nTo play with mods: start Steam, then open the 'Melvor Mods' shortcut on your Desktop (the Steam Play button starts the game without mods).`n`nIn the game, open the Mods menu from the toolbar."
