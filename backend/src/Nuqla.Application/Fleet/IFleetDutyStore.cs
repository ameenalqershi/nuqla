using Nuqla.Domain.Fleet;

namespace Nuqla.Application.Fleet;

/// <summary>Load and stage within the caller's unit of work. The persistence
/// implementation must compare the original version and uniquely constrain active trips.</summary>
public interface IFleetDutyStore
{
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
