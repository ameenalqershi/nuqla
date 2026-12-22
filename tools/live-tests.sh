#!/usr/bin/env bash
# Runs the three apps, with their original screens, against the real API and a real PostgreSQL.
# Needs: dotnet, flutter, and NUQLA_TEST_POSTGRES (a server whose named database ends in _test).
# Usage: tools/live-tests.sh [arguments for flutter test] [FILE_test.dart ...]
# CI runs one file per runner, side by side (docs/quality/live-tests.ar.md); with no file it runs them all here.
# Every test file gets a new server and database, so none meets the people and trips of another.
set -euo pipefail
root="$(cd "$(dirname "$0")/.." && pwd)"
: "${NUQLA_TEST_POSTGRES:?Set NUQLA_TEST_POSTGRES}"
work="$(mktemp -d)"
host=""
stop_host() {
  if [ -n "$host" ]; then kill "$host" 2>/dev/null || true; wait "$host" 2>/dev/null || true; host=""; fi
}
trap 'stop_host; rm -rf "$work"' EXIT
export NUQLA_LIVE="$work/ready.json"
log="${NUQLA_LIVE_LOG:-$work/api.log}"
: > "$log"
start_host() {
  rm -f "$NUQLA_LIVE"
  dotnet "$root/backend/tests/Nuqla.LiveHost/bin/Release/net10.0/Nuqla.LiveHost.dll" "$root" "$NUQLA_LIVE" >> "$log" 2>&1 &
  host=$!
  for _ in $(seq 1 240); do
    [ -f "$NUQLA_LIVE" ] && return
    kill -0 "$host" 2>/dev/null || { tail -n 40 "$log"; echo "The API did not start."; exit 1; }
    sleep 0.5
  done
  tail -n 40 "$log"; echo "The API did not become ready."; exit 1
}

files=() options=()
for argument in "$@"; do
  case "$argument" in *_test.dart) files+=("$argument") ;; *) options+=("$argument") ;; esac
done
# CI restores the host already built for these exact backend sources (see .github/workflows/ci.yml).
if [ "${NUQLA_LIVE_PREBUILT:-}" = 1 ] && [ -f "$root/backend/tests/Nuqla.LiveHost/bin/Release/net10.0/Nuqla.LiveHost.dll" ]; then
  echo "The live host was built for these sources already."
else
  dotnet build "$root/backend/tests/Nuqla.LiveHost" --configuration Release --verbosity quiet --nologo
fi
cd "$root/packages/nuqla_live_tests"
all=0
[ ${#files[@]} -gt 0 ] || { files=(test/*_test.dart); all=1; }
flutter pub get > /dev/null
# What each test did on each screen, for tools/verify-live-screens.mjs. A run of every file starts it afresh.
export NUQLA_LIVE_COVERAGE="${NUQLA_LIVE_COVERAGE:-$root/build/live-coverage.jsonl}"
mkdir -p "$(dirname "$NUQLA_LIVE_COVERAGE")"
if [ "$all" = 1 ]; then : > "$NUQLA_LIVE_COVERAGE"; fi
failed=0
for file in "${files[@]}"; do
  # A file that says so on its first line gets the trial payment provider; no other file does.
  if head -n 1 "$file" | grep -q '^// Live host: sandbox payments'; then export NUQLA_LIVE_PAYMENTS=sandbox; else unset NUQLA_LIVE_PAYMENTS; fi
  export NUQLA_LIVE_FILE="$(basename "$file")"
  start_host
  flutter test --concurrency=1 ${options[@]+"${options[@]}"} "$file" || failed=1
  stop_host
done
exit "$failed"
