using Nuqla.Application.Common;
using Nuqla.Application.Geography;
using Nuqla.Application.Identity;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Geography;

namespace Nuqla.IntegrationTests.Geography;

// Application-port tests. These doubles do not qualify PostgreSQL persistence,
// HTTP authorization, or concurrency across processes.
public sealed class GeographyApplicationTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
    private static AuthenticatedActor Actor(string role, params string[] permissions) =>
        new(Guid.NewGuid(), Guid.NewGuid(), role, permissions);
    private static LocationUpdate Update(long sequence = 1, int seconds = 0) =>
        new(new(15.35, 44.2), Now.AddSeconds(seconds), 10, sequence);
    private static ZoneInput Input(Guid city) => new("Test zone",
        [new(15,44), new(15,45), new(16,45), new(16,44)], true, city, 10000);

    [Fact]
    public async Task Captain_tracking_is_actor_scoped_and_rejects_replay()
    {
        var repo = new TrackingPort();
        var tx = new Work();
        var service = new TrackingService(repo, tx, new Clock(),
            new(TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(2), 50));
        var captain = Actor("captain");
        var other = Actor("captain");
        await service.UpdateOwnLocationAsync(captain, Update(), default);
        await service.UpdateOwnLocationAsync(other, Update(), default);
        var replay = await Assert.ThrowsAsync<AppFault>(() => service.UpdateOwnLocationAsync(captain, Update(), default));
        Assert.Equal(409, replay.Status);
        Assert.Equal("state_conflict", replay.Code);
        Assert.Equal(2, tx.Commits);
        Assert.Equal("captain-location:" + captain.Id, tx.Keys.Last());
        Assert.Equal(2, repo.Locations.Count);
        Assert.Equal(1, repo.Locations[captain.Id].Sequence);
        await service.UpdateOwnLocationAsync(captain, Update(2), default);
        Assert.Equal(2, repo.Locations[captain.Id].Sequence);
        Assert.Equal(1, repo.Locations[other.Id].Sequence);
    }

    [Fact]
    public async Task Tracking_rejects_unauthorized_and_invalid_requests_before_write()
    {
        var repo = new TrackingPort();
        var tx = new Work();
        var service = new TrackingService(repo, tx, new Clock(),
            new(TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(2), 50));
        foreach (var role in new[] {"rider", "control", "unknown"})
            Assert.Equal(403, (await Assert.ThrowsAsync<AppFault>(() => service.UpdateOwnLocationAsync(Actor(role), Update(), default))).Status);
        Assert.Empty(tx.Keys);
        var actor = Actor("captain");
        Assert.Equal(400, (await Assert.ThrowsAsync<AppFault>(() => service.UpdateOwnLocationAsync(actor, Update(seconds: -31), default))).Status);
        Assert.Equal(400, (await Assert.ThrowsAsync<AppFault>(() => service.UpdateOwnLocationAsync(actor, Update() with {Point = new(91, 0)}, default))).Status);
        Assert.Equal(400, (await Assert.ThrowsAsync<AppFault>(() => service.UpdateOwnLocationAsync(actor, Update() with {AccuracyMeters = 51}, default))).Status);
        Assert.Equal(0, tx.Commits);
        Assert.Empty(repo.Locations);
    }

    [Fact]
    public async Task Shared_tracking_participant_stages_only_and_requires_existing_lock()
    {
        var repo = new TrackingPort { WriteAllowed = false };
        var work = new Work();
        var service = new TrackingService(repo, work, new Clock(),
            new(TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(2), 50));
        var actor = Actor("captain");
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.StageOwnLocationAsync(actor, Update(), default));
        Assert.Empty(repo.Locations);
        repo.WriteAllowed = true;
        var staged = await service.StageOwnLocationAsync(actor, Update(), default);
        Assert.Equal(1, staged.Sequence);
        Assert.Equal(staged, repo.Locations[actor.Id]);
        Assert.Equal(409, (await Assert.ThrowsAsync<AppFault>(() =>
            service.StageOwnLocationAsync(actor, Update(), default))).Status);
        Assert.Equal(400, (await Assert.ThrowsAsync<AppFault>(() =>
            service.StageOwnLocationAsync(actor, Update(2, seconds: 1), default))).Status);
        Assert.Equal(403, (await Assert.ThrowsAsync<AppFault>(() =>
            service.StageOwnLocationAsync(actor with {SessionId = Guid.Empty}, Update(2), default))).Status);
        Assert.Empty(work.Keys);
        Assert.Equal(0, work.Commits);
        Assert.Equal(1, repo.Locations[actor.Id].Sequence);
    }

    [Fact]
    public async Task Zone_commands_require_permissions_and_enforce_versions()
    {
        var repo = new ZonePort();
        var tx = new Work();
        var commands = new Commands();
        var service = new ZoneService(repo, tx, commands);
        var admin = Actor("control", "map-01.createZone", "map-01.updateZone", "map-01.listZones");
        var city = Guid.NewGuid();
        var input = Input(city);
        Assert.Equal(403, (await Assert.ThrowsAsync<AppFault>(() => service.CreateAsync(Actor("control"), input, "test-key-123456789", default))).Status);
        Assert.Equal(403, (await Assert.ThrowsAsync<AppFault>(() => service.CreateAsync(Actor("rider", "map-01.createZone"), input, "test-key-123456789", default))).Status);
        Assert.Empty(repo.Zones);
        var zone = await service.CreateAsync(admin, input, "test-key-123456789", default);
        Assert.Equal(admin.Id, commands.Actor);
        Assert.Equal("createZone", commands.Operation);
        Assert.Equal(1, zone.Version);
        var updated = await service.UpdateAsync(admin, zone.Id, input with {Enabled = false}, 1, default);
        Assert.Equal(2, updated.Version);
        Assert.False(updated.Enabled);
        Assert.Equal(412, (await Assert.ThrowsAsync<AppFault>(() => service.UpdateAsync(admin, zone.Id, input, 1, default))).Status);
        Assert.Equal(404, (await Assert.ThrowsAsync<AppFault>(() => service.UpdateAsync(admin, Guid.NewGuid(), input, 1, default))).Status);
        Assert.Equal(1, tx.Commits);
        Assert.False(repo.Zones[zone.Id].Enabled);
        Assert.Equal(403, (await Assert.ThrowsAsync<AppFault>(() => service.ListAsync(Actor("control"), null, null, 10, default))).Status);
        Assert.Single((await service.ListAsync(admin, city, null, 10, default)).Items);
        Assert.Empty((await service.ListAsync(admin, Guid.NewGuid(), null, 10, default)).Items);
    }

    [Fact]
    public async Task Zone_validation_and_pagination_are_applied_at_service_boundary()
    {
        var repo = new ZonePort();
        var service = new ZoneService(repo, new Work(), new Commands());
        var admin = Actor("control", "map-01.createZone", "map-01.listZones");
        var city = Guid.NewGuid();
        var input = Input(city);
        Assert.Equal(400, (await Assert.ThrowsAsync<AppFault>(() => service.CreateAsync(admin, input with {Polygon = [new(0,0), new(1,1), new(0,1), new(1,0)]}, "test-key-123456789", default))).Status);
        Assert.Empty(repo.Zones);
        await service.CreateAsync(admin, input, "test-key-123456789", default);
        await service.CreateAsync(admin, input with {Name = "Second"}, "test-key-987654321", default);
        var first = await service.ListAsync(admin, city, null, 1, default);
        Assert.Single(first.Items);
        Assert.NotNull(first.NextCursor);
        var second = await service.ListAsync(admin, city, first.NextCursor, 1, default);
        Assert.Single(second.Items);
        Assert.NotEqual(first.Items[0].Id, second.Items[0].Id);
        Assert.Null(second.NextCursor);
        Assert.Equal(400, (await Assert.ThrowsAsync<AppFault>(() => service.ListAsync(admin, city, "bad", 1, default))).Status);
    }

    private sealed class Clock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class TrackingPort : ITrackingRepository
    {
        public Dictionary<Guid, LocationObservation> Locations { get; } = [];
        public bool WriteAllowed { get; set; } = true;
        public Task<LocationObservation?> GetLatestAsync(Guid captainId, CancellationToken ct) =>
            Task.FromResult(Locations.GetValueOrDefault(captainId));
        public Task RequireWriteTransactionAsync(Guid captainId, CancellationToken ct) =>
            WriteAllowed ? Task.CompletedTask : throw new InvalidOperationException("Missing caller lock.");
        public Task StoreLatestAsync(Guid captainId, LocationObservation observation, CancellationToken ct)
        { Locations[captainId] = observation; return Task.CompletedTask; }
    }

    private sealed class ZonePort : IZoneRepository
    {
        public Dictionary<Guid, ServiceZone> Zones { get; } = [];
        public Task<IReadOnlyList<ServiceZone>> ListAsync(Guid? cityId, Guid? after, int take, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<ServiceZone>>(Zones.Values.Where(z =>
                (!cityId.HasValue || z.CityId == cityId) && (!after.HasValue || z.Id.CompareTo(after.Value) > 0))
                .OrderBy(z => z.Id).Take(take).ToArray());
        public Task<ServiceZone?> GetAsync(Guid id, CancellationToken ct) => Task.FromResult(Zones.GetValueOrDefault(id));
        public void Add(ServiceZone zone) => Zones.Add(zone.Id, zone);
        public void Replace(ServiceZone zone) => Zones[zone.Id] = zone;
    }

    private sealed class Work : IUnitOfWork
    {
        public List<string> Keys { get; } = [];
        public int Commits { get; private set; }
        public Task<IWorkTransaction> BeginAsync(string lockKey, CancellationToken ct)
        { Keys.Add(lockKey); return Task.FromResult<IWorkTransaction>(new Transaction(this)); }
        public Task SaveAsync(CancellationToken ct) => throw new NotSupportedException();
        private sealed class Transaction(Work owner) : IWorkTransaction
        {
            public Task CommitAsync(CancellationToken ct) { owner.Commits++; return Task.CompletedTask; }
            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }
    }

    private sealed class Commands : IIdempotentCommand
    {
        public Guid Actor { get; private set; }
        public string? Operation { get; private set; }
        public Task<T> ExecuteAsync<T>(Guid actor, string operation, string key, object payload,
            string resourceLock, Func<Task<T>> execute, CancellationToken ct)
        { Actor = actor; Operation = operation; return execute(); }
    }
}
