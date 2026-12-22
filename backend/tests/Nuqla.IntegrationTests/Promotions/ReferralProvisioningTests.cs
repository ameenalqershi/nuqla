using Nuqla.Application.Common;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.EntityFrameworkCore;
using Nuqla.Api.Promotions;
using Nuqla.Infrastructure.Persistence;
using Nuqla.Infrastructure.Promotions;
using Nuqla.Application.Promotions;

namespace Nuqla.IntegrationTests.Promotions;

public sealed class ReferralProvisioningTests
{
    private sealed class Store(Guid rider) : IReferralProfileStore, IReferralIdentitySource
    {
        public bool Active { get; set; } = true;
        public bool Collision { get; set; }
        public int Attempts { get; private set; }
        public ReferralProfile? Profile { get; private set; }
        private bool locked;
        public Task LockAsync(CancellationToken ct) { locked = true; return Task.CompletedTask; }
        public Task<ReferralProfile?> FindOwnedAsync(Guid riderId, CancellationToken ct)
        { Assert.True(locked); return Task.FromResult(Profile); }
        public Task<bool> CodeExistsAsync(string code, CancellationToken ct)
        { Assert.True(locked); Attempts++; return Task.FromResult(Collision); }
        public Task StageProfileAsync(ReferralProfile profile, CancellationToken ct)
        { Assert.True(locked); Profile = profile; return Task.CompletedTask; }
        public Task<ReferralRiderFacts?> ReadRiderAsync(Guid riderId, CancellationToken ct) =>
            Task.FromResult<ReferralRiderFacts?>(riderId == rider ?
                new(rider, DateTimeOffset.UnixEpoch, Active) : null);
    }

    [Theory]
    [InlineData("K7M2QX9P", true)]
    [InlineData("0123456789ABCDEF0123456789ABCDEF", true)]
    [InlineData("K7M2QX9O", false)]
    [InlineData("k7m2qx9p", false)]
    [InlineData("K7M2QX9", false)]
    [InlineData("../admin", false)]
    public void LinksAcceptNewShortCodesAndOldLongOnes(string code, bool valid)
    {
        var policy = new ReferralSharePolicy("https://example.invalid/invite/");
        if (valid) Assert.Equal("https://example.invalid/invite/" + code, policy.Link(code));
        else Assert.Throws<ArgumentException>(() => policy.Link(code));
    }

    [Theory]
    [InlineData("http://example.invalid/invite/")]
    [InlineData("https://name:password@example.invalid/invite/")]
    [InlineData("https://example.invalid/invite/?redirect=evil")]
    [InlineData("https://example.invalid/invite/#fragment")]
    [InlineData("https://example.invalid/invite")]
    [InlineData("/invite/")]
    public void RejectsUnapprovedUrlShape(string url) =>
        Assert.Throws<ArgumentException>(() => new ReferralSharePolicy(url));

    [Fact]
    public async Task ProvisionRequiresActiveRiderAndPreservesOriginalLinkOnReplay()
    {
        var rider = Guid.NewGuid();
        var store = new Store(rider);
        var service = new ReferralProvisioningParticipant(store, store,
            new ReferralSharePolicy("https://example.invalid/invite/"));
        var profile = await service.EnsureProfileAsync(rider, default);
        Assert.Matches("^[A-HJ-NP-Z2-9]{8}$", profile.Code);
        Assert.Equal("https://example.invalid/invite/" + profile.Code, profile.ShareUrl);
        Assert.Equal(profile, await new ReferralProvisioningParticipant(store, store,
            new ReferralSharePolicy("https://example.invalid/other/")).EnsureProfileAsync(rider, default));
        Assert.Equal(1, store.Attempts);
        store.Active = false;
        Assert.Equal(403, (await Assert.ThrowsAsync<AppFault>(() =>
            service.EnsureProfileAsync(rider, default))).Status);
        Assert.Equal(403, (await Assert.ThrowsAsync<AppFault>(() =>
            service.EnsureProfileAsync(Guid.NewGuid(), default))).Status);
    }

    [Fact]
    public async Task CollisionRetriesAreBoundedAndCannotCreateProfile()
    {
        var rider = Guid.NewGuid();
        var store = new Store(rider) { Collision = true };
        var service = new ReferralProvisioningParticipant(store, store,
            new ReferralSharePolicy("https://example.invalid/invite/"));
        Assert.Equal(503, (await Assert.ThrowsAsync<AppFault>(() =>
            service.EnsureProfileAsync(rider, default))).Status);
        Assert.Equal(8, store.Attempts);
        Assert.Null(store.Profile);
    }
    [Fact]
    public async Task ReferralCompositionResolvesWithoutTripOrFinanceAuthority()
    {
        var services = new ServiceCollection();
        services.AddDbContext<NuqlaDbContext>(options =>
            NuqlaDbContext.Configure(options, "Host=localhost;Database=nuqla_test;Username=nuqla_test"));
        services.AddSingleton(TimeProvider.System);
        var share = new ReferralSharePolicy("https://example.invalid/invite/");
        Assert.Throws<ArgumentOutOfRangeException>(() => services.AddReferralParticipants(share, TimeSpan.Zero));
        services.AddReferralParticipants(share, TimeSpan.FromDays(1));
        await using var provider = services.BuildServiceProvider(new ServiceProviderOptions
        {
            ValidateOnBuild = true, ValidateScopes = true
        });
        await using var scope = provider.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var repository = sp.GetRequiredService<ReferralProfileStore>();
        Assert.Same(repository, sp.GetRequiredService<IReferralProfileStore>());
        Assert.Same(repository, sp.GetRequiredService<IReferralAttributionRepository>());
        Assert.Same(repository, sp.GetRequiredService<IReferralReader>());
        Assert.NotNull(sp.GetRequiredService<ReferralProvisioningParticipant>());
        Assert.NotNull(sp.GetRequiredService<ReferralSignupParticipant>());
        Assert.NotNull(sp.GetRequiredService<ReferralSignupWorkflow>());
        Assert.NotNull(sp.GetRequiredService<ReferralReadService>());
        Assert.Null(sp.GetService<IIncentiveTripSource>());
        Assert.Null(sp.GetService<IIncentiveLedger>());
    }
}
