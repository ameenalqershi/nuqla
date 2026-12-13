# Persistence foundation (FND-01 partial)
EF Core 10 + Npgsql provider. PostgreSQL 17 for development/CI. The initial migration creates foundation.outbox_messages and foundation.idempotency_records. These are infrastructure storage primitives, not an active event publisher or complete idempotency middleware. Business state and its outbox/command record must commit atomically in subsequent features.
- Outbox: durable UUID event identity, JSON object payload, UTC occurrence, unpublished index.
- Idempotency: composite unique actor/operation/key, SHA-256 hash, successful HTTP status, JSON response, creation/expiry and index. Never store OTP/session credentials or unredacted sensitive payloads; individual command policies must define safe replay and TTL. Expiry cleanup and canonical request hashing are future work.
- Migrations: generated and checked in with model snapshot. Apply explicitly with a dedicated deployment credential; no runtime auto migration. Liveness is separate from DB readiness. PostgreSQL integration tests are mandatory in CI, conditional locally.
- Initial migration is additive only. Production rollback needs backup/restore and a separately reviewed forward migration; never run destructive Down blindly.
- Redis, PostGIS, outbox delivery and business tables are not yet provisioned.
