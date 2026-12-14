using Nuqla.Domain.Fleet;

namespace Nuqla.Application.Fleet;

/// <summary>Load and stage within the caller's unit of work. The persistence
/// implementation must compare the original version and uniquely constrain active trips.</summary>
public interface IFleetDutyStore
{
    // Read-only compatibility for existing consumers. Production storage overrides
    // this to avoid stale tracked values. Mutation participants fail closed unless
    // the storage implementation can verify the caller's transaction.
    Task<CaptainDuty> ReadAsync(Guid captainId, CancellationToken ct) => LoadAsync(captainId, ct);
    Task RequireDispatchTransactionAsync(CancellationToken ct) =>
        throw new InvalidOperationException("Fleet transaction verification is not available.");
    Task<IReadOnlyList<Guid>> DueAutomaticBreakIdsAsync(DateTimeOffset now, Guid? after, int take, CancellationToken ct) =>
        throw new NotSupportedException("Automatic break discovery is not configured.");
    Task<IReadOnlyList<Guid>> ExpiredHomewardIdsAsync(DateTimeOffset now, Guid? after, int take, CancellationToken ct) =>
        throw new NotSupportedException("Homeward expiry discovery is not configured.");
    Task<IReadOnlyList<Guid>> IdleDutyIdsAsync(Guid? after, int take, CancellationToken ct) =>
        throw new NotSupportedException("Eligibility reconciliation discovery is not configured.");
    Task<IReadOnlyList<Guid>> OnlineCaptainIdsAsync(Guid categoryId, Guid? after, int take, CancellationToken ct);
    Task<CaptainDuty> LoadAsync(Guid captainId, CancellationToken ct);
    Task StageAsync(CaptainDuty duty, long expectedVersion, CancellationToken ct);
}

/// <summary>Server-owned approval and vehicle selection; implementation must read
/// under the same transaction and coordinate approval changes with fleet commands.
/// A missing or unverified approval must never become an approved value.</summary>
public interface IFleetEligibilitySource
{
    Task<FleetEligibility?> GetAsync(Guid captainId, CancellationToken ct);
}
public sealed record FleetEligibility(bool CaptainApproved, FleetVehicle? Vehicle);
