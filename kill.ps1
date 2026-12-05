# Force-stops the DEV instance of D3skPaste: this checkout's build and its process tree, nothing else.
# The installed app (another folder) is never touched. A process holding port 4871 that is not this
# checkout's build is reported and left alone. Exit 0 when nothing is left (also when nothing ran).
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$exe = [IO.Path]::GetFullPath((Join-Path $root 'src/D3skPaste.App/bin/Debug/net10.0/D3skPaste.exe'))
$port = 4871

$dev = @(Get-Process -Name D3skPaste -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $exe })
foreach ($p in $dev) {
    Write-Host "Killing the dev app (pid $($p.Id)) and its processes."
    & taskkill.exe /PID $p.Id /T /F | Out-Null
}

$holders = @(Get-NetTCPConnection -LocalPort $port -State Listen -ErrorAction SilentlyContinue | Select-Object -ExpandProperty OwningProcess -Unique)
$left = 0
foreach ($id in $holders) {
    $p = Get-Process -Id $id -ErrorAction SilentlyContinue
    if ($p -and $p.Path -eq $exe) { Start-Sleep -Milliseconds 500; $p = Get-Process -Id $id -ErrorAction SilentlyContinue }
    if ($p) { Write-Host "Port $port is held by pid $id ($($p.ProcessName)), which is not the dev app: left alone."; $left++ }
}
if (-not $dev) { Write-Host 'The dev app was not running.' }
exit ([int]($left -gt 0))
