#!/usr/bin/env bash
# Brings the owner's test server up to the newest "Test builds" run that passed on main.
# Run by nuqla-update.timer. It only reads from GitHub (gh, signed in on the server); GitHub
# never reaches into the server. A build that does not answer its health check is rolled back.
set -euo pipefail
repo="${NUQLA_REPO:-ameenalqershi/nuqla}"
live=/opt/nuqla-demo
exec 9>/run/nuqla-update.lock; flock -n 9 || exit 0

read -r run sha < <(gh run list -R "$repo" --workflow test-apk.yml --branch main --status success --limit 1 \
  --json databaseId,headSha -q '.[0] | "\(.databaseId) \(.headSha)"' 2>/dev/null || true) || true
[ -n "${run:-}" ] || exit 0
[ "$(cat "$live/DEPLOYED" 2>/dev/null || true)" = "$sha" ] && exit 0

work="$(mktemp -d /opt/nuqla-demo.next.XXXXXX)"
trap 'rm -rf "$work"' EXIT
gh run download "$run" -R "$repo" -n nuqla-demo-server -D "$work"
[ "$(cat "$work/DEPLOYED")" = "$sha" ] || { echo "build does not match $sha" >&2; exit 1; }

healthy() {
  for _ in $(seq 1 60); do
    curl -fsS -o /dev/null http://127.0.0.1:5080/api/v1/health && return 0
    sleep 5
  done
  return 1
}

rm -rf "$live.previous"
mv "$live" "$live.previous"
mv "$work" "$live"; trap - EXIT
systemctl restart nuqla-demo
if healthy; then
  echo "test server now at ${sha:0:7}"
else
  echo "test server at ${sha:0:7} did not answer; back to the previous build" >&2
  rm -rf "$live.failed"; mv "$live" "$live.failed"; mv "$live.previous" "$live"
  systemctl restart nuqla-demo
  exit 1
fi
