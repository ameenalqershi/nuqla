using Nuqla.Application.Common;
using Nuqla.Application.Fleet;
using Nuqla.Application.Identity;
using Nuqla.Domain.Fleet;

namespace Nuqla.IntegrationTests.Fleet;

public sealed class ScopedFleetVehicleReaderTests
{
    private static readonly AuthenticatedActor Actor = new(Guid.NewGuid(), Guid.NewGuid(), "control", ["cap-02.listVehicles"]);

    [Fact]
    public async Task InvalidRequestNeverQueriesAuthority()
    {
        var authority = new ScopeSource();
        var reader = new ScopedFleetVehicleReader(null!, authority);
        foreach (var actor in new[] { Actor with { Role = "rider" }, Actor with { Permissions = [] }, Actor with { SessionId = Guid.Empty } })
        {
            var error = await Assert.ThrowsAsync<AppFault>(() => reader.ListAsync(actor, new(null, null, null), null, 25, default));
            Assert.Equal(403, error.Status);
        }
        var invalid = await Assert.ThrowsAsync<AppFault>(() => reader.ListAsync(Actor, new(null, null, null), "invalid", 25, default));
        Assert.Equal(400, invalid.Status);
        Assert.Equal(0, authority.Calls);
    }

    [Fact]
    public async Task EmptyAuthorizedPagePreservesAllFilters()
    {
        var authority = new ScopeSource();
        var reader = new ScopedFleetVehicleReader(null!, authority);
        var filter = new FleetVehicleFilter(Guid.NewGuid(), Guid.NewGuid(), "pending");
        var cursor = Guid.NewGuid();
        var result = await reader.ListAsync(Actor, filter, cursor.ToString("N"), 25, default);
        Assert.Empty(result.Items);
        Assert.Null(result.NextCursor);
        Assert.Equal(filter, authority.Filter);
        Assert.Equal(cursor, authority.After);
        Assert.Equal(26, authority.Take);
    }

    [Fact]
    public async Task InconsistentAuthorityPageFailsBeforeCatalogRead()
    {
        var category = Guid.NewGuid();
        var city = Guid.NewGuid();
        var scope = new FleetVehicleScope(Guid.NewGuid(), Guid.NewGuid(), city, category, "pending", 2, 1, 1);
        var authority = new ScopeSource();
        var reader = new ScopedFleetVehicleReader(null!, authority);
        foreach (var page in new FleetVehicleScope[][] {
            [scope, scope], [scope with { CityId = Guid.NewGuid() }],
            [scope with { CategoryId = Guid.NewGuid() }], [scope with { DocumentStatus = "approved" }],
            [scope with { DetailsVersion = 3 }], [scope with { ScopeVersion = 0 }] })
        {
            authority.Page = page;
            var error = await Assert.ThrowsAsync<AppFault>(() =>
                reader.ListAsync(Actor, new(city, category, "pending"), null, 25, default));
            Assert.Equal(409, error.Status);
        }
    }

    [Fact]
    public async Task ReadRequiresUnchangedScopeAndVehicleVersion()
    {
        var category = new FleetCategory(Guid.NewGuid(), "Economy", 4, true, null);
        var vehicle = new RegisteredVehicle(Guid.NewGuid(), Guid.NewGuid(), category,
            "Make", "Model", "Plate", "White", 4, 2020);
        var scope = new FleetVehicleScope(vehicle.Id, vehicle.CaptainId, Guid.NewGuid(), category.Id,
            "pending", vehicle.Version, vehicle.DetailsVersion, 1);
        var authority = new ScopeSource { Page = [scope], Current = scope };
        var reader = new ScopedFleetVehicleReader(new Catalog(vehicle), authority);
        var filter = new FleetVehicleFilter(scope.CityId, category.Id, "pending");
        var result = await reader.ListAsync(Actor, filter, null, 25, default);
        Assert.Equal(vehicle.Id, Assert.Single(result.Items).Id);
        authority.Current = scope with { ScopeVersion = 2 };
        Assert.Equal(409, (await Assert.ThrowsAsync<AppFault>(() =>
            reader.ListAsync(Actor, filter, null, 25, default))).Status);
        authority.Current = scope;
        vehicle.Update(1, category, "Make", "Model", "New plate", "White", 4, 2020);
        Assert.Equal(409, (await Assert.ThrowsAsync<AppFault>(() =>
            reader.ListAsync(Actor, filter, null, 25, default))).Status);
    }

    private sealed class Catalog(RegisteredVehicle vehicle) : IFleetCatalogStore
    {
        public Task<RegisteredVehicle?> ReadVehicleByIdAsync(Guid id, CancellationToken ct) =>
            Task.FromResult<RegisteredVehicle?>(vehicle.Id == id ? vehicle : null);
        public Task<FleetCategory?> CategoryAsync(Guid id, CancellationToken ct) => throw new NotSupportedException();
        public Task<RegisteredVehicle?> VehicleForCaptainAsync(Guid id, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<FleetCategory>> CategoriesAsync(Guid? after, int take, bool enabledOnly, CancellationToken ct) =>
            throw new NotSupportedException();
        public void Add(RegisteredVehicle item) => throw new NotSupportedException();
    }

    internal sealed class ScopeSource : IFleetVehicleReadAuthority
    {
        public int Calls { get; private set; }
        public FleetVehicleFilter? Filter { get; private set; }
        public Guid? After { get; private set; }
        public int Take { get; private set; }
        public IReadOnlyList<FleetVehicleScope> Page { get; set; } = [];
        public FleetVehicleScope? Current { get; set; }
        public Task<IReadOnlyList<FleetVehicleScope>> ListAsync(AuthenticatedActor actor, FleetVehicleFilter filter,
            Guid? after, int take, CancellationToken ct)
        {
            Calls++;
            Filter = filter;
            After = after;
            Take = take;
            return Task.FromResult(Page);
        }
        public Task<FleetVehicleScope?> ResolveAsync(AuthenticatedActor actor, FleetVehicleFilter filter, Guid vehicleId,
            CancellationToken ct) => Task.FromResult(Current);
    }
}
