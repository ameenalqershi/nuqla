using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Nuqla.Application.Geography;
using Nuqla.Infrastructure.Persistence;

namespace Nuqla.Infrastructure.Geography;

public sealed class PostgresZoneCatalogReadFence(NuqlaDbContext db) : IZoneCatalogReadFence
{
    public async Task RequireAsync(CancellationToken ct)
    {
        if (db.Database.CurrentTransaction is not { } transaction ||
            transaction.GetDbTransaction().IsolationLevel != IsolationLevel.ReadCommitted)
            throw new InvalidOperationException("Zone evidence requires a caller-owned READ COMMITTED transaction.");

        var key = ZoneCatalogTransaction.LockKey;
        var held = await db.Database.SqlQuery<bool>($"""
            SELECT EXISTS (
                SELECT 1 FROM pg_locks
                WHERE locktype = 'advisory' AND pid = pg_backend_pid()
                  AND database = (SELECT oid FROM pg_database WHERE datname = current_database())
                  AND granted AND mode = 'ExclusiveLock' AND objsubid = 1
                  AND classid::bigint = ((hashtextextended({key},0) >> 32) & 4294967295)
                  AND objid::bigint = (hashtextextended({key},0) & 4294967295)
            ) AS "Value"
            """).SingleAsync(ct);
        if (!held) throw new InvalidOperationException("The geography zone catalog lock must already be held.");

        if (db.ChangeTracker.Entries<ServiceZoneRow>().Any(e =>
            e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted))
            throw new InvalidOperationException("Do not stage zone writes in a dependent evidence transaction.");

        // SHARE conflicts with ROW EXCLUSIVE (INSERT/UPDATE/DELETE), protecting
        // even legacy or maintenance writers that do not use the advisory key.
        // A fresh READ COMMITTED scan follows lock acquisition. This fence is
        // held to transaction end, not only until the evidence query completes.
        await db.Database.ExecuteSqlRawAsync("LOCK TABLE geography.service_zones IN SHARE MODE", ct);
    }
}
