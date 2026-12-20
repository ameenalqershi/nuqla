using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Application.Promotions;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Promotions;

namespace Nuqla.IntegrationTests.Promotions;

// Application-to-domain tests with controlled ports; storage concurrency is a separate qualification.
public sealed class PromotionCatalogServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 13, 0, 0, 0, TimeSpan.Zero);
    private static readonly Guid Staff = Guid.NewGuid();
    private static readonly Guid City = Guid.NewGuid(), OtherCity = Guid.NewGuid();
    private static AuthenticatedActor Actor(string role, params string[] permissions) =>
        new(Staff, Guid.NewGuid(), role, permissions);
    private static PromotionInput Input => new("CODE", "Offer", Now.AddDays(-1), Now.AddDays(1),
        true, "percentage", "firstTrip", City, 5000, null, new Money(100, "YER"));

    private sealed class Clock : TimeProvider { public override DateTimeOffset GetUtcNow() => Now; }
    private sealed class Repository : IPromotionCatalogRepository
    {
        public List<VersionedPromotion> Rows { get; } = [];
        public bool Duplicate { get; set; }
        public DateTimeOffset? VisibleAt { get; private set; }
        public Guid? After { get; private set; }
        public int Take { get; private set; }
        public PromotionStaffScope? Scope { get; private set; }
        /// <summary>The cities the staff member holds; the city scope follows them.</summary>
        public List<Guid> Cities { get; } = [City];
        public Task<IReadOnlyList<VersionedPromotion>> ListAsync(DateTimeOffset? riderVisibleAt, Guid? after, int take, CancellationToken ct,
            Guid? rider = null, PromotionStaffScope? staff = null)
        {
            VisibleAt = riderVisibleAt; After = after; Take = take; Scope = staff;
            return Task.FromResult<IReadOnlyList<VersionedPromotion>>(Rows.Where(x => staff is null || Cities.Contains(x.CityId)).Take(take).ToArray());
        }
        public Task<bool> ReachesAsync(PromotionStaffScope staff, Guid promotionId, CancellationToken ct) =>
            Task.FromResult(Rows.Any(x => x.Id == promotionId && Cities.Contains(x.CityId)));
        public Task<IReadOnlyList<Guid>> CitiesAsync(Guid actorId, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<Guid>>(Cities.ToArray());
        public Task<VersionedPromotion?> GetAsync(Guid id, CancellationToken ct) =>
            Task.FromResult(Rows.SingleOrDefault(x => x.Id == id));
        public Task<bool> CodeExistsAsync(string code, Guid? exceptId, CancellationToken ct) =>
            Task.FromResult(Duplicate || Rows.Any(x => x.Id != exceptId && x.Terms.Code == code));
        public void Add(VersionedPromotion promotion) => Rows.Add(promotion);
    }
    private sealed class Work : IUnitOfWork
    {
        public string? LockKey { get; private set; }
        public int Commits { get; private set; }
        public int Disposals { get; private set; }
        public Task<IWorkTransaction> BeginAsync(string lockKey, CancellationToken ct)
        { LockKey = lockKey; return Task.FromResult<IWorkTransaction>(new Transaction(this)); }
        public Task SaveAsync(CancellationToken ct) => Task.CompletedTask;
        private sealed class Transaction(Work owner) : IWorkTransaction
        {
            public Task CommitAsync(CancellationToken ct) { owner.Commits++; return Task.CompletedTask; }
            public ValueTask DisposeAsync() { owner.Disposals++; return ValueTask.CompletedTask; }
        }
    }
    private sealed class Commands : IIdempotentCommand
    {
        public string? ResourceLock { get; private set; }
        public string? Operation { get; private set; }
        public string? Key { get; private set; }
        public Guid Actor { get; private set; }
        public async Task<T> ExecuteAsync<T>(Guid actor, string operation, string key, object payload,
            string resourceLock, Func<Task<T>> execute, CancellationToken ct)
        { Actor = actor; Operation = operation; Key = key; ResourceLock = resourceLock; return await execute(); }
    }
    private sealed class Fixture
    {
        public Repository Repo { get; } = new();
        public Work Work { get; } = new();
        public Commands Commands { get; } = new();
        public PromotionCatalogService Service => new(Repo, Work, Commands, new Clock(), new PromotionQuotaPolicy(100, 2));
        public Task<Promotion> Create() => Service.CreateAsync(Actor("control", "eng-01.createPromotion"),
            Input, "test-idempotency-key", default);
    }

    [Fact]
    public async Task CreateUsesExistingIdempotencyPortAndConfiguredQuota()
    {
        var f = new Fixture();
        var result = await f.Create();
        Assert.Equal(1, result.Version);
        Assert.Equal("firstTrip", result.Eligibility);
        Assert.Equal(new Money(100, "YER"), result.MaximumDiscount);
        Assert.Equal(100, f.Repo.Rows.Single().Terms.TotalQuota);
        Assert.Equal(2, f.Repo.Rows.Single().Terms.PerActorQuota);
        Assert.Equal(Staff, f.Commands.Actor);
        Assert.Equal("createPromotion", f.Commands.Operation);
        Assert.Equal("test-idempotency-key", f.Commands.Key);
        Assert.Equal(PromotionCatalogService.CatalogLock, f.Commands.ResourceLock);
    }

    [Fact]
    public async Task CreationRejectsWrongCurrencyMixedDiscountAndDuplicateCode()
    {
        var f = new Fixture();
        var actor = Actor("control", "eng-01.createPromotion");
        foreach (var input in new[] { Input with { MaximumDiscount = new Money(1, "USD") },
                                      Input with { DiscountAmount = new Money(1, "YER") } })
            Assert.Equal(400, (await Assert.ThrowsAsync<AppFault>(() =>
                f.Service.CreateAsync(actor, input, "test-idempotency-key", default))).Status);
        Assert.Empty(f.Repo.Rows);
        await f.Create();
        Assert.Equal(409, (await Assert.ThrowsAsync<AppFault>(() => f.Create())).Status);
        Assert.Single(f.Repo.Rows);
    }

    [Fact]
    public async Task UpdatePreservesQuotaAndRejectsStaleVersion()
    {
        var f = new Fixture();
        var created = await f.Create();
        var actor = Actor("control", "eng-01.updatePromotion");
        var updated = await f.Service.UpdateAsync(actor, created.Id, Input with { Title = "Updated" }, 1, default);
        Assert.Equal(2, updated.Version);
        Assert.Equal("Updated", updated.Title);
        Assert.Equal(100, f.Repo.Rows.Single().Terms.TotalQuota);
        Assert.Equal(2, f.Repo.Rows.Single().Terms.PerActorQuota);
        Assert.Equal(PromotionCatalogService.CatalogLock, f.Work.LockKey);
        Assert.Equal(1, f.Work.Commits);
        Assert.Equal(412, (await Assert.ThrowsAsync<AppFault>(() =>
            f.Service.UpdateAsync(actor, created.Id, Input, 1, default))).Status);
        Assert.Equal(1, f.Work.Commits);
        Assert.Equal(2, f.Work.Disposals);
    }

    [Fact]
    public async Task StaffPermissionsAreSpecificAndRiderCannotWrite()
    {
        var f = new Fixture();
        foreach (var actor in new[] { Actor("rider", "eng-01.createPromotion"), Actor("control", "eng-01.listPromotions") })
            Assert.Equal(403, (await Assert.ThrowsAsync<AppFault>(() =>
                f.Service.CreateAsync(actor, Input, "test-idempotency-key", default))).Status);
        Assert.Null(f.Commands.Operation);
        Assert.Equal(403, (await Assert.ThrowsAsync<AppFault>(() =>
            f.Service.UpdateAsync(Actor("control", "eng-01.createPromotion"), Guid.NewGuid(), Input, 1, default))).Status);
        Assert.Null(f.Work.LockKey);
        Assert.Equal(403, (await Assert.ThrowsAsync<AppFault>(() =>
            f.Service.ListAsync(Actor("captain"), null, 25, default))).Status);
    }

    [Fact]
    public async Task ListUsesVisibilityAndStableCursorAndFailsClosedOnLeakedDisabledRow()
    {
        var f = new Fixture();
        var first = await f.Create();
        var second = await f.Service.CreateAsync(Actor("control", "eng-01.createPromotion"),
            Input with { Code = "SECOND" }, "other-idempotency-key", default);
        var page = await f.Service.ListAsync(Actor("rider"), null, 1, default);
        Assert.Single(page.Items);
        Assert.Equal(first.Id.ToString("N"), page.NextCursor);
        Assert.Equal(Now, f.Repo.VisibleAt);
        Assert.Equal(2, f.Repo.Take);
        await f.Service.ListAsync(Actor("control", "eng-01.listPromotions"), page.NextCursor, 25, default);
        Assert.Null(f.Repo.VisibleAt);
        Assert.Equal(first.Id, f.Repo.After);
        await f.Service.UpdateAsync(Actor("control", "eng-01.updatePromotion"), second.Id, Input with { Code = "SECOND", Enabled = false }, 1, default);
        Assert.Equal(503, (await Assert.ThrowsAsync<AppFault>(() =>
            f.Service.ListAsync(Actor("rider"), null, 25, default))).Status);
        Assert.Equal(400, (await Assert.ThrowsAsync<AppFault>(() =>
            f.Service.ListAsync(Actor("rider"), "bad", 25, default))).Status);
    }

    [Fact]
    public async Task StaffOfOneCityNeitherCreateNorReadNorChangeNorMoveIntoAnotherCity()
    {
        var f = new Fixture();
        var created = await f.Create();
        Assert.Equal(City, created.CityId);
        var page = await f.Service.ListAsync(Actor("control", "eng-01.listPromotions"), null, 25, default);
        Assert.Equal([City], page.CityIds);
        Assert.Equal(Staff, f.Repo.Scope!.ActorId);
        Assert.Equal("eng-01.listPromotions", f.Repo.Scope.Permission);
        Assert.Null((await f.Service.ListAsync(Actor("rider"), null, 25, default)).CityIds);
        Assert.Null(f.Repo.Scope);

        var update = Actor("control", "eng-01.updatePromotion");
        // Creating in, or moving into, a city the staff member does not hold.
        Assert.Equal(403, (await Assert.ThrowsAsync<AppFault>(() => f.Service.CreateAsync(Actor("control", "eng-01.createPromotion"),
            Input with { Code = "ELSEWHERE", CityId = OtherCity }, "elsewhere-idempotency", default))).Status);
        Assert.Equal(403, (await Assert.ThrowsAsync<AppFault>(() =>
            f.Service.UpdateAsync(update, created.Id, Input with { CityId = OtherCity }, 1, default))).Status);
        Assert.Equal(400, (await Assert.ThrowsAsync<AppFault>(() => f.Service.CreateAsync(Actor("control", "eng-01.createPromotion"),
            Input with { Code = "NOCITY", CityId = Guid.Empty }, "nocity-idempotency", default))).Status);
        Assert.Single(f.Repo.Rows);

        // Once the staff member holds only the other city, this promotion is missing for them, whatever its version.
        f.Repo.Cities.Clear(); f.Repo.Cities.Add(OtherCity);
        Assert.Empty((await f.Service.ListAsync(Actor("control", "eng-01.listPromotions"), null, 25, default)).Items);
        Assert.Equal(404, (await Assert.ThrowsAsync<AppFault>(() =>
            f.Service.UpdateAsync(update, created.Id, Input with { Enabled = false }, 1, default))).Status);
        Assert.Equal(404, (await Assert.ThrowsAsync<AppFault>(() =>
            f.Service.UpdateAsync(update, created.Id, Input with { Enabled = false }, 7, default))).Status);
        var row = f.Repo.Rows.Single();
        Assert.Equal(1, row.Version);
        Assert.True(row.Enabled);
        Assert.Equal(City, row.CityId);

        // The owner holds both and may move it.
        f.Repo.Cities.Add(City);
        var moved = await f.Service.UpdateAsync(update, created.Id, Input with { CityId = OtherCity }, 1, default);
        Assert.Equal(OtherCity, moved.CityId);
    }
}
