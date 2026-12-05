#!/usr/bin/env bash
# Force-stops the DEV instance of D3skPaste: this checkout's build and its child processes, nothing else.
# The installed app (another folder) is never touched. A process holding port 4871 that is not this
# checkout's build is reported and left alone. Exit 0 when nothing is left (also when nothing ran).
set -euo pipefail
cd "$(dirname "$0")"
case "$(uname -s)" in MINGW* | MSYS* | CYGWIN*) exec powershell.exe -NoProfile -ExecutionPolicy Bypass -File ./kill.ps1 ;; esac
export PATH="/opt/homebrew/bin:/usr/local/bin:/usr/sbin:/usr/bin:/bin:${PATH}"

exe="$PWD/src/D3skPaste.App/bin/Debug/net10.0/D3skPaste"
port=4871

pids="$(pgrep -f "^$exe( |\$)" 2>/dev/null || true)"
if [ -z "$pids" ]; then echo "The dev app was not running."; fi
# Every descendant of a pid, deepest first (bash 3.2: no mapfile).
descendants() {
  local child
  for child in $(pgrep -P "$1" 2>/dev/null || true); do
    descendants "$child"
    echo "$child"
  done
}

for pid in $pids; do
  echo "Killing the dev app (pid $pid) and its processes."
  for child in $(descendants "$pid"); do kill -9 "$child" 2>/dev/null || true; done
  kill -9 "$pid" 2>/dev/null || true
done

left=0
holders="$(lsof -tiTCP:"$port" -sTCP:LISTEN 2>/dev/null || true)"
for pid in $holders; do
  sleep 0.5
  if kill -0 "$pid" 2>/dev/null; then
    echo "Port $port is held by pid $pid ($(ps -p "$pid" -o comm= 2>/dev/null || echo '?')), which is not the dev app: left alone."
    left=1
  fi
done
exit "$left"
