using Nuqla.Application.Common;

namespace Nuqla.Application.Fleet;

public sealed record AutoResumePage(int Scanned, int Resumed, Guid? NextCursor);

/// <summary>One bounded scheduler invocation. Discovery is advisory; each
/// captain is rechecked under the fleet lock in its own transaction.
/// The host must restart from a null cursor on its next sweep and supply
/// an approved presence limit and cadence. No scheduler is activated here.</summary>
public sealed class FleetAutoResumeBatch(IFleetDutyStore duties, FleetDispatchService dispatch,
    IUnitOfWork work, TimeProvider clock)
{
    public async Task<AutoResumePage> RunAsync(Guid? after, int limit, TimeSpan presenceLimit, CancellationToken ct)
    {
        if (after == Guid.Empty || limit is < 1 or > 100 || presenceLimit <= TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(limit), "Invalid fleet maintenance page.");
        var candidates = await duties.DueAutomaticBreakIdsAsync(clock.GetUtcNow(), after, limit + 1, ct);
        var resumed = 0;
        var scanned = 0;
        foreach (var id in candidates.Take(limit))
        {
            ct.ThrowIfCancellationRequested();
            await using var tx = await work.BeginAsync(FleetTransaction.LockKey, ct);
            var changed = await dispatch.StageAutoResumeAsync(id, presenceLimit, ct);
            await tx.CommitAsync(ct);
            if (changed) resumed++;
            scanned++;
        }
        return new(scanned, resumed, candidates.Count > limit ? candidates[limit - 1] : null);
    }
}
