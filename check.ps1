# The gate, same steps as check.sh. Fast tier: restore, format, build (warnings are errors), xUnit
# tests without Tier=Slow, web/ and extension/ (install on a changed lockfile, typecheck, lint, test,
# build), generated-types drift, code-health. -Full adds Tier=Slow and every packaging/test-* script.
# A folder absent from the tree (updater, packaging, web, extension) is a skipped step with a notice.
param([switch]$Full)
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
$Root = $PSScriptRoot
if ($args -contains '--full') { $Full = $true }
elseif ($args.Count -gt 0) { [Console]::Error.WriteLine('usage: check.ps1 [--full]'); exit 2 }

function Step([string]$Name) { Write-Host "== $Name" }
function Skip([string]$Why) { Write-Host "-- skipped: $Why" }
function Fail([string]$Msg) { [Console]::Error.WriteLine($Msg); exit 1 }

# Run a native command; a non-zero exit stops the gate with that code.
function Run([string]$Exe, [string[]]$CmdArgs) {
    & $Exe @CmdArgs
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
}

# Optional, git-ignored local environment: KEY=VALUE lines (DOTNET_ROOT, build-token lookup).
$envFile = Join-Path $Root '.env'
if (Test-Path -LiteralPath $envFile) {
    foreach ($line in Get-Content -LiteralPath $envFile) {
        if ($line -match '^\s*([A-Za-z_][A-Za-z0-9_]*)=(.*)$') {
            $v = $Matches[2].Trim()
            if ($v.Length -ge 2 -and (($v[0] -eq '"' -and $v[-1] -eq '"') -or ($v[0] -eq "'" -and $v[-1] -eq "'"))) { $v = $v.Substring(1, $v.Length - 2) }
            Set-Item -Path "Env:$($Matches[1])" -Value $v
        }
    }
}

if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    if ($env:DOTNET_ROOT -and (Test-Path -LiteralPath (Join-Path $env:DOTNET_ROOT 'dotnet.exe'))) {
        $env:PATH = "$($env:DOTNET_ROOT)$([IO.Path]::PathSeparator)$($env:PATH)"
    } else {
        Fail 'ERROR: dotnet not found: install the .NET 10 SDK or set DOTNET_ROOT'
    }
}

$Sln = 'D3skPaste.slnx'

# The build token of the private D3sk.* source, only when the updater is in the tree.
if ((Test-Path -LiteralPath 'updater' -PathType Container) -and (Test-Path -LiteralPath 'packaging/sdk-env.ps1')) {
    . (Join-Path $Root 'packaging/sdk-env.ps1')
    if (Test-D3skUsesPrivatePackages $Root) {
        if (-not (Get-D3skPackagesCredentials)) { exit 1 }
    }
} elseif (Test-Path -LiteralPath 'updater' -PathType Container) {
    Skip 'build token (packaging/sdk-env.ps1 is missing)'
}

# Restore on its own first: `dotnet format` hides the restore error (NU1301, 401) behind "Restore operation failed".
Step 'restore'; Run dotnet @('restore', $Sln, '--nologo', '-v', 'q')
Step 'format';  Run dotnet @('format', $Sln, '--verify-no-changes', '--no-restore')
Step 'build';   Run dotnet @('build', $Sln, '-warnaserror', '--nologo', '-v', 'q', '--no-restore')

# A test silent for D3SKPASTE_TEST_TIMEOUT (default 10m) ends the run and fails the gate.
$timeout = if ($env:D3SKPASTE_TEST_TIMEOUT) { $env:D3SKPASTE_TEST_TIMEOUT } else { '10m' }
$testArgs = @('test', '--solution', $Sln, '--no-build', '--nologo', '--timeout', $timeout)
if (-not $Full) { $testArgs += @('--filter-not-trait', 'Tier=Slow') }
Step $(if ($Full) { 'test (full)' } else { 'test' })
Run dotnet $testArgs

function Get-Sha([string]$Path) { (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash.ToLowerInvariant() }

# npm ci only when node_modules is missing or the lockfile differs from the one last installed.
function Test-NpmPackage([string]$Dir) {
    if (-not (Test-Path -LiteralPath "$Dir/package.json")) { Skip "$Dir (not in the tree)"; return }
    if (-not (Get-Command npm -ErrorAction SilentlyContinue)) { Fail "ERROR: npm not found, needed for $Dir/" }
    $want = Get-Sha "$Dir/package-lock.json"
    $stamp = "$Dir/node_modules/.lock-sha256"
    if (-not (Test-Path -LiteralPath $stamp) -or ((Get-Content -LiteralPath $stamp -Raw).Trim() -ne $want)) {
        Step "${Dir}: npm ci"
        Push-Location $Dir
        try { Run npm @('ci', '--no-audit', '--no-fund') } finally { Pop-Location }
        [IO.File]::WriteAllText((Join-Path $Root $stamp), "$want`n")
    }
    foreach ($s in 'typecheck', 'lint', 'test', 'build') {
        Step "${Dir}: $s"
        Push-Location $Dir
        try { Run npm @('run', '--silent', $s) } finally { Pop-Location }
    }
}
Test-NpmPackage 'web'
Test-NpmPackage 'extension'

# Generated API types: regenerate from web/openapi.json and fail on a difference.
if (Test-Path -LiteralPath 'web/openapi.json') {
    Step 'web: gen:api drift'
    $types = 'web/src/api/schema.d.ts'
    $before = if (Test-Path -LiteralPath $types) { Get-Sha $types } else { 'absent' }
    Push-Location 'web'
    try { Run npm @('run', '--silent', 'gen:api') } finally { Pop-Location }
    $after = if (Test-Path -LiteralPath $types) { Get-Sha $types } else { 'absent' }
    if ($before -ne $after) { Fail "ERROR: $types differs from web/openapi.json: run 'npm run gen:api' in web/ and commit it" }
} else {
    Skip 'generated-types drift (no web/openapi.json)'
}

if ($Full) {
    if (Test-Path -LiteralPath 'packaging' -PathType Container) {
        $tests = @(Get-ChildItem -LiteralPath 'packaging' -Filter 'test-*.ps1' -File | Sort-Object Name)
        if ($tests.Count -eq 0) { Skip 'packaging/test-* (none in the tree)' }
        foreach ($t in $tests) {
            Step "packaging/$($t.Name)"
            & powershell.exe -NoProfile -ExecutionPolicy Bypass -File $t.FullName
            if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
        }
    } else {
        Skip 'packaging/test-* (no packaging folder)'
    }
}

Step 'code-health'
$ch = $null
foreach ($d in (Join-Path $HOME '.agents/skills'), (Join-Path $HOME '.claude/skills')) {
    $p = Join-Path $d 'code-health/scripts/code_health.py'
    if (Test-Path -LiteralPath $p) { $ch = $p; break }
}
if (-not $ch) { Skip 'code-health (skill not installed)' }
elseif (-not (Get-Command uv -ErrorAction SilentlyContinue)) { Skip 'code-health (uv not installed)' }
else { Run uv @('run', '-q', $ch, 'check') }

Write-Host 'check: ok'
