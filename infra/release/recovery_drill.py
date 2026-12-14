"""Exercise backup and restore against an isolated PostgreSQL test server."""
import argparse
import os
from pathlib import Path
import re
import subprocess
import sys
import tempfile

DB = re.compile(r"[a-z][a-z0-9_]{0,47}_test\Z")
MIGRATIONS = 'SELECT "MigrationId" FROM foundation.__ef_migrations ORDER BY "MigrationId"'

def drill(socket, port, user, source, target):
    # The drill intentionally supports only a private Unix-domain test socket.
    if not Path(socket).is_absolute() or not Path(socket).is_dir():
        raise ValueError("absolute test socket directory required")
    if not (1 <= port <= 65535 and DB.fullmatch(source) and DB.fullmatch(target) and source != target):
        raise ValueError("distinct *_test database names and valid port required")
    if not re.fullmatch(r"[a-zA-Z_][a-zA-Z0-9_]{0,62}", user):
        raise ValueError("invalid test role")
    # Do not inherit libpq service, host, database, or session overrides.
    env = {k: v for k, v in os.environ.items() if not k.startswith("PG")}
    env["PGCONNECT_TIMEOUT"] = "5"
    env["PGPASSFILE"] = os.devnull
    common = ["--host", socket, "--port", str(port), "--username", user, "--no-password"]

    def run(program, *args):
        result = subprocess.run([program, *common, *args], env=env, stdout=subprocess.PIPE,
                                stderr=subprocess.PIPE, timeout=180, check=False)
        if result.returncode:
            raise RuntimeError(f"{program} failed (exit {result.returncode})")
        return result.stdout

    def migrations(database):
        data = run("psql", "--no-psqlrc", "--tuples-only", "--no-align",
                   "--set", "ON_ERROR_STOP=1", "--dbname", database, "--command", MIGRATIONS)
        if not data.strip():
            raise RuntimeError("empty EF migration history")
        return data

    before = migrations(source)
    with tempfile.TemporaryDirectory(prefix="nuqla-recovery-") as work:
        archive = Path(work) / "database.dump"
        run("pg_dump", "--format=custom", "--file", str(archive), "--dbname", source)
        if not archive.is_file() or archive.stat().st_size == 0:
            raise RuntimeError("empty backup")
        # Atomic create: an existing database causes failure, never overwrite or drop it.
        run("createdb", "--maintenance-db", "postgres", "--template", "template0", target)
        run("pg_restore", "--exit-on-error", "--single-transaction", "--no-owner",
            "--no-privileges", "--dbname", target, str(archive))
        if before != migrations(target):
            raise RuntimeError("restored migration history mismatch")

def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument("--socket", required=True)
    p.add_argument("--port", required=True, type=int)
    p.add_argument("--user", required=True)
    p.add_argument("--source", required=True)
    p.add_argument("--target", required=True)
    args = p.parse_args()
    try:
        drill(**vars(args))
    except (ValueError, OSError, subprocess.SubprocessError, RuntimeError) as exc:
        # No database contents, credentials or subprocess stderr in logs.
        print("Recovery drill FAILED (" + type(exc).__name__ + ")", file=sys.stderr)
        return 1
    print("Recovery drill PASSED (migration history restored; not production readiness)")
    return 0

if __name__ == "__main__":
    sys.exit(main())
