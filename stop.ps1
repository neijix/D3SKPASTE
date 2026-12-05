# Stops the DEV instance of D3skPaste (identity "dev", port 4871) by asking it to quit: `D3skPaste --quit`
# of this checkout's build. Never touches an installed D3skPaste (identity "installed", port 4870).
# Exit 0 when the app quit or was not running, 1 when it refused or is still up after the wait.
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$exe = [IO.Path]::GetFullPath((Join-Path $root 'src/D3skPaste.App/bin/Debug/net10.0/D3skPaste.exe'))
if (-not (Test-Path -LiteralPath $exe)) { Write-Host 'The dev build does not exist: nothing to stop.'; exit 0 }

$code = (Start-Process -FilePath $exe -ArgumentList '--quit' -Wait -PassThru).ExitCode
if ($code -eq 1) { Write-Host 'The dev app was not running.'; exit 0 }
if ($code -eq 2) { Write-Host 'The dev app refused to quit. Use kill.ps1.'; exit 1 }

for ($i = 0; $i -lt 50; $i++) {
    $running = Get-Process -Name D3skPaste -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $exe }
    if (-not $running) { Write-Host 'The dev app stopped.'; exit 0 }
    Start-Sleep -Milliseconds 200
}
Write-Host 'The dev app is still running after 10 s. Use kill.ps1.'
exit 1
