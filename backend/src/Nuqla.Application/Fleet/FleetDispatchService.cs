using Nuqla.Application.Common;
using Nuqla.Domain.Fleet;

namespace Nuqla.Application.Fleet;

public sealed record FleetCategoryCapacity(Guid Id, string Name, int Seats, long Version);
/// <param name="DutyVersion">The version of the last change of duty; a newer position does not move it.</param>
public sealed record FleetCandidate(Guid CaptainId, Guid VehicleId, long DutyVersion);
public sealed record FleetAssignmentEvidence(Guid VehicleId, long CategoryVersion, long DutyVersion);
public sealed record FleetCandidatePage(IReadOnlyList<FleetCandidate> Candidates, Guid? NextCursor);

/// <summary>
/// Internal server-side integration for PRC-01 and DSP-01. Candidate results are advisory:
/// MAP-01 must independently check fresh accepted position, service zone and real route ETA.
/// Assignment must revalidate eligibility under FleetTransaction.LockKey in the caller's
/// existing trip transaction. Never expose this participant directly as a public endpoint.
/// </summary>
public sealed class FleetDispatchService(IFleetCatalogStore catalog, IFleetDutyStore duties,
    IFleetEligibilitySource eligibility, TimeProvider clock)
{
    public async Task<FleetCategoryCapacity> ResolveCategoryAsync(Guid categoryId, int passengers, CancellationToken ct)
    {
        if (categoryId == Guid.Empty || passengers <= 0) throw AppFault.Invalid("الفئة أو عدد الركاب غير صالح");
        var category = await catalog.ReadCategoryAsync(categoryId, ct) ?? throw AppFault.Missing();
        if (!category.Enabled || passengers > category.Seats)
            throw new AppFault(409, "state_conflict", "الفئة غير متاحة لعدد الركاب");
        return new(category.Id, category.Name, category.Seats, category.Version);
    }

    /// <summary>Transaction-only category fence for pricing and booking. A quote
    /// does not reserve a captain; this verifies only the quoted category revision
    /// and capacity under the shared fleet lock, held until the caller commits.</summary>
    public async Task<FleetCategoryCapacity> RequireCurrentCategoryAsync(Guid categoryId, int passengers,
        long expectedCategoryVersion, CancellationToken ct)
    {
        if (expectedCategoryVersion < 1) throw AppFault.Invalid("إصدار الفئة غير صالح");
        await duties.RequireDispatchTransactionAsync(ct);
        await catalog.FenceCategoriesAsync(ct);
        var current = await ResolveCategoryAsync(categoryId, passengers, ct);
        if (current.Version != expectedCategoryVersion) throw AppFault.Version();
        return current;
    }

    /// <summary>Bounded discovery with the durable CAP-01 evidence source. Owns
    /// only a short database read transaction and releases the fleet lock before
    /// returning advisory candidates. The caller must not already hold a transaction
    /// and must never perform MAP/provider I/O inside this scope. No commit or
    /// SaveChanges: discovery does not reserve a captain or persist any mutation.
    /// The work and evidence stores must share the same scoped DbContext.</summary>
    public async Task<FleetCandidatePage> FindCandidatesWithEvidenceAsync(IUnitOfWork work,
        Guid categoryId, int passengers, Guid? after, int scanLimit, TimeSpan presenceLimit,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(work);
        ValidatePresence(presenceLimit);
        if (scanLimit is < 1 or > 100 || after == Guid.Empty || categoryId == Guid.Empty || passengers <= 0)
            throw AppFault.Invalid("بيانات البحث غير صالحة");
        await using var transaction = await work.BeginAsync(FleetTransaction.LockKey, ct);
        await duties.RequireDispatchTransactionAsync(ct);
        return await FindCandidatesAsync(categoryId, passengers, after, scanLimit, presenceLimit, ct);
    }

    public async Task<FleetCandidatePage> FindCandidatesAsync(Guid categoryId, int passengers,
        Guid? after, int scanLimit, TimeSpan presenceLimit, CancellationToken ct)
    {
        ValidatePresence(presenceLimit);
        if (scanLimit is < 1 or > 100 || after == Guid.Empty)
            throw AppFault.Invalid("حد البحث غير صالح");
        var category = await ResolveCategoryAsync(categoryId, passengers, ct);
        var ids = await duties.OnlineCaptainIdsAsync(categoryId, after, scanLimit + 1, ct);
        var retained = new List<(CaptainDuty Duty, FleetVehicle Vehicle)>();
        foreach (var id in ids.Take(scanLimit))
        {
            var duty = await duties.ReadAsync(id, ct);
            var current = await eligibility.GetAsync(id, ct);
            if (current is { CaptainApproved: true, Vehicle: { } vehicle } &&
                duty.CanAccept(true, vehicle, categoryId, passengers, clock.GetUtcNow(), presenceLimit))
                retained.Add((duty, vehicle));
        }
        // Slow evidence reads must not return a category revision or presence
        // that has already expired by the end of this page. This is advisory,
        // not a transaction fence or a reservation of the retained captains.
        var finalCategory = await ResolveCategoryAsync(categoryId, passengers, ct);
        if (finalCategory.Version != category.Version) throw AppFault.Version();
        var now = clock.GetUtcNow();
        var candidates = retained
            .Where(c => c.Duty.CanAccept(true, c.Vehicle, categoryId, passengers, now, presenceLimit))
            .Select(c => new FleetCandidate(c.Duty.CaptainId, c.Vehicle.Id, c.Duty.Snapshot.ChangedVersion))
            .ToArray();
        // Cursor advances by scanned rows, not accepted rows.
        return new(candidates, ids.Count > scanLimit ? ids[scanLimit - 1] : null);
    }

    /// <summary>MAP-01 calls this only after authenticating the captain and accepting
    /// the observation under its own sequence, accuracy and timestamp policy.
    /// Caller holds FleetTransaction.LockKey and commits accepted location and duty
    /// together; raw or rejected GPS must never call this participant.
    /// An observation never makes an offline captain online.</summary>
    public async Task<bool> StageAcceptedLocationAsync(Guid captainId, DateTimeOffset recordedAt, CancellationToken ct)
    {
        if (captainId == Guid.Empty || recordedAt > clock.GetUtcNow())
            throw AppFault.Invalid("بيانات حضور الكابتن غير صالحة");
        await duties.RequireDispatchTransactionAsync(ct);
        var duty = await duties.ReadAsync(captainId, ct);
        var snapshot = duty.Snapshot;
        if (snapshot.State == DutyState.Offline ||
            (snapshot.LastHeartbeat is { } last && recordedAt <= last))
            return false;
        duty.Heartbeat(snapshot.Version, recordedAt);
        await duties.StageAsync(duty, snapshot.Version, ct);
        return true;
    }

    /// <summary>Caller holds FleetTransaction.LockKey and validates the trip/offer;
    /// this method stages only, so trip and duty changes commit or roll back together.</summary>
    public Task<DutySnapshot> StageAssignmentAsync(Guid captainId, Guid tripId, Guid categoryId,
        int passengers, long expectedVersion, TimeSpan presenceLimit, CancellationToken ct) =>
        StageAssignmentCoreAsync(captainId, tripId, categoryId, passengers, expectedVersion, null, presenceLimit, ct);

    /// <summary>Offer-aware assignment. The trusted dispatcher supplies the vehicle,
    /// category revision and duty revision from its validated offer. MAP evidence
    /// remains a separate caller-owned guard before commit.</summary>
    public Task<DutySnapshot> StageAssignmentAsync(Guid captainId, Guid tripId, Guid categoryId,
        int passengers, FleetAssignmentEvidence evidence, TimeSpan presenceLimit, CancellationToken ct)
    {
        if (evidence.VehicleId == Guid.Empty || evidence.CategoryVersion < 1 || evidence.DutyVersion < 1)
            throw AppFault.Invalid("أدلة الإسناد غير صالحة");
        return StageAssignmentCoreAsync(captainId, tripId, categoryId, passengers,
            evidence.DutyVersion, evidence, presenceLimit, ct);
    }

    private async Task<DutySnapshot> StageAssignmentCoreAsync(Guid captainId, Guid tripId, Guid categoryId,
        int passengers, long expectedVersion, FleetAssignmentEvidence? evidence, TimeSpan presenceLimit, CancellationToken ct)
    {
        ValidatePresence(presenceLimit);
        if (captainId == Guid.Empty || tripId == Guid.Empty || expectedVersion < 1)
            throw AppFault.Invalid("بيانات الإسناد غير صالحة");
        await duties.RequireDispatchTransactionAsync(ct);
        if (evidence is not null)
            await RequireCurrentCategoryAsync(categoryId, passengers, evidence.CategoryVersion, ct);
        else
            await ResolveCategoryAsync(categoryId, passengers, ct);
        var duty = await duties.ReadAsync(captainId, ct);
        // An offer is bound to the last change of duty; the captain may have moved since.
        if ((evidence is null ? duty.Snapshot.Version : duty.Snapshot.ChangedVersion) != expectedVersion) throw AppFault.Version();
        expectedVersion = duty.Snapshot.Version;
        var current = await eligibility.GetAsync(captainId, ct);
        if (current is not { CaptainApproved: true, Vehicle: { } vehicle } ||
            (evidence is not null && vehicle.Id != evidence.VehicleId))
            throw Conflict();
        try
        {
            duty.Assign(expectedVersion, tripId, true, vehicle, categoryId, passengers, clock.GetUtcNow(), presenceLimit);
        }
        catch (InvalidOperationException) { throw Conflict(); }
        await duties.StageAsync(duty, expectedVersion, ct);
        return duty.Snapshot;
    }

    /// <summary>Caller verifies terminal trip state and holds the same lock; a revoked
    /// or missing vehicle still allows the matching trip to finish, leaving captain offline.</summary>
    public async Task<DutySnapshot> StageCompletionAsync(Guid captainId, Guid tripId,
        long expectedVersion, TimeSpan presenceLimit, CancellationToken ct)
    {
        ValidatePresence(presenceLimit);
        if (captainId == Guid.Empty || tripId == Guid.Empty || expectedVersion < 1)
            throw AppFault.Invalid("بيانات الإسناد غير صالحة");
        await duties.RequireDispatchTransactionAsync(ct);
        var duty = await duties.ReadAsync(captainId, ct);
        if (duty.Snapshot.Version != expectedVersion) throw AppFault.Version();
        var current = await eligibility.GetAsync(captainId, ct);
        try
        {
            duty.CompleteAssignment(expectedVersion, tripId, current?.CaptainApproved == true,
                current?.Vehicle, clock.GetUtcNow(), presenceLimit);
        }
        catch (InvalidOperationException) { throw Conflict(); }
        await duties.StageAsync(duty, expectedVersion, ct);
        return duty.Snapshot;
    }

    /// <summary>Internal worker participant. Auto-resume requires current approval,
    /// the same selected vehicle, an elapsed automatic break and fresh presence.
    /// The worker owns scheduling and the fleet transaction; this never commits.</summary>
    public async Task<bool> StageAutoResumeAsync(Guid captainId, TimeSpan presenceLimit, CancellationToken ct)
    {
        ValidatePresence(presenceLimit);
        if (captainId == Guid.Empty) throw AppFault.Invalid("هوية الكابتن غير صالحة");
        await duties.RequireDispatchTransactionAsync(ct);
        var duty = await duties.ReadAsync(captainId, ct);
        var snapshot = duty.Snapshot;
        var now = clock.GetUtcNow();
        if (snapshot.State != DutyState.Break || snapshot.ResumeMode != BreakResume.Automatic ||
            snapshot.BreakUntil is not { } until || now < until)
            return false;
        var current = await eligibility.GetAsync(captainId, ct);
        if (current is not { CaptainApproved: true, Vehicle: { } vehicle } ||
            !duty.TryAutoResume(snapshot.Version, true, vehicle, clock.GetUtcNow(), presenceLimit))
            return false;
        await duties.StageAsync(duty, snapshot.Version, ct);
        return true;
    }

    /// <summary>CAP-01 or an expiry worker may reconcile revoked eligibility using
    /// current authoritative facts in a caller-owned transaction. An active trip
    /// is never silently released: DSP/TRP completes or cancels it explicitly.</summary>
    public async Task<bool> StageEligibilityRevocationAsync(Guid captainId, CancellationToken ct)
    {
        if (captainId == Guid.Empty) throw AppFault.Invalid("هوية الكابتن غير صالحة");
        await duties.RequireDispatchTransactionAsync(ct);
        var duty = await duties.ReadAsync(captainId, ct);
        var snapshot = duty.Snapshot;
        if (snapshot.State is DutyState.Offline or DutyState.Busy) return false;
        var current = await eligibility.GetAsync(captainId, ct);
        if (current is { CaptainApproved: true, Vehicle: { } vehicle } &&
            vehicle.CaptainId == captainId && vehicle.Id == snapshot.VehicleId &&
            vehicle.Approval == VehicleApproval.Approved)
            return false;
        duty.GoOffline(snapshot.Version);
        await duties.StageAsync(duty, snapshot.Version, ct);
        return true;
    }

    private static void ValidatePresence(TimeSpan limit)
    {
        if (limit <= TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(limit));
    }
    private static AppFault Conflict() => new(409, "state_conflict", "الكابتن غير مؤهل لهذا الإسناد");
}
