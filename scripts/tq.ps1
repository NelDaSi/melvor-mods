# Windows counterpart of tq.sh: drive the Task Queue mod in the running game (dev/test).
# Each argument is one command, see mods\TaskQueue\Dev.cs
$H = if ($env:MELVOR_MODS_HOME) { $env:MELVOR_MODS_HOME } else { Join-Path $env:USERPROFILE 'melvor-mods-runtime' }
$C = Join-Path $H 'control'
New-Item -ItemType Directory -Force $C | Out-Null
$res = Join-Path $C 'tq-result.txt'
Remove-Item -Force $res -ErrorAction SilentlyContinue
[System.IO.File]::WriteAllText((Join-Path $C 'tq.txt.tmp'), (($args -join "`n") + "`n"))
Move-Item -Force (Join-Path $C 'tq.txt.tmp') (Join-Path $C 'tq.txt')
for ($i = 0; $i -lt 100; $i++) {
    if ((Test-Path $res) -and (Select-String -Quiet -Path $res -Pattern '^done')) { Get-Content $res; exit 0 }
    Start-Sleep -Milliseconds 200
}
[Console]::Error.WriteLine('no response'); exit 1
