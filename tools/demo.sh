#!/usr/bin/env bash
# A large demo database made by the real API, and that API served on top of it. See docs/DEMO.ar.md.
# Needs: dotnet, python3, curl, and NUQLA_DEMO_POSTGRES: a connection string whose database name ends in _demo.
# "build" drops and recreates that database, and only a database with such a name.
# Usage: tools/demo.sh build [--days 30] [--captains 60] [--riders 260] [--trips 90]
#        tools/demo.sh serve [--port 5080]
#        tools/demo.sh sms +967701000000        the last message this phone received
#        tools/demo.sh code owner@nuqla.demo    password and current authenticator code of a staff member
set -euo pipefail
root="$(cd "$(dirname "$0")/.." && pwd)"
folder="${NUQLA_DEMO_FOLDER:-$HOME/.nuqla-demo}"
action="${1:-}"; [ $# -gt 0 ] && shift
case "$action" in
  build|serve)
    : "${NUQLA_DEMO_POSTGRES:?Set NUQLA_DEMO_POSTGRES}"
    dotnet build "$root/backend/tests/Nuqla.LiveHost" --configuration Release --verbosity quiet --nologo
    umask 077 # the folder holds the demo passwords
    exec dotnet "$root/backend/tests/Nuqla.LiveHost/bin/Release/net10.0/Nuqla.LiveHost.dll" demo "$action" "$root" "$folder" "$@" ;;
  sms)
    curl --silent --show-error --fail "$(cat "$folder/messages.txt")${1:?phone}"; echo ;;
  code)
    python3 -I - "$folder/people.json" "${1:?email}" <<'PY'
import base64, hashlib, hmac, json, struct, sys, time
person = next((p for p in json.load(open(sys.argv[1], encoding="utf-8"))["Staff"] if p["Email"] == sys.argv[2]), None)
if person is None: sys.exit("No such staff member in this demo.")
secret = person["TotpSecret"]
key = base64.b32decode(secret + "=" * (-len(secret) % 8))
mac = hmac.new(key, struct.pack(">Q", int(time.time()) // 30), hashlib.sha1).digest()
at = mac[-1] & 15
print(person["Name"], person["Role"], person["City"], sep=" | ")
print("password:", person["Password"])
print("code:    ", f"{(struct.unpack('>I', mac[at:at + 4])[0] & 0x7FFFFFFF) % 1000000:06d}")
PY
    ;;
  *) sed -n '2,9p' "$0"; exit 2 ;;
esac
