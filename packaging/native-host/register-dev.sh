#!/usr/bin/env bash
# Registers the DEV native host for a source run on macOS (per-user manifests for Chrome, Edge, Brave).
# Usage: register-dev.sh <path to D3skPaste.NativeHost> [--remove]
# The names come from extension/src/background/host.ts, so they equal Identity.cs.
set -euo pipefail
exe="${1:?usage: register-dev.sh <host executable> [--remove]}"
root="$(cd "$(dirname "$0")/../.." && pwd)"
ts="$root/extension/src/background/host.ts"
id="$(sed -n "s/.*DEV_ID = '\([^']*\)'.*/\1/p" "$ts")"
name="$(sed -n "s/.*DEV_HOST = '\([^']*\)'.*/\1/p" "$ts")"
[ -n "$id" ] && [ -n "$name" ] || { echo "DEV_ID / DEV_HOST not found in $ts" >&2; exit 1; }
exe="$(cd "$(dirname "$exe")" && pwd)/$(basename "$exe")"
for browser in "Google/Chrome" "Microsoft Edge" "BraveSoftware/Brave-Browser"; do
  dir="$HOME/Library/Application Support/$browser/NativeMessagingHosts"
  if [ "${2:-}" = "--remove" ]; then rm -f "$dir/$name.json"; continue; fi
  mkdir -p "$dir"
  printf '{\n  "name": "%s",\n  "description": "D3SKPASTE dev native host",\n  "path": "%s",\n  "type": "stdio",\n  "allowed_origins": [\n    "chrome-extension://%s/"\n  ]\n}\n' \
    "$name" "$exe" "$id" > "$dir/$name.json"
done
