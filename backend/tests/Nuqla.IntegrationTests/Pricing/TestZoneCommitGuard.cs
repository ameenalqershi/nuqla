using Nuqla.Application.Pricing;
using Nuqla.Domain.Pricing;

namespace Nuqla.IntegrationTests.Pricing;

// Isolated pricing tests intentionally have no geography storage.
// Never register this stand-in in production or cross-module storage tests.
internal sealed class TestZoneCommitGuard : IPricingZoneCommitGuard, IPricingFleetCommitGuard
{
    public Task RequireCurrentAsync(FareRouteEvidence evidence, CancellationToken ct) =>
        Task.CompletedTask;
    public Task RequireCurrentAsync(Guid categoryId, long categoryVersion, int seats, CancellationToken ct) =>
        Task.CompletedTask;
}
