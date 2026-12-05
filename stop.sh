#!/usr/bin/env bash
# Stops the DEV instance of D3skPaste (identity "dev", port 4871) by asking it to quit: `D3skPaste --quit`
# of this checkout's build. Never touches an installed D3skPaste (identity "installed", port 4870).
# Exit 0 when the app quit or was not running, 1 when it refused or is still up after the wait.
set -euo pipefail
cd "$(dirname "$0")"
case "$(uname -s)" in MINGW* | MSYS* | CYGWIN*) exec powershell.exe -NoProfile -ExecutionPolicy Bypass -File ./stop.ps1 ;; esac
export PATH="/opt/homebrew/bin:/usr/local/bin:/usr/sbin:/usr/bin:/bin:${PATH}"

exe="$PWD/src/D3skPaste.App/bin/Debug/net10.0/D3skPaste"
if [ ! -x "$exe" ]; then echo "The dev build does not exist: nothing to stop."; exit 0; fi

code=0
"$exe" --quit || code=$?
if [ "$code" -eq 1 ]; then echo "The dev app was not running."; exit 0; fi
if [ "$code" -eq 2 ]; then echo "The dev app refused to quit. Use kill.sh."; exit 1; fi

for _ in $(seq 1 50); do
  if ! pgrep -f "^$exe( |\$)" >/dev/null 2>&1; then echo "The dev app stopped."; exit 0; fi
  sleep 0.2
done
echo "The dev app is still running after 10 s. Use kill.sh."
exit 1
