using Nuqla.Application.Common;

namespace Nuqla.Application.Fleet;

public sealed record EligibilityReconciliationPage(int Scanned, int Reconciled, Guid? NextCursor);

/// <summary>Bounded opt-in reconciliation of idle duty. Discovery is advisory;
/// authoritative eligibility is rechecked under the fleet transaction. Busy
/// captains are never released here. No scheduler or production policy is assumed.</summary>
public sealed class FleetEligibilityReconciliationBatch(IFleetDutyStore duties,
    FleetDispatchService dispatch, IUnitOfWork work)
{
    public async Task<EligibilityReconciliationPage> RunAsync(Guid? after, int limit, CancellationToken ct)
    {
        if (after == Guid.Empty || limit is < 1 or > 100)
            throw new ArgumentOutOfRangeException(nameof(limit));
        var ids = await duties.IdleDutyIdsAsync(after, limit + 1, ct);
        if (ids.Count > limit + 1 || ids.Any(id => id == Guid.Empty) ||
            ids.Distinct().Count() != ids.Count ||
            ids.Where((id, index) => (index == 0 ? after : ids[index - 1]) is { } previous &&
                id.CompareTo(previous) <= 0).Any())
            throw new InvalidOperationException("Invalid fleet reconciliation discovery page.");
        var reconciled = 0;
        foreach (var id in ids.Take(limit))
        {
            ct.ThrowIfCancellationRequested();
            await using var tx = await work.BeginAsync(FleetTransaction.LockKey, ct);
            var changed = await dispatch.StageEligibilityRevocationAsync(id, ct);
            await tx.CommitAsync(ct);
            if (changed) reconciled++;
        }
        return new(Math.Min(ids.Count, limit), reconciled, ids.Count > limit ? ids[limit - 1] : null);
    }
}
