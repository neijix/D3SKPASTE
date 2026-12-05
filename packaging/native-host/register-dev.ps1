# Registers the DEV native host for a source run (per-user keys of Chrome, Edge and Brave, no admin).
# Usage: register-dev.ps1 -HostExe <path to D3skPaste.NativeHost.exe> [-Remove]
# The names come from extension/src/background/host.ts, so they equal Identity.cs. The installed
# host (io.d3skpaste.host) is never touched.
param([Parameter(Mandatory)][string]$HostExe, [switch]$Remove)
$ErrorActionPreference = 'Stop'
$root = Resolve-Path (Join-Path $PSScriptRoot '..\..')
$ts = Get-Content -Raw (Join-Path $root 'extension\src\background\host.ts')
$id = [regex]::Match($ts, "DEV_ID = '([^']+)'").Groups[1].Value
$name = [regex]::Match($ts, "DEV_HOST = '([^']+)'").Groups[1].Value
if (-not $id -or -not $name) { throw 'DEV_ID / DEV_HOST not found in extension/src/background/host.ts' }
$exe = Resolve-Path $HostExe
$manifest = Join-Path (Split-Path $exe) "$name.json"
$keys = 'Google\Chrome', 'Microsoft\Edge', 'BraveSoftware\Brave-Browser' | ForEach-Object { "HKCU:\Software\$_\NativeMessagingHosts\$name" }
if ($Remove) {
  $keys | ForEach-Object { Remove-Item -Path $_ -ErrorAction SilentlyContinue }
  Remove-Item -Path $manifest -ErrorAction SilentlyContinue
  return
}
$json = [ordered]@{
  name = $name; description = 'D3SKPASTE dev native host'; path = (Split-Path -Leaf $exe)
  type = 'stdio'; allowed_origins = @("chrome-extension://$id/")
} | ConvertTo-Json
[IO.File]::WriteAllText($manifest, $json + "`n", (New-Object Text.UTF8Encoding $false))
foreach ($k in $keys) { New-Item -Path $k -Force | Out-Null; Set-ItemProperty -Path $k -Name '(default)' -Value $manifest }
