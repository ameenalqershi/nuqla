using Microsoft.Extensions.DependencyInjection;
using Nuqla.Application.Common;
using Nuqla.Application.Fleet;
using Nuqla.Application.Pricing;

namespace Nuqla.Infrastructure.Pricing;

/// <summary>A fresh scope is essential: quoteFare may already hold its own
/// idempotency transaction. Do not nest EF transactions or retain the fleet
/// advisory lock across external routing calls.</summary>
public sealed class ScopedFareCandidateDiscovery(IServiceScopeFactory scopes):IFareCandidateDiscovery
{
    public async Task<FleetCandidatePage> ReadAsync(Guid categoryId,int passengers,int scanLimit,
        TimeSpan presenceLimit,CancellationToken ct)
    {
        await using var scope=scopes.CreateAsyncScope();
        var fleet=scope.ServiceProvider.GetRequiredService<FleetDispatchService>();
        var work=scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        return await fleet.FindCandidatesWithEvidenceAsync(work,categoryId,passengers,null,
            scanLimit,presenceLimit,ct);
    }
}
