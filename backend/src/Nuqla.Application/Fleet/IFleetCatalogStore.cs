using Nuqla.Domain.Fleet;

namespace Nuqla.Application.Fleet;

public interface IFleetCatalogStore
{
    // Read-only calls must observe committed current values rather than an EF
    // identity-map instance left over from an earlier advisory read.
    Task<FleetCategory?> ReadCategoryAsync(Guid id, CancellationToken ct) => CategoryAsync(id, ct);
    Task<RegisteredVehicle?> ReadVehicleForCaptainAsync(Guid captainId, CancellationToken ct) => VehicleForCaptainAsync(captainId, ct);
    // Prevent category changes by independent writers until caller commit.
    Task FenceCategoriesAsync(CancellationToken ct) =>
        throw new NotSupportedException("Fleet category transaction fence is not configured.");
    Task<FleetCategory?> CategoryAsync(Guid id, CancellationToken ct);
    Task<RegisteredVehicle?> ReadVehicleByIdAsync(Guid vehicleId, CancellationToken ct) => VehicleByIdAsync(vehicleId, ct);
    Task<RegisteredVehicle?> VehicleByIdAsync(Guid vehicleId, CancellationToken ct) =>
        throw new NotSupportedException("Vehicle review storage is not configured.");
    Task<RegisteredVehicle?> VehicleForCaptainAsync(Guid captainId, CancellationToken ct);
    Task<IReadOnlyList<FleetCategory>> CategoriesAsync(Guid? after, int take, bool enabledOnly, CancellationToken ct);
    void Add(RegisteredVehicle vehicle);
}

/// <summary>CAP-01 adapter boundary. This must use current account, captain and
/// document records, including expiry and the exact vehicle details revision.
/// Never infer approval from an OTP-verified or active user account alone.</summary>
public interface IFleetApprovalAuthority
{
    Task<bool> CaptainApprovedAsync(Guid captainId, CancellationToken ct);
    Task<bool> VehicleDocumentsVerifiedAsync(Guid captainId, Guid vehicleId, long detailsVersion, CancellationToken ct);
}
