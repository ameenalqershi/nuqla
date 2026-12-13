using Nuqla.Application.Common;
using Nuqla.Domain.Fleet;

namespace Nuqla.Application.Fleet;

public sealed record HomewardExpiryPage(int Scanned, int Cleared, Guid? NextCursor);

/// <summary>Opt-in privacy maintenance. Discovery contains only IDs; re-read
/// under the fleet lock before clearing an expired destination. Never clears
/// a renewed destination, changes availability, or requires approval.</summary>
public sealed class FleetHomewardExpiryBatch(IFleetDutyStore duties, IUnitOfWork work, TimeProvider clock)
{
    public async Task<HomewardExpiryPage> RunAsync(Guid? after, int limit, CancellationToken ct)
    {
        if (after == Guid.Empty || limit is < 1 or > 100)
            throw new ArgumentOutOfRangeException(nameof(limit));
        var ids = await duties.ExpiredHomewardIdsAsync(clock.GetUtcNow(), after, limit + 1, ct);
        var cleared = 0;
        foreach (var id in ids.Take(limit))
        {
            ct.ThrowIfCancellationRequested();
            await using var tx = await work.BeginAsync(FleetTransaction.LockKey, ct);
            await duties.RequireDispatchTransactionAsync(ct);
            var duty = await duties.ReadAsync(id, ct);
            var snapshot = duty.Snapshot;
            var now = clock.GetUtcNow();
            var expired = snapshot.State == DutyState.Online &&
                snapshot.Homeward is { } home && home.Until <= now;
            if (expired)
            {
                duty.SetHomeward(snapshot.Version, null, now);
                await duties.StageAsync(duty, snapshot.Version, ct);
            }
            await tx.CommitAsync(ct);
            if (expired) cleared++;
        }
        return new(Math.Min(ids.Count, limit), cleared, ids.Count > limit ? ids[limit - 1] : null);
    }
}
