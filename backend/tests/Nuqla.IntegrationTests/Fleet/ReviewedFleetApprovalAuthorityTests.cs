using Nuqla.Application.Fleet;

namespace Nuqla.IntegrationTests.Fleet;

public sealed class ReviewedFleetApprovalAuthorityTests
{
    private readonly Guid captain = Guid.NewGuid();
    private readonly Guid vehicle = Guid.NewGuid();
    private static readonly DateTimeOffset Now = new(2026, 12, 13, 4, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task CaptainMustHaveCurrentScopedCompletedReviewAndActiveAccount()
    {
        var source = new Evidence();
        var authority = new ReviewedFleetApprovalAuthority(source, new Clock());
        var ct = CancellationToken.None;
        Assert.False(await authority.CaptainApprovedAsync(captain, ct));
        var valid = new CaptainReviewEvidence(captain, true, true, Now.AddMinutes(1), 1);
        foreach (var invalid in new[] { valid with { AccountActive = false }, valid with { Approved = false },
            valid with { CaptainId = Guid.NewGuid() }, valid with { ReviewVersion = 0 },
            valid with { ValidUntil = null }, valid with { ValidUntil = Now } })
        {
            source.Captain = invalid;
            Assert.False(await authority.CaptainApprovedAsync(captain, ct));
        }
        source.Captain = valid;
        Assert.True(await authority.CaptainApprovedAsync(captain, ct));
    }

    [Fact]
    public async Task DocumentsMustMatchCaptainVehicleAndDetailsRevisionAndNotExpire()
    {
        var source = new Evidence();
        var authority = new ReviewedFleetApprovalAuthority(source, new Clock());
        var ct = CancellationToken.None;
        Assert.False(await authority.VehicleDocumentsVerifiedAsync(captain, vehicle, 2, ct));
        var valid = new VehicleReviewEvidence(captain, vehicle, 2, true, Now.AddMinutes(1), 1);
        foreach (var invalid in new[] { valid with { AllRequiredDocumentsApproved = false },
            valid with { CaptainId = Guid.NewGuid() }, valid with { VehicleId = Guid.NewGuid() },
            valid with { DetailsVersion = 1 }, valid with { ReviewVersion = 0 }, valid with { ValidUntil = Now } })
        {
            source.Vehicle = invalid;
            Assert.False(await authority.VehicleDocumentsVerifiedAsync(captain, vehicle, 2, ct));
        }
        source.Vehicle = valid;
        Assert.True(await authority.VehicleDocumentsVerifiedAsync(captain, vehicle, 2, ct));
        Assert.False(await authority.VehicleDocumentsVerifiedAsync(captain, vehicle, 3, ct));
    }

    private sealed class Evidence : IFleetReviewEvidenceSource
    {
        public CaptainReviewEvidence? Captain { get; set; }
        public VehicleReviewEvidence? Vehicle { get; set; }
        public Task<CaptainReviewEvidence?> CaptainAsync(Guid captainId, CancellationToken ct) => Task.FromResult(Captain);
        public Task<VehicleReviewEvidence?> VehicleAsync(Guid captainId, Guid vehicleId, CancellationToken ct) => Task.FromResult(Vehicle);
    }
    private sealed class Clock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Now;
    }
}
