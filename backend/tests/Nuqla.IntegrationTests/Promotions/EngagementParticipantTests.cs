using Nuqla.Application.Common;
using Nuqla.Application.Promotions;
using Nuqla.Domain.Promotions;

namespace Nuqla.IntegrationTests.Promotions;

public sealed class EngagementParticipantTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 13, 0, 0, 0, TimeSpan.Zero);
    private static readonly Guid Inviter = Guid.NewGuid();
    private static readonly Guid NewRider = Guid.NewGuid();
    private static readonly Guid Captain = Guid.NewGuid();
    private sealed class Clock : TimeProvider { public override DateTimeOffset GetUtcNow() => Now; }

    private sealed class Referrals : IReferralAttributionRepository, IReferralIdentitySource
    {
        public ReferralProfile? Profile { get; set; } = new(Inviter, "CODE", "https://example.invalid/r");
        public ReferralAttribution? Attribution { get; set; }
        public ReferralRiderFacts? InviterFacts { get; set; } = new(Inviter, Now.AddDays(-1), true);
        public ReferralRiderFacts? RiderFacts { get; set; } = new(NewRider, Now.AddMinutes(-1), true);
        public bool Locked { get; private set; }
        public int Writes { get; private set; }
        public Task LockAsync(CancellationToken ct) { Locked = true; return Task.CompletedTask; }
        public Task<ReferralProfile?> FindByCodeAsync(string code, CancellationToken ct)
        { Assert.True(Locked); return Task.FromResult(Profile?.Code == code ? Profile : null); }
        public Task<ReferralAttribution?> FindAttributionAsync(Guid referredId, CancellationToken ct)
        { Assert.True(Locked); return Task.FromResult(Attribution); }
        public Task StageAttributionAsync(ReferralAttribution attribution, CancellationToken ct)
        { Assert.True(Locked); Attribution = attribution; Writes++; return Task.CompletedTask; }
        public Task<ReferralRiderFacts?> ReadRiderAsync(Guid riderId, CancellationToken ct) =>
            Task.FromResult(riderId == Inviter ? InviterFacts : RiderFacts);
        public ReferralSignupParticipant Service => new(this, this, new Clock(), TimeSpan.FromMinutes(5));
    }

    [Fact]
    public async Task ReferralRetriesReturnSameAttributionAndNeverSwitchInviter()
    {
        var repo = new Referrals();
        var first = await repo.Service.AttributeAsync(NewRider, "CODE", default);
        Assert.Equal(Inviter, first.ReferrerId);
        Assert.Same(first, await repo.Service.AttributeAsync(NewRider, "CODE", default));
        repo.Profile = new(Guid.NewGuid(), "OTHER", "https://example.invalid/r2");
        Assert.Equal(409, (await Assert.ThrowsAsync<AppFault>(() =>
            repo.Service.AttributeAsync(NewRider, "OTHER", default))).Status);
        Assert.Equal(1, repo.Writes);
    }

    [Fact]
    public async Task ReferralRejectsSelfSuspendedExpiredAndCyclicIdentityFacts()
    {
        var repo = new Referrals();
        Assert.Equal(409, (await Assert.ThrowsAsync<AppFault>(() =>
            repo.Service.AttributeAsync(Inviter, "CODE", default))).Status);
        repo.InviterFacts = repo.InviterFacts! with { Active = false };
        Assert.Equal(409, (await Assert.ThrowsAsync<AppFault>(() =>
            repo.Service.AttributeAsync(NewRider, "CODE", default))).Status);
        repo.InviterFacts = repo.InviterFacts! with { Active = true, RegisteredAt = Now };
        Assert.Equal(409, (await Assert.ThrowsAsync<AppFault>(() =>
            repo.Service.AttributeAsync(NewRider, "CODE", default))).Status);
        repo.InviterFacts = repo.InviterFacts! with { RegisteredAt = Now.AddDays(-1) };
        repo.RiderFacts = repo.RiderFacts! with { RegisteredAt = Now.AddMinutes(-6) };
        Assert.Equal(409, (await Assert.ThrowsAsync<AppFault>(() =>
            repo.Service.AttributeAsync(NewRider, "CODE", default))).Status);
        Assert.Equal(0, repo.Writes);
    }

    private sealed class Incentives : IIncentiveSettlementRepository, IIncentiveLedger
    {
        public IncentiveCampaign Campaign { get; } = new(Guid.NewGuid(), "Campaign", Now.AddDays(-1), Now.AddDays(1), 2, 1000);
        public IReadOnlyList<CompletedTripFact> Trips { get; set; } =
            [new(Guid.NewGuid(), Captain, Now.AddHours(-1)), new(Guid.NewGuid(), Captain, Now)];
        public IncentiveSettlement? Settlement { get; set; }
        public bool Assigned { get; set; } = true;
        public Guid Entry { get; set; } = Guid.NewGuid();
        public int LedgerWrites { get; private set; }
        public bool Locked { get; private set; }
        public Task LockAsync(CancellationToken ct) { Locked = true; return Task.CompletedTask; }
        public Task<IncentiveSnapshot?> ReadAssignedAsync(Guid campaignId, Guid captainId, CancellationToken ct) =>
            Task.FromResult(Assigned && captainId == Captain && campaignId == Campaign.Id ?
                new IncentiveSnapshot(captainId, Campaign, Trips, null) : null);
        public Task<IncentiveSettlement?> FindSettlementAsync(Guid campaignId, Guid captainId, CancellationToken ct)
        { Assert.True(Locked); return Task.FromResult(Settlement); }
        public Task StageSettlementAsync(IncentiveSettlement settlement, CancellationToken ct)
        { Assert.True(Locked); Settlement = settlement; return Task.CompletedTask; }
        public Task<Guid> StageCreditAsync(Guid campaignId, Guid captainId, long amountMinor, string currency, CancellationToken ct)
        {
            Assert.True(Locked); Assert.Equal(Campaign.Id, campaignId); Assert.Equal(Captain, captainId);
            Assert.Equal(1000, amountMinor); Assert.Equal("YER", currency); LedgerWrites++;
            return Task.FromResult(Entry);
        }
        public IncentiveSettlementParticipant Service => new(this, this, new Clock());
    }

    [Fact]
    public async Task SettlementStagesExactCreditAndRetryNeverCreditsAgain()
    {
        var repo = new Incentives();
        var first = await repo.Service.SettleAsync(repo.Campaign.Id, Captain, default);
        Assert.Equal(repo.Entry, first.LedgerEntryId);
        Assert.Equal(1000, first.AmountMinor);
        Assert.Same(first, await repo.Service.SettleAsync(repo.Campaign.Id, Captain, default));
        Assert.Equal(1, repo.LedgerWrites);
    }

    [Fact]
    public async Task SettlementNeverCreditsUnassignedOrIncompleteCampaign()
    {
        var repo = new Incentives { Assigned = false };
        Assert.Equal(404, (await Assert.ThrowsAsync<AppFault>(() =>
            repo.Service.SettleAsync(repo.Campaign.Id, Captain, default))).Status);
        repo.Assigned = true;
        var trip = repo.Trips[0]; repo.Trips = [trip, trip, new(Guid.NewGuid(), Guid.NewGuid(), Now)];
        Assert.Equal(409, (await Assert.ThrowsAsync<AppFault>(() =>
            repo.Service.SettleAsync(repo.Campaign.Id, Captain, default))).Status);
        Assert.Equal(0, repo.LedgerWrites);
        Assert.Null(repo.Settlement);
    }

    [Fact]
    public async Task MissingLedgerReceiptDoesNotClaimSettlement()
    {
        var repo = new Incentives { Entry = Guid.Empty };
        Assert.Equal(503, (await Assert.ThrowsAsync<AppFault>(() =>
            repo.Service.SettleAsync(repo.Campaign.Id, Captain, default))).Status);
        Assert.Null(repo.Settlement);
    }
    [Fact]
    public async Task MalformedOrForeignSettlementReplayFailsClosedWithoutAnotherCredit()
    {
        var repo = new Incentives();
        var valid = new IncentiveSettlement(repo.Campaign.Id, Captain, Guid.NewGuid(), 1000, Now);
        foreach (var invalid in new[]
        {
            valid with { CampaignId = Guid.NewGuid() }, valid with { CaptainId = Guid.NewGuid() },
            valid with { LedgerEntryId = Guid.Empty }, valid with { AmountMinor = 0 }
        })
        {
            repo.Settlement = invalid;
            Assert.Equal(503, (await Assert.ThrowsAsync<AppFault>(() =>
                repo.Service.SettleAsync(repo.Campaign.Id, Captain, default))).Status);
        }
        Assert.Equal(0, repo.LedgerWrites);
    }
}
