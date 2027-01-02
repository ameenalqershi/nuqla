using Microsoft.EntityFrameworkCore;

namespace Nuqla.Infrastructure.Persistence;

/// <summary>Erases the answers of completed commands once they may no longer be given. Only the answer goes: the actor,
/// the operation, the key and the fingerprint of the request stay, because they are what stops an old request, a
/// payment above all, from being carried out again.</summary>
public sealed class IdempotencyRetention(NuqlaDbContext db, TimeProvider clock)
{
    public const int Step = 1_000;

    /// <summary>Erases one bounded step and returns its size. Several servers may run it at once: each takes rows
    /// that no other holds.</summary>
    public Task<int> EraseExpiredAsync(CancellationToken ct) => db.Database.ExecuteSqlInterpolatedAsync($"""
        WITH expired AS (
            SELECT actor_id, operation_id, request_key FROM foundation.idempotency_records
            WHERE expires_at <= {clock.GetUtcNow()} AND response_json <> 'null'::jsonb
            ORDER BY expires_at LIMIT {Step} FOR UPDATE SKIP LOCKED)
        UPDATE foundation.idempotency_records r SET response_json = 'null'::jsonb FROM expired e
        WHERE r.actor_id = e.actor_id AND r.operation_id = e.operation_id AND r.request_key = e.request_key
        """, ct);
}
