using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Application.Promotions;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Promotions;

namespace Nuqla.IntegrationTests.Promotions;

// Controlled application ports: no live signup, trip storage, or financial ledger.
public sealed class EngagementReadServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 13, 0, 0, 0, TimeSpan.Zero);
    private static readonly Guid ActorId = Guid.NewGuid();
    private static AuthenticatedActor Actor(string role) => new(ActorId, Guid.NewGuid(), role, []);
    private sealed class Clock : TimeProvider { public override DateTimeOffset GetUtcNow() => Now; }
    private sealed class ReferralReader(ReferralProfile? profile) : IReferralReader
    {
        public Guid? Requested { get; private set; }
        public Task<ReferralProfile?> ReadAsync(Guid riderId, CancellationToken ct)
        { Requested = riderId; return Task.FromResult(profile); }
    }
    private sealed class IncentiveReader(params IncentiveSnapshot[] rows) : IIncentiveReader
    {
        public Guid? Requested { get; private set; }
        public Guid? After { get; private set; }
        public int Take { get; private set; }
        public Task<IReadOnlyList<IncentiveSnapshot>> ListAsync(Guid captainId, Guid? after, int take, CancellationToken ct)
        { Requested = captainId; After = after; Take = take; return Task.FromResult<IReadOnlyList<IncentiveSnapshot>>(rows.Take(take).ToArray()); }
    }

    [Fact]
    public async Task ReferralReadReturnsExistingOwnedConfiguredLink()
    {
        var reader = new ReferralReader(new(ActorId, "opaque-code", "https://example.invalid/referral?code=opaque-code"));
        var service = new ReferralReadService(reader);
        var result = await service.GetAsync(Actor("rider"), default);
        Assert.Equal("opaque-code", result.Code);
        Assert.Equal("https://example.invalid/referral?code=opaque-code", result.ShareUrl);
        Assert.Equal(ActorId, reader.Requested);
    }

    [Fact]
    public async Task ReferralRoleAndOwnershipCheckedAndMissingProfileIsNotGenerated()
    {
        var reader = new ReferralReader(null);
        Assert.Equal(403, (await Assert.ThrowsAsync<AppFault>(() => new ReferralReadService(reader).GetAsync(Actor("captain"), default))).Status);
        Assert.Null(reader.Requested);
        Assert.Equal(404, (await Assert.ThrowsAsync<AppFault>(() => new ReferralReadService(reader).GetAsync(Actor("rider"), default))).Status);
        var foreign = new ReferralReader(new(Guid.NewGuid(), "code", "https://example.invalid/ref"));
        Assert.Equal(403, (await Assert.ThrowsAsync<AppFault>(() => new ReferralReadService(foreign).GetAsync(Actor("rider"), default))).Status);
    }

    [Theory]
    [InlineData("http://example.invalid/ref")]
    [InlineData("javascript:alert(1)")]
    [InlineData("https://user:pass@example.invalid/ref")]
    [InlineData("/referral")]
    public async Task InvalidShareUrlFailsClosed(string url)
    {
        var reader = new ReferralReader(new(ActorId, "code", url));
        Assert.Equal(503, (await Assert.ThrowsAsync<AppFault>(() => new ReferralReadService(reader).GetAsync(Actor("rider"), default))).Status);
    }

    private static IncentiveSnapshot Snapshot(Guid captain, params CompletedTripFact[] trips) =>
        new(captain, new IncentiveCampaign(Guid.NewGuid(), "Target", Now.AddDays(-1), Now.AddDays(1), 2, 1000), trips, null);

    [Fact]
    public async Task IncentiveReadUsesTrustedUniqueTripsAndContractReward()
    {
        var trip = new CompletedTripFact(Guid.NewGuid(), ActorId, Now);
        var first = Snapshot(ActorId, trip, trip, new(Guid.NewGuid(), Guid.NewGuid(), Now));
        var reader = new IncentiveReader(first, Snapshot(ActorId));
        var result = await new IncentiveReadService(reader, new Clock()).ListAsync(Actor("captain"), null, 1, default);
        var item = Assert.Single(result.Items);
        Assert.Equal(first.Campaign.Id, item.Id);
        Assert.Equal(1, item.Progress);
        Assert.Equal(2, item.Target);
        Assert.Equal(new Money(1000, "YER"), item.Reward);
        Assert.Equal(first.Campaign.Id.ToString("N"), result.NextCursor);
        Assert.Equal(ActorId, reader.Requested);
        Assert.Equal(2, reader.Take);
    }

    [Fact]
    public async Task IncentiveScopeAndPagingValidated()
    {
        var reader = new IncentiveReader(Snapshot(Guid.NewGuid()));
        var service = new IncentiveReadService(reader, new Clock());
        Assert.Equal(403, (await Assert.ThrowsAsync<AppFault>(() => service.ListAsync(Actor("rider"), null, 25, default))).Status);
        Assert.Null(reader.Requested);
        Assert.Equal(400, (await Assert.ThrowsAsync<AppFault>(() => service.ListAsync(Actor("captain"), "bad", 25, default))).Status);
        Assert.Equal(400, (await Assert.ThrowsAsync<AppFault>(() => service.ListAsync(Actor("captain"), null, 101, default))).Status);
        Assert.Equal(403, (await Assert.ThrowsAsync<AppFault>(() => service.ListAsync(Actor("captain"), null, 25, default))).Status);
    }
}
