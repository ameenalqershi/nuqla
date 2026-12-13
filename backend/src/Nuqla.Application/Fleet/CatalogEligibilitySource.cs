namespace Nuqla.Application.Fleet;

/// <summary>Composes catalog and authoritative CAP-01 verification; missing records
/// are ineligible. The caller is responsible for transactional locking with writes.</summary>
public sealed class CatalogEligibilitySource(IFleetCatalogStore catalog, IFleetApprovalAuthority authority)
    : IFleetEligibilitySource
{
    public async Task<FleetEligibility?> GetAsync(Guid captainId, CancellationToken ct)
    {
        if (captainId == Guid.Empty) return null;
        var approved = await authority.CaptainApprovedAsync(captainId, ct);
        if (!approved) return new FleetEligibility(false, null);
        var vehicle = await catalog.ReadVehicleForCaptainAsync(captainId, ct);
        if (vehicle is null || vehicle.CaptainId != captainId)
            return new FleetEligibility(true, null);
        var category = await catalog.ReadCategoryAsync(vehicle.CategoryId, ct);
        var verified = await authority.VehicleDocumentsVerifiedAsync(captainId, vehicle.Id, vehicle.DetailsVersion, ct);
        return new FleetEligibility(true, vehicle.Eligibility(category, verified));
    }
}
