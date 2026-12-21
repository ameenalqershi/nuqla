using Microsoft.EntityFrameworkCore;
using Nuqla.Domain.Authorization;
using Nuqla.Domain.CaptainOnboarding;
using Nuqla.Domain.Finance;
using Nuqla.Domain.Fleet;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Pricing;
using Nuqla.Domain.Promotions;
using Nuqla.Domain.Safety;
using Nuqla.Domain.Support;
using Nuqla.Domain.Trips;
using Nuqla.Infrastructure.Geography;

namespace Nuqla.Infrastructure.Authorization;

/// <summary>Resources one staff member may reach with one permission: their exact
/// live grants, plus everything inside their assigned city. A revoked exact grant
/// always wins. The caller still checks the account permission and session.</summary>
public static class StaffScope
{
    public static IQueryable<Guid> Resources(DbContext db,Guid actor,string permission,string kind,DateTimeOffset now)
    {
        var grants=db.Set<ResourceGrant>().AsNoTracking().Where(g=>g.ActorId==actor&&g.Permission==permission&&g.ResourceKind==kind);
        var exact=grants.Where(g=>g.RevokedAt==null&&g.GrantedAt<=now).Select(g=>g.ResourceId);
        if(InCity(db,actor,kind) is not {} city)return exact;
        return exact.Union(city.Where(id=>!grants.Any(g=>g.ResourceId==id&&g.RevokedAt!=null)));
    }

    /// <summary>Tickets of the staff member's city. A rider has no city, so a rider
    /// ticket without a trip is open to every city's support. Null without staff storage.</summary>
    public static IQueryable<Guid>? Tickets(DbContext db,Guid actor)
    {
        if(InCity(db,actor,"trip") is not {} trips||InCity(db,actor,"captain") is not {} captains)return null;
        var staff=db.Set<StaffAssignment>().AsNoTracking().Where(a=>a.ActorId==actor);
        return db.Set<SupportTicket>().AsNoTracking().Where(t=>staff.Any(a=>a.CityId==null)||staff.Any()&&(t.TripId!=null?trips.Contains(t.TripId.Value):
            t.RequesterRole==TicketRequesterRole.Rider||captains.Contains(t.RequesterId))).Select(t=>t.Id);
    }

    private static IQueryable<Guid>? InCity(DbContext db,Guid actor,string kind)
    {
        if(db.Model.FindEntityType(typeof(StaffAssignment)) is null)return null;
        var staff=db.Set<StaffAssignment>().AsNoTracking().Where(a=>a.ActorId==actor);
        var captains=db.Set<UserAccount>().AsNoTracking().Where(c=>c.Role=="captain"&&staff.Any(a=>a.CityId==null||
            db.Set<CaptainRegistrationRecord>().Any(r=>r.CaptainId==c.Id&&r.CityId==a.CityId))).Select(c=>c.Id);
        return kind switch
        {
            "captain"=>captains,
            // A rider belongs to the cities they travelled in; one without a trip is open to every city.
            "rider"=>db.Set<UserAccount>().AsNoTracking().Where(r=>r.Role=="rider"&&(staff.Any(a=>a.CityId==null)||staff.Any()&&(
                !db.Set<TripLifecycle>().Any(t=>t.RiderId==r.Id)||
                db.Set<TripLifecycle>().Any(t=>t.RiderId==r.Id&&InCity(db,actor,"trip")!.Contains(t.Id))))).Select(r=>r.Id),
            "trip"=>db.Set<TripLifecycle>().AsNoTracking().Where(t=>staff.Any(a=>a.CityId==null||
                db.Set<ServiceZoneRow>().Any(z=>z.Id==t.ZoneId&&z.CityId==a.CityId))).Select(t=>t.Id),
            "settlement"=>db.Set<CashSettlementDraft>().AsNoTracking().Where(d=>captains.Contains(d.CaptainId)).Select(d=>d.Id),
            "approval"=>db.Set<CashSettlementApproval>().AsNoTracking().Where(p=>db.Set<CashSettlementDraft>()
                .Any(d=>d.Id==p.SettlementId&&captains.Contains(d.CaptainId))).Select(p=>p.Id),
            "tariff"=>db.Set<FareTariff>().AsNoTracking().Where(t=>staff.Any(a=>a.CityId==null||
                db.Set<ServiceZoneRow>().Any(z=>z.Id==t.ZoneId&&z.CityId==a.CityId))).Select(t=>t.Id).Distinct(),
            // Every promotion belongs to exactly one city.
            "promotion"=>db.Set<VersionedPromotion>().AsNoTracking().Where(p=>staff.Any(a=>a.CityId==null||a.CityId==p.CityId)).Select(p=>p.Id),
            // Like tickets: a rider without a trip has no city, so every city's safety staff sees the report.
            "incident"=>db.Set<Incident>().AsNoTracking().Where(i=>staff.Any(a=>a.CityId==null)||staff.Any()&&(
                i.TripId!=null?InCity(db,actor,"trip")!.Contains(i.TripId.Value):
                i.ReporterRole=="rider"||captains.Contains(i.ReporterId!.Value))).Select(i=>i.Id),
            // Categories serve every city; the two-person rule limits who may decide.
            "category"=>db.Set<FleetCategory>().AsNoTracking().Where(_=>staff.Any()).Select(c=>c.Id),
            _=>null,
        };
    }
}
