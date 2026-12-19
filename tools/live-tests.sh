#!/usr/bin/env bash
# Runs the three apps, with their original screens, against the real API and a real PostgreSQL.
# Needs: dotnet, flutter, and NUQLA_TEST_POSTGRES (a server whose named database ends in _test).
# Usage: tools/live-tests.sh [arguments for flutter test]
set -euo pipefail
root="$(cd "$(dirname "$0")/.." && pwd)"
: "${NUQLA_TEST_POSTGRES:?Set NUQLA_TEST_POSTGRES}"
work="$(mktemp -d)"
host=""
stop() {
  if [ -n "$host" ]; then kill "$host" 2>/dev/null || true; wait "$host" 2>/dev/null || true; fi
  rm -rf "$work"
}
trap stop EXIT
export NUQLA_LIVE="$work/ready.json"
log="${NUQLA_LIVE_LOG:-$work/api.log}"
dotnet build "$root/backend/tests/Nuqla.LiveHost" --configuration Release --verbosity quiet --nologo
dotnet "$root/backend/tests/Nuqla.LiveHost/bin/Release/net10.0/Nuqla.LiveHost.dll" "$root" "$NUQLA_LIVE" > "$log" 2>&1 &
host=$!
for _ in $(seq 1 240); do
  [ -f "$NUQLA_LIVE" ] && break
  kill -0 "$host" 2>/dev/null || { tail -n 40 "$log"; echo "The API did not start."; exit 1; }
  sleep 0.5
done
[ -f "$NUQLA_LIVE" ] || { tail -n 40 "$log"; echo "The API did not become ready."; exit 1; }
cd "$root/packages/nuqla_live_tests"
flutter pub get > /dev/null
# One phone network, one server: the files share both.
flutter test --concurrency=1 "$@"
