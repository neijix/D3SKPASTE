#!/usr/bin/env bash
# The gate. Fast tier: restore, format, build (warnings are errors), xUnit tests without Tier=Slow,
# web/ and extension/ (install on a changed lockfile, typecheck, lint, test, build), generated-types
# drift, code-health. --full adds Tier=Slow and every packaging/test-* script.
# A folder absent from the tree (updater, packaging, web, extension) is a skipped step with a notice.
set -euo pipefail
cd "$(dirname "$0")"
ROOT="$PWD"

FULL=0
for a in "$@"; do
  case "$a" in
    --full) FULL=1 ;;
    *) echo "usage: check.sh [--full]" >&2; exit 2 ;;
  esac
done

step() { echo "== $1"; }
skip() { echo "-- skipped: $1"; }

# Optional, git-ignored local environment: DOTNET_ROOT, DOTNET_CLI_HOME, NUGET_PACKAGES, build-token lookup.
if [ -f "$ROOT/.env" ]; then
  set -a
  # shellcheck disable=SC1091
  . "$ROOT/.env"
  set +a
fi

if ! command -v dotnet >/dev/null 2>&1; then
  if [ -n "${DOTNET_ROOT:-}" ] && [ -x "$DOTNET_ROOT/dotnet" ]; then
    export PATH="$DOTNET_ROOT:$PATH"
  else
    echo "ERROR: dotnet not found: install the .NET 10 SDK or set DOTNET_ROOT" >&2
    exit 1
  fi
fi

SLN=D3skPaste.slnx

# The build token of the private D3sk.* source, only when the updater is in the tree.
if [ -d updater ] && [ -f packaging/sdk-env.sh ]; then
  # shellcheck disable=SC1091
  . packaging/sdk-env.sh
  if d3sk_uses_private_packages "$ROOT"; then d3sk_packages_credentials || exit 1; fi
elif [ -d updater ]; then
  skip "build token (packaging/sdk-env.sh is missing)"
fi

# Restore on its own first: `dotnet format` hides the restore error (NU1301, 401) behind "Restore operation failed".
step restore;  dotnet restore "$SLN" --nologo -v q
step format;   dotnet format "$SLN" --verify-no-changes --no-restore
step build;    dotnet build "$SLN" -warnaserror --nologo -v q --no-restore

# A test silent for D3SKPASTE_TEST_TIMEOUT (default 10m) ends the run and fails the gate.
FILTER=(--filter-not-trait "Tier=Slow")
[ "$FULL" != 1 ] || FILTER=()
step "test$([ "$FULL" = 1 ] && echo ' (full)' || true)"
dotnet test --solution "$SLN" --no-build --nologo --timeout "${D3SKPASTE_TEST_TIMEOUT:-10m}" ${FILTER[@]+"${FILTER[@]}"}

sha() { if command -v sha256sum >/dev/null 2>&1; then sha256sum "$1"; else shasum -a 256 "$1"; fi | cut -d' ' -f1; }

# npm ci only when node_modules is missing or the lockfile differs from the one last installed.
npm_package() {
  local dir=$1 stamp want
  if [ ! -f "$dir/package.json" ]; then skip "$dir (not in the tree)"; return 0; fi
  if ! command -v npm >/dev/null 2>&1; then echo "ERROR: npm not found, needed for $dir/" >&2; return 1; fi
  want="$(sha "$dir/package-lock.json")"
  stamp="$dir/node_modules/.lock-sha256"
  if [ ! -f "$stamp" ] || [ "$(cat "$stamp")" != "$want" ]; then
    step "$dir: npm ci"
    (cd "$dir" && npm ci --no-audit --no-fund)
    echo "$want" > "$stamp"
  fi
  local s
  for s in typecheck lint test build; do
    step "$dir: $s"
    (cd "$dir" && npm run --silent "$s")
  done
}
npm_package web
npm_package extension

# Generated API types: regenerate from web/openapi.json and fail on a difference.
if [ -f web/openapi.json ]; then
  step "web: gen:api drift"
  types=web/src/api/schema.d.ts
  before="absent"; [ ! -f "$types" ] || before="$(sha "$types")"
  (cd web && npm run --silent gen:api)
  after="absent"; [ ! -f "$types" ] || after="$(sha "$types")"
  if [ "$before" != "$after" ]; then
    echo "ERROR: $types differs from web/openapi.json: run 'npm run gen:api' in web/ and commit it" >&2
    exit 1
  fi
else
  skip "generated-types drift (no web/openapi.json)"
fi

if [ "$FULL" = 1 ]; then
  if [ -d packaging ]; then
    found=0
    for t in packaging/test-*.sh; do
      [ -f "$t" ] || continue
      found=1
      step "$t"
      bash "$t"
    done
    [ "$found" = 1 ] || skip "packaging/test-* (none in the tree)"
  else
    skip "packaging/test-* (no packaging folder)"
  fi
fi

step code-health
CH=""
for d in "$HOME/.agents/skills" "$HOME/.claude/skills"; do
  [ -f "$d/code-health/scripts/code_health.py" ] && { CH="$d/code-health/scripts/code_health.py"; break; }
done
if [ -z "$CH" ]; then skip "code-health (skill not installed)"
elif ! command -v uv >/dev/null 2>&1; then skip "code-health (uv not installed)"
else uv run -q "$CH" check; fi

echo "check: ok"
