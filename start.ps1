# Starts the DEV instance of D3skPaste from this checkout (identity "dev", port 4871, settings in
# config.local/ unless D3SKPASTE_CONFIG_LOCAL is set). Runs in the foreground until the app quits.
# An already running dev app is stopped first; the installed app (port 4870) is never touched.
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
Set-Location $root
$envFile = Join-Path $root '.env'
if (Test-Path -LiteralPath $envFile) {
    foreach ($line in Get-Content -LiteralPath $envFile) {
        if ($line -match '^\s*([A-Za-z_][A-Za-z0-9_]*)=(.*)$') { Set-Item -Path "Env:$($Matches[1])" -Value $Matches[2].Trim('"') }
    }
}

foreach ($tool in 'dotnet', 'node', 'npm') {
    if (-not (Get-Command $tool -ErrorAction SilentlyContinue)) { throw "$tool is required and was not found on PATH. See README.md, section Build." }
}

& (Join-Path $root 'stop.ps1')
if ($LASTEXITCODE -ne 0) {
    & (Join-Path $root 'kill.ps1')
    if ($LASTEXITCODE -ne 0) { throw 'kill.ps1 failed: the dev app is still running.' }
}

if (-not ((Test-Path 'dist/web/index.html') -and (Test-Path 'dist/extension/dev/manifest.json'))) {
    foreach ($dir in 'web', 'extension') {
        Push-Location $dir
        try {
            if (-not (Test-Path 'node_modules')) { npm ci; if ($LASTEXITCODE) { throw "npm ci failed in $dir" } }
            if ($dir -eq 'extension') { $env:D3SKPASTE_EXT_VARIANT = 'dev' }
            npm run build
            if ($LASTEXITCODE) { throw "npm run build failed in $dir" }
        } finally { Pop-Location }
    }
}

# The private updater feed needs a read token; a public checkout has no updater and skips this.
$sdkEnv = Join-Path $root 'packaging/sdk-env.ps1'
if ((Test-Path 'updater') -and (Test-Path $sdkEnv)) {
    . $sdkEnv
    if ((Test-D3skUsesPrivatePackages $root) -and -not (Get-D3skPackagesCredentials)) { throw 'No credential for the private updater feed. See .env.example.' }
}

dotnet build src/D3skPaste.App --nologo -v q
if ($LASTEXITCODE) { throw 'dotnet build failed.' }
$exe = [IO.Path]::GetFullPath((Join-Path $root 'src/D3skPaste.App/bin/Debug/net10.0/D3skPaste.exe'))
Write-Host 'Starting the dev app on http://127.0.0.1:4871 (stop with stop.ps1).'
Start-Process -FilePath $exe -Wait
