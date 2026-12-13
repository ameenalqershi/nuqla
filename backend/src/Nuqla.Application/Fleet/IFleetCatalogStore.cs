using Nuqla.Domain.Fleet;

namespace Nuqla.Application.Fleet;

public interface IFleetCatalogStore
{
    Task<FleetCategory?> CategoryAsync(Guid id, CancellationToken ct);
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
