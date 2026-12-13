namespace Nuqla.Application.Fleet;

/// <summary>Read-only authoritative CAP-01 facts. These must be obtained from persisted
/// completed reviews under the shared fleet lock, not from an authentication profile,
/// client input, unverified uploads, or a second independent approval registry.</summary>
public interface IFleetReviewEvidenceSource
{
    Task<CaptainReviewEvidence?> CaptainAsync(Guid captainId, CancellationToken ct);
    Task<VehicleReviewEvidence?> VehicleAsync(Guid captainId, Guid vehicleId, CancellationToken ct);
}

public sealed record CaptainReviewEvidence(Guid CaptainId, bool AccountActive, bool Approved,
    DateTimeOffset? ValidUntil, long ReviewVersion);
public sealed record VehicleReviewEvidence(Guid CaptainId, Guid VehicleId, long DetailsVersion,
    bool AllRequiredDocumentsApproved, DateTimeOffset ValidUntil, long ReviewVersion);

/// <summary>Fails closed on missing, expired, out-of-scope, unversioned or rejected facts.
/// The evidence source owns document requirements, reviews, expiry, and revocation.
/// This adapter does not create approvals or define CAP-01's required document set.</summary>
public sealed class ReviewedFleetApprovalAuthority(IFleetReviewEvidenceSource evidence, TimeProvider clock)
    : IFleetApprovalAuthority
{
    public async Task<bool> CaptainApprovedAsync(Guid captainId, CancellationToken ct)
    {
        if (captainId == Guid.Empty) return false;
        var review = await evidence.CaptainAsync(captainId, ct);
        return review is { AccountActive: true, Approved: true, ReviewVersion: > 0 } &&
            review.CaptainId == captainId && review.ValidUntil is { } until && until > clock.GetUtcNow();
    }

    public async Task<bool> VehicleDocumentsVerifiedAsync(Guid captainId, Guid vehicleId, long detailsVersion, CancellationToken ct)
    {
        if (captainId == Guid.Empty || vehicleId == Guid.Empty || detailsVersion < 1) return false;
        var review = await evidence.VehicleAsync(captainId, vehicleId, ct);
        return review is { AllRequiredDocumentsApproved: true, ReviewVersion: > 0 } &&
            review.CaptainId == captainId && review.VehicleId == vehicleId &&
            review.DetailsVersion == detailsVersion && review.ValidUntil > clock.GetUtcNow();
    }
}
