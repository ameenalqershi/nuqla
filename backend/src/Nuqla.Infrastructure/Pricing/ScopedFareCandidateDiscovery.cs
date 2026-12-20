using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Nuqla.Application.Common;
using Nuqla.Application.Fleet;
using Nuqla.Application.Pricing;
using Nuqla.Domain.Geography;
using Nuqla.Infrastructure.Dispatch;
using Nuqla.Infrastructure.Geography;
using Nuqla.Infrastructure.Persistence;

namespace Nuqla.Infrastructure.Pricing;

/// <summary>A fresh scope is essential: quoteFare may already hold its own
/// idempotency transaction. Do not nest EF transactions or retain the fleet
/// advisory lock across external routing calls.</summary>
public sealed class ScopedFareCandidateDiscovery(IServiceScopeFactory scopes):IFareCandidateDiscovery
{
    public async Task<FleetCandidatePage> ReadAsync(Guid categoryId,int passengers,GeoCoordinate pickup,int scanLimit,
        TimeSpan presenceLimit,CancellationToken ct)
    {
        await using var scope=scopes.CreateAsyncScope();
        var fleet=scope.ServiceProvider.GetRequiredService<FleetDispatchService>();
        var work=scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        var page=await fleet.FindCandidatesWithEvidenceAsync(work,categoryId,passengers,null,
            scanLimit,presenceLimit,ct);
        // A host without dispatch has no search radius.
        if(page.Candidates.Count==0||scope.ServiceProvider.GetService<DispatchRuleService>() is not {} dispatch)return page;
        var radius=(await dispatch.CurrentAsync(ct)).Values.RadiusMeters;
        var ids=page.Candidates.Select(c=>c.CaptainId).ToArray();
        var near=(await scope.ServiceProvider.GetRequiredService<NuqlaDbContext>().Set<CaptainLocationRow>().AsNoTracking()
                .Where(l=>ids.Contains(l.CaptainId)).ToListAsync(ct))
            .Where(l=>pickup.DistanceMetersTo(new(l.Latitude,l.Longitude))<=radius).Select(l=>l.CaptainId).ToHashSet();
        return page with{Candidates=[..page.Candidates.Where(c=>near.Contains(c.CaptainId))]};
    }
}
