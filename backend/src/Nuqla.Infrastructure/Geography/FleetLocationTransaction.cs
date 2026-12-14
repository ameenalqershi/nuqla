using Microsoft.EntityFrameworkCore;
using Nuqla.Application.Geography;
using Nuqla.Infrastructure.Fleet;
using Nuqla.Infrastructure.Persistence;

namespace Nuqla.Infrastructure.Geography;

public sealed class PostgresFleetLocationTransaction(NuqlaDbContext db) : IFleetLocationTransaction
{
    public async Task AcquireCaptainAsync(Guid captainId, CancellationToken ct)
    {
        if (captainId == Guid.Empty) throw new ArgumentException("Captain identity is required.");
        await new EfFleetDutyStore(db).RequireDispatchTransactionAsync(ct);
        var key = TrackingTransaction.LockKey(captainId);
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({key},0))", ct);
        await new TrackingRepository(db).RequireWriteTransactionAsync(captainId, ct);
    }
}
