# Windows counterpart of deploy.sh: build everything and install into the runtime home (%USERPROFILE%\melvor-mods-runtime).
# Never touches the Steam install.
#   scripts\deploy.ps1            build + install
#   scripts\deploy.ps1 -Reload    same, then hot-reload the mods in the running game
# Needs the .NET 10 SDK and a C compiler: Visual Studio / Build Tools with "Desktop development with C++" (found with
# vswhere), or MinGW gcc on PATH. The game folder is found through Steam; override with $env:MELVOR_GAME_DIR.
param([switch]$Reload)
$ErrorActionPreference = 'Stop'
Set-Location (Split-Path -Parent $PSScriptRoot)

$H = if ($env:MELVOR_MODS_HOME) { $env:MELVOR_MODS_HOME } else { Join-Path $env:USERPROFILE 'melvor-mods-runtime' }
$GameExe = 'Melvor2.exe'
$DataSub = 'data_GamesByMalcs.Melvor2_windows_x86_64'

function Find-Dotnet {
    $c = Get-Command dotnet -ErrorAction SilentlyContinue
    if ($c) { return $c.Source }
    foreach ($p in @("$env:LOCALAPPDATA\Microsoft\dotnet\dotnet.exe", "$env:ProgramFiles\dotnet\dotnet.exe", "$env:USERPROFILE\.dotnet\dotnet.exe")) {
        if (Test-Path $p) { return $p }
    }
    throw 'dotnet (the .NET 10 SDK) not found.'
}

function Find-GameDir {
    if ($env:MELVOR_GAME_DIR) {
        if (Test-Path (Join-Path $env:MELVOR_GAME_DIR $GameExe)) { return $env:MELVOR_GAME_DIR }
        throw "MELVOR_GAME_DIR is set but has no $GameExe : $env:MELVOR_GAME_DIR"
    }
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
    throw 'Melvor Idle 2 not found in any Steam library. Set $env:MELVOR_GAME_DIR to the folder that holds Melvor2.exe.'
}

function Get-FileHashOrNull([string]$p) { if (Test-Path $p) { (Get-FileHash -Algorithm SHA256 $p).Hash } else { $null } }

# Copies files into a folder, replacing what is there. Returns $false if a file is in use (the running game holds it).
function Install-Files([string[]]$files, [string]$dest, [switch]$Clean) {
    $same = Test-Path $dest
    if ($same) {
        $have = @(Get-ChildItem $dest -File | ForEach-Object Name | Sort-Object)
        $want = @($files | ForEach-Object { Split-Path -Leaf $_ } | Sort-Object)
        if ($Clean -and (Compare-Object $have $want)) { $same = $false }
        foreach ($f in $files) { if ($same -and (Get-FileHashOrNull $f) -ne (Get-FileHashOrNull (Join-Path $dest (Split-Path -Leaf $f)))) { $same = $false } }
    }
    if ($same) { return $true }
    try {
        if ($Clean -and (Test-Path $dest)) { Remove-Item -Recurse -Force $dest }
        New-Item -ItemType Directory -Force $dest | Out-Null
        foreach ($f in $files) { Copy-Item -Force $f $dest }
        return $true
    } catch { return $false }
}

function Find-VcVars {
    $vswhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
    if (-not (Test-Path $vswhere)) { return $null }
    $vs = & $vswhere -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
    if (-not $vs) { return $null }
    $bat = Join-Path $vs 'VC\Auxiliary\Build\vcvars64.bat'
    if (Test-Path $bat) { return $bat } else { return $null }
}

