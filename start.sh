#!/usr/bin/env bash
# Starts the DEV instance of D3skPaste from this checkout (identity "dev", port 4871, settings in
# config.local/ unless D3SKPASTE_CONFIG_LOCAL is set). Runs in the foreground until the app quits.
# An already running dev app is stopped first; the installed app (port 4870) is never touched.
set -euo pipefail
cd "$(dirname "$0")"
case "$(uname -s)" in MINGW* | MSYS* | CYGWIN*) exec powershell.exe -NoProfile -ExecutionPolicy Bypass -File ./start.ps1 ;; esac
export PATH="/opt/homebrew/bin:/usr/local/bin:$HOME/.dotnet:/usr/sbin:/usr/bin:/bin:${PATH}"
if [ -f .env ]; then set -a; . ./.env; set +a; fi

for tool in dotnet node npm; do
  command -v "$tool" >/dev/null 2>&1 || { echo "ERROR: $tool is required and was not found on PATH. See README.md, section Build." >&2; exit 1; }
done

./stop.sh || ./kill.sh

if [ ! -f dist/web/index.html ] || [ ! -f dist/extension/dev/manifest.json ]; then
  (cd web && { [ -d node_modules ] || npm ci; } && npm run build)
  (cd extension && { [ -d node_modules ] || npm ci; } && D3SKPASTE_EXT_VARIANT=dev npm run build)
fi

# The private updater feed needs a read token; a public checkout has no updater and skips this.
if [ -d updater ] && [ -f packaging/sdk-env.sh ]; then
  . packaging/sdk-env.sh
  if d3sk_uses_private_packages "$PWD"; then d3sk_packages_credentials || exit 1; fi
fi

dotnet build src/D3skPaste.App --nologo -v q
echo "Starting the dev app on http://127.0.0.1:4871 (stop with ./stop.sh)."
exec src/D3skPaste.App/bin/Debug/net10.0/D3skPaste
