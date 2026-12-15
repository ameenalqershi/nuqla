# Deployment health gate — REL-01

Run after the migration job and candidate deployment, before directing traffic:

    python3 infra/release/health_gate.py https://candidate.example.com --timeout 5

Exit 0 requires all three existing health routes to return their expected status and payload. Exit 1 means stop the rollout and investigate; do not promote an unhealthy candidate. The probe uses verified HTTPS by default, permits HTTP only for loopback, does not follow redirects or log response bodies, and limits response size. Run from a trusted deployment runner against the candidate origin, not a load balancer that could answer from an older release. Timeout is a socket-operation timeout, not an overall rollout deadline; the orchestrator should enforce its own deadline.

Tests (Python 3 standard library, real loopback HTTP):

    cd infra/release
    python3 -B -m unittest -v test_health_gate

This is a health gate only. It does not prove migration compatibility, backup/restore, product readiness, provider readiness, or correct candidate identity. Those gates, observability, rollout/rollback procedures, production container qualification, and store compliance remain open under #31. Do not use this script alone to approve a production release.

## Isolated logical recovery drill

Run only on an isolated disposable PostgreSQL instance with a private Unix socket, using a role allowed to create test databases. The source must be a quiescent migrated NUQLA test database (no live application writes); the distinct target must not exist. Both names must end in `_test`. Example:

    python3 infra/release/recovery_drill.py --socket /path/to/private/socket --port 55432 --user drill --source nuqla_source_test --target nuqla_restore_test

The tool dumps into a private temporary directory, creates a new database, restores in one transaction, compares EF migration IDs from the configured `foundation.__ef_migrations` table and removes the temporary archive. It never drops or overwrites a database, including on failure; inspect and remove a failed test target manually. The script is not a production backup tool: it does not retain archives, reproduce global roles or privileges, verify every business record, or prove RPO/RTO. A successful run needs additional application-level qualification. PostgreSQL 17 remains the release target.

Integration test (real PostgreSQL; use a dedicated test socket and role):

    cd infra/release
    NUQLA_DRILL_SOCKET=/path/to/private/socket NUQLA_DRILL_PORT=55432 NUQLA_DRILL_USER=drill python3 -B -m unittest -v test_recovery_drill

To additionally qualify a quiescent database created by NUQLA migrations, set
`NUQLA_DRILL_SOURCE=nuqla_source_test` alongside those variables. This test compares
all application table names, row counts and sorted canonical JSON row digests
before and after restore, and checks that the source did not change. It creates
and removes only its randomly named test target. Without this variable that
additional test is explicitly skipped; a fixture-only pass is not application
recovery evidence. The test uses memory proportional to table contents and is
intended for bounded disposable test databases, not production volumes.