# Compiles native\shim_win.c -> melvormods.dll and native\launcher_win.c -> MelvorModsLauncher.exe into $out.
function Build-Native([string]$out) {
    New-Item -ItemType Directory -Force $out | Out-Null
    $shim = (Resolve-Path 'native\shim_win.c').Path
    $launcher = (Resolve-Path 'native\launcher_win.c').Path
    $vcvars = Find-VcVars
    if ($vcvars) {
        # Static CRT (/MT): the DLL lives inside the game and the launcher runs on PCs without the VC++ redistributable.
        $cmd = Join-Path $out 'build.cmd'
        @(
            '@echo off',
            "call `"$vcvars`" >nul 2>&1 || exit /b 1",
            "cd /d `"$out`"",
            "cl /nologo /O1 /W3 /MT /LD `"$shim`" /Fe:melvormods.dll /link /NOLOGO || exit /b 1",
            "cl /nologo /O1 /W3 /MT `"$launcher`" /Fe:MelvorModsLauncher.exe /link /NOLOGO /SUBSYSTEM:WINDOWS user32.lib || exit /b 1"
        ) | Set-Content -Encoding ASCII $cmd
        # stderr of a native command is an error record in Windows PowerShell 5.1: merge it inside cmd instead
        $prev = $ErrorActionPreference; $ErrorActionPreference = 'Continue'
        $log = & cmd.exe /c "`"$cmd`" 2>&1"
        $ErrorActionPreference = $prev
        if ($LASTEXITCODE -ne 0) { $log | Write-Host; throw 'Native build (MSVC) failed.' }
        return
    }
    $gcc = Get-Command gcc -ErrorAction SilentlyContinue
    if ($gcc) {
        & gcc -O1 -shared -static -o (Join-Path $out 'melvormods.dll') $shim
        if ($LASTEXITCODE -ne 0) { throw 'Native build (gcc) failed.' }
        & gcc -O1 -municode -mwindows -static -o (Join-Path $out 'MelvorModsLauncher.exe') $launcher
        if ($LASTEXITCODE -ne 0) { throw 'Native build (gcc) failed.' }
        return
    }
    throw 'No C compiler found. Install Visual Studio Build Tools with "Desktop development with C++", or put MinGW gcc on PATH.'
}

# deployed.stamp = hash of the loader sources (src\, native\, build props), as deploy.sh does. The Host copies it to
# loaded.txt at startup, so we can tell whether the running game has the loader that is on disk.
function Get-Stamp {
    $files = @(Get-ChildItem -Recurse -File src, native | Where-Object { $_.Extension -in '.cs', '.csproj', '.c', '.props' -and $_.FullName -notmatch '\\(obj|bin)\\' })
    $files += Get-Item Directory.Build.props
    $root = (Get-Location).Path
    $lines = $files | ForEach-Object { "$((Get-FileHash -Algorithm SHA256 $_.FullName).Hash.ToLower())  $($_.FullName.Substring($root.Length + 1).Replace('\', '/'))" } | Sort-Object { $_.Substring(66) }
    $sha = [System.Security.Cryptography.SHA256]::Create()
    $bytes = $sha.ComputeHash([System.Text.Encoding]::UTF8.GetBytes(($lines -join "`n") + "`n"))
    return (-join ($bytes | ForEach-Object { $_.ToString('x2') })).Substring(0, 16)
}

$dotnet = Find-Dotnet
$gameDir = Find-GameDir
$gameData = if ($env:GameDataDir) { $env:GameDataDir } else { Join-Path $gameDir $DataSub }

$ErrorActionPreference = 'Continue'
$out = & $dotnet build -c Release -v q MelvorMods.slnx "-p:GameDataDir=$gameData" 2>&1
$ErrorActionPreference = 'Stop'
if ($LASTEXITCODE -ne 0) { $out | Select-String 'error' | ForEach-Object { $_.Line } | Sort-Object -Unique; Write-Host 'BUILD FAILED'; exit 1 }

$nativeOut = Join-Path ([System.IO.Path]::GetTempPath()) 'melvor-mods-native'
Build-Native $nativeOut

New-Item -ItemType Directory -Force $H | Out-Null
$running = [bool](Get-Process -Name Melvor2 -ErrorAction SilentlyContinue)
$newStamp = Get-Stamp
$loadedTxt = Join-Path $H 'loaded.txt'
$sameLoader = $running -and (Test-Path $loadedTxt) -and ((Get-Content -Raw $loadedTxt).Trim() -eq $newStamp)
$loaderOk = $true
# core\, host\ and melvormods.dll are in use while the game runs; mods are loaded from bytes and can always be replaced.
# Loader sources unchanged since the running game started: leave its files alone (compiled bytes can differ per build).
if (-not $sameLoader) {
$loaderOk = (Install-Files @('src\MelvorMods.Core\bin\Release\net10.0\MelvorMods.Core.dll') (Join-Path $H 'core') -Clean) -and $loaderOk
$loaderOk = (Install-Files @('src\MelvorMods.Host\bin\Release\net10.0\MelvorMods.Host.dll', 'src\MelvorMods.Host\bin\Release\net10.0\MelvorMods.Abstractions.dll') (Join-Path $H 'host') -Clean) -and $loaderOk
$loaderOk = (Install-Files @((Join-Path $nativeOut 'melvormods.dll'), (Join-Path $nativeOut 'MelvorModsLauncher.exe')) $H) -and $loaderOk
}

# every mods\<Dir> project: install its output into $H\mods\<id>\ (id from mod.json)
foreach ($d in Get-ChildItem -Directory mods) {
    $o = Join-Path $d.FullName 'bin\Release\net10.0'
    if (-not (Test-Path (Join-Path $o 'mod.json'))) { continue }
    $id = (Get-Content -Raw (Join-Path $o 'mod.json') | ConvertFrom-Json).id
    $files = @(Get-ChildItem (Join-Path $o '*.dll') | ForEach-Object FullName) + (Join-Path $o 'mod.json')
    if (-not (Install-Files $files (Join-Path $H "mods\$id") -Clean)) { Write-Host "could not replace mods\$id (a file is in use)"; exit 1 }
}

[System.IO.File]::WriteAllText((Join-Path $H 'game.txt'), "$gameDir`n")   # UTF-8 without BOM

# Start menu entry, so the game with mods can be started like any other program.
try {
    $lnk = Join-Path ([Environment]::GetFolderPath('Programs')) 'Melvor Mods.lnk'
    $sc = (New-Object -ComObject WScript.Shell).CreateShortcut($lnk)
    $sc.TargetPath = Join-Path $H 'MelvorModsLauncher.exe'
    $sc.WorkingDirectory = $H
    $sc.IconLocation = (Join-Path $gameDir $GameExe) + ',0'
    $sc.Description = 'Melvor Idle 2 with mods'
    $sc.Save()
} catch { Write-Host "could not create the Start menu shortcut: $($_.Exception.Message)" }

Write-Host "deployed to $H"

if ($loaderOk) { [System.IO.File]::WriteAllText((Join-Path $H 'deployed.stamp'), "$newStamp`n") }
else { Write-Host 'NOTE: the loader (core/host/shim) changed but the running game holds its files: quit the game and run deploy.ps1 again.' }

function Test-RestartNeeded {
    if (-not $running) { return $false }
    if (Test-Path $loadedTxt) { return ((Get-Content -Raw $loadedTxt).Trim() -ne $newStamp) }
    return $true   # the running Host predates the stamp
}
$restart = Test-RestartNeeded
if ($restart -and $loaderOk) { Write-Host 'NOTE: the running game has an older loader (core/host/shim): restart it to pick up the change.' }
if ($Reload) {
    if ($restart) { Write-Host 'the loader changed: a full game restart is needed; mods NOT reloaded.' }
    else { & (Join-Path $PSScriptRoot 'ctl.ps1') reload }
}
