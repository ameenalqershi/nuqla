# Deployment health gate — REL-01

Run after the migration job and candidate deployment, before directing traffic:

    python3 infra/release/health_gate.py https://candidate.example.com --timeout 5

Exit 0 requires all three existing health routes to return their expected status and payload. Exit 1 means stop the rollout and investigate; do not promote an unhealthy candidate. The probe uses verified HTTPS by default, permits HTTP only for loopback, does not follow redirects or log response bodies, and limits response size. Run from a trusted deployment runner against the candidate origin, not a load balancer that could answer from an older release. Timeout is a socket-operation timeout, not an overall rollout deadline; the orchestrator should enforce its own deadline.

Tests (Python 3 standard library, real loopback HTTP):

    cd infra/release
    python3 -B -m unittest -v test_health_gate

This is a health gate only. It does not prove migration compatibility, backup/restore, product readiness, provider readiness, or correct candidate identity. Those gates, observability, rollout/rollback procedures, production container qualification, and store compliance remain open under #31. Do not use this script alone to approve a production release.
