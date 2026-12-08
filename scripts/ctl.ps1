# Windows counterpart of ctl.sh: send commands to the running game's control channel and print the result.
#   ctl.ps1 reload             reload all mods from %USERPROFILE%\melvor-mods-runtime\mods
#   ctl.ps1 reload task-queue  reload one mod
#   ctl.ps1 screenshot | mods | windows | "toggle task-queue/Task Queue"
# Several commands: ctl.ps1 reload screenshot
$H = if ($env:MELVOR_MODS_HOME) { $env:MELVOR_MODS_HOME } else { Join-Path $env:USERPROFILE 'melvor-mods-runtime' }
$C = Join-Path $H 'control'
New-Item -ItemType Directory -Force $C | Out-Null
$res = Join-Path $C 'result.txt'
Remove-Item -Force $res -ErrorAction SilentlyContinue
[System.IO.File]::WriteAllText((Join-Path $C 'cmd.txt.tmp'), (($args -join "`n") + "`n"))
Move-Item -Force (Join-Path $C 'cmd.txt.tmp') (Join-Path $C 'cmd.txt')
for ($i = 0; $i -lt 100; $i++) {
    if ((Test-Path $res) -and (Select-String -Quiet -Path $res -Pattern '^done ')) { Get-Content $res; exit 0 }
    Start-Sleep -Milliseconds 200
}
[Console]::Error.WriteLine('no response from the game in 20s (is it running via Melvor Mods, with a host that has the control channel?)')
exit 1
