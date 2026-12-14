"""Opt-in real PostgreSQL test. Requires a disposable server, not production."""
import os
import subprocess
import unittest
import uuid
from recovery_drill import drill

@unittest.skipUnless(os.getenv("NUQLA_DRILL_SOCKET"), "requires isolated PostgreSQL socket")
class RecoveryIntegration(unittest.TestCase):
    def test_restore_and_never_overwrite(self):
        socket = os.environ["NUQLA_DRILL_SOCKET"]
        port = int(os.environ["NUQLA_DRILL_PORT"])
        user = os.environ["NUQLA_DRILL_USER"]
        token = uuid.uuid4().hex[:12]
        source, target = f"source_{token}_test", f"target_{token}_test"
        common = ["--host", socket, "--port", str(port), "--username", user, "--no-password"]
        def run(program, *args):
            return subprocess.check_output([program, *common, *args], stderr=subprocess.PIPE, timeout=30)
        def sql(db, statement):
            return run("psql", "-X", "-At", "-v", "ON_ERROR_STOP=1", "-d", db, "-c", statement)
        run("createdb", "--maintenance-db", "postgres", source)
        try:
            sql(source, """CREATE TABLE "__EFMigrationsHistory" ("MigrationId" text PRIMARY KEY);
                INSERT INTO "__EFMigrationsHistory" VALUES ('20261215_Test');
                CREATE TABLE parent(id int PRIMARY KEY);
                CREATE TABLE child(id int PRIMARY KEY, parent_id int REFERENCES parent(id), value text);
                INSERT INTO parent VALUES (1);
                INSERT INTO child VALUES (1, 1, 'fixture');""")
            drill(socket, port, user, source, target)
            self.assertEqual(sql(target, "SELECT value FROM child WHERE id=1"), b"fixture\n")
            self.assertEqual(sql(target, "SELECT count(*) FROM parent"), b"1\n")
            with self.assertRaises(subprocess.CalledProcessError):
                sql(target, "INSERT INTO child VALUES (2, 999, 'invalid')")
            sql(target, "UPDATE child SET value='preserved' WHERE id=1")
            with self.assertRaises(RuntimeError):
                drill(socket, port, user, source, target)
            self.assertEqual(sql(target, "SELECT value FROM child WHERE id=1"), b"preserved\n")
            with self.assertRaises(ValueError):
                drill(socket, port, user, source, source)
            with self.assertRaises(ValueError):
                drill(socket, port, user, source, "nuqla")
        finally:
            for db in (target, source):
                run("dropdb", "--maintenance-db", "postgres", "--if-exists", db)

if __name__ == "__main__":
    unittest.main()
