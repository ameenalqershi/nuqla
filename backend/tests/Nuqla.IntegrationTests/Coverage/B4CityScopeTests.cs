using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Nuqla.Api.Http;
using Nuqla.Application.CaptainOnboarding;
using Nuqla.Application.Fleet;
using Nuqla.Application.Identity;
using Nuqla.Application.Reporting;
using Nuqla.Domain.Administration;
using Nuqla.Domain.Authorization;
using Nuqla.Domain.CaptainOnboarding;
using Nuqla.Domain.Reporting;
using Nuqla.Domain.Support;
using Nuqla.Infrastructure.CaptainOnboarding;
using Nuqla.Infrastructure.Persistence;

namespace Nuqla.IntegrationTests.Coverage;

/// <summary>City scope for staff, round 4: captain documents, dispatch candidates, fraud reviews, report
/// exports, notices and the dashboard. Reuses the two-city world of B2Cities: "ctl" works for the first
/// city, "far" for the second, "nocity" has every permission and no assignment, the owner covers every city.
/// Fixture people are invented.</summary>
public sealed class B4CityScopeTests
{
    private static async Task<(Guid Mine,Guid Theirs)> PendingDocuments(B2Cities c)
    {
        await using var scope=c.W.Factory.Services.CreateAsyncScope();
        var policy=scope.ServiceProvider.GetRequiredService<DocumentRequirements>();
        var kind=policy.CaptainKinds.First();
        var now=DateTimeOffset.UtcNow;
        var mine=new DocumentReview(Guid.NewGuid(),c.Captain1,null,null,kind,Guid.NewGuid(),now.AddMinutes(-5),now.AddDays(30));
        var theirs=new DocumentReview(Guid.NewGuid(),c.Captain2,null,null,kind,Guid.NewGuid(),now.AddMinutes(-5),now.AddDays(30));
        // Submitted the way the captain command does: through the review store, under the fleet lock.
        await using var db=c.W.Db();
        await using(var unit=await new EfUnitOfWork(db).BeginAsync(FleetTransaction.LockKey,default))
        {
            var store=new CaptainReviewStore(db,policy,TimeProvider.System);
            await store.StageSubmissionAsync(mine,default);await db.SaveChangesAsync();
            await store.StageSubmissionAsync(theirs,default);await db.SaveChangesAsync();
            await unit.CommitAsync(default);
        }
        return (mine.Id,theirs.Id);
    }

    [PostgresFact]
    public async Task Captain_documents_of_another_city_are_neither_listed_read_nor_decided()
    {
        await using var w=await BWorld.CreateAsync("b4docs");
        var c=await B2Cities.CreateAsync(w);
        var (mine,theirs)=await PendingDocuments(c);
        B2Cities.Sees(await c.Ok("ctl","GET",$"/api/v1/captains/{c.Captain1}/documents"),[mine],[theirs],"ctl own documents");
        B2Cities.Sees(await c.Ok("far","GET",$"/api/v1/captains/{c.Captain2}/documents"),[theirs],[mine],"far own documents");
        B2Cities.Sees(await c.Ok("owner","GET",$"/api/v1/captains/{c.Captain2}/documents"),[theirs],[mine],"owner documents");
        foreach(var who in new[]{"ctl","nocity"})
        {
            await c.Refused(who,"GET",$"/api/v1/captains/{c.Captain2}/documents");
            await c.Refused(who,"POST",$"/api/v1/documents/{theirs}/decision","{\"decision\":\"approve\"}",1);
            await c.Refused(who,"POST",$"/api/v1/documents/{theirs}/decision","{\"decision\":\"reject\",\"reasonCode\":\"unclear\",\"reuploadInstructions\":\"test\"}",1);
        }
        await c.Refused("nocity","GET",$"/api/v1/captains/{c.Captain1}/documents");
        var after=await w.Read(db=>db.Set<DocumentReview>().AsNoTracking().SingleAsync(d=>d.Id==theirs));
        Assert.Equal((DocumentReviewState.Pending,1L,(Guid?)null,(Guid?)null),(after.State,after.Version,after.ReviewerId,after.AuditId));
        Assert.Equal(0,await w.Read(db=>db.Set<AuditEntry>().CountAsync(a=>a.Action.StartsWith("document."))));
    }

    [PostgresFact]
    public async Task Dispatch_candidates_of_another_city_trip_are_refused_before_its_state_is_read()
    {
        await using var w=await BWorld.CreateAsync("b4cand");
        var c=await B2Cities.CreateAsync(w);
        foreach(var who in new[]{"ctl","nocity"})await c.Refused(who,"GET",$"/api/v1/trips/{c.Trip2}/candidates");
        // The other city's staff pass the scope and meet the trip's state instead: a started trip is not reassigned.
        await w.Expect(409,"far","GET",$"/api/v1/trips/{c.Trip2}/candidates",code:"state_conflict");
        await w.Expect(409,"owner","GET",$"/api/v1/trips/{c.Trip2}/candidates",code:"state_conflict");
    }

    private static async Task<(Guid Rider1,Guid Rider2,Guid Captain2)> Reviews(B2Cities c)
    {
        var now=DateTimeOffset.UtcNow.AddMinutes(-1);
        var r1=new RiskReview("duplicate_payment",Guid.NewGuid(),c.Rider1,"rider",5_000,"test one",now);
        var r2=new RiskReview("duplicate_payment",Guid.NewGuid(),c.Rider2,"rider",5_000,"test two",now);
        var k2=new RiskReview("unusual_withdrawal",Guid.NewGuid(),c.Captain2,"captain",9_000,"test three",now);
        await using var db=c.W.Db();
        db.AddRange(r1,r2,k2);
        await db.SaveChangesAsync();
        return (r1.Id,r2.Id,k2.Id);
    }

    [PostgresFact]
    public async Task Fraud_reviews_of_another_city_are_neither_listed_read_nor_decided()
    {
        await using var w=await BWorld.CreateAsync("b4fraud");
        var c=await B2Cities.CreateAsync(w);
        var (mine,rider2,captain2)=await Reviews(c);
        B2Cities.Sees(await c.Ok("ctl","GET","/api/v1/fraud-reviews?limit=100"),[mine],[rider2,captain2],"ctl reviews");
        B2Cities.Sees(await c.Ok("far","GET","/api/v1/fraud-reviews?limit=100"),[rider2,captain2],[mine],"far reviews");
        B2Cities.Sees(await c.Ok("owner","GET","/api/v1/fraud-reviews?limit=100"),[mine,rider2,captain2],[],"owner reviews");
        var (s,body)=await w.Send("nocity","GET","/api/v1/fraud-reviews?limit=100");
        Assert.True(s is 200 or 403,$"nocity reviews: {s} {body}");
        if(s==200)B2Cities.Sees(body,[],[mine,rider2,captain2],"nocity reviews");

        foreach(var who in new[]{"ctl","nocity"})
            foreach(var id in new[]{rider2,captain2})
            {
                await c.Refused(who,"GET",$"/api/v1/fraud-reviews/{id}");
                await c.Refused(who,"POST",$"/api/v1/fraud-reviews/{id}/decision","{\"decision\":\"approve\"}",1);
                await c.Refused(who,"POST",$"/api/v1/fraud-reviews/{id}/decision","{\"decision\":\"reject\",\"reasonCode\":\"confirmed_fraud\"}",1);
            }
        await c.Refused("nocity","POST",$"/api/v1/fraud-reviews/{mine}/decision","{\"decision\":\"approve\"}",1);
        var rows=await w.Read(db=>db.Set<RiskReview>().AsNoTracking().ToListAsync());
        Assert.All(rows,r=>Assert.Equal((RiskReviewStatus.Pending,1L,(Guid?)null),(r.Status,r.Version,r.DecidedBy)));
        Assert.Equal(0,await w.Read(db=>db.Set<AuditEntry>().CountAsync(a=>a.Action=="risk.decide")));

        // The other city's staff decide it, once; the same decision again meets the new state.
        var read=await c.Ok("far","GET",$"/api/v1/fraud-reviews/{rider2}");
        Assert.Equal(1,B2Cities.Version(read));
        await c.Ok("far","POST",$"/api/v1/fraud-reviews/{rider2}/decision","{\"decision\":\"reject\",\"reasonCode\":\"confirmed_fraud\"}",1);
        var (again,_)=await w.Send("far","POST",$"/api/v1/fraud-reviews/{rider2}/decision","{\"decision\":\"approve\"}",1);
        Assert.True(again is 409 or 412,$"second decision: {again}");
        var decided=await w.Read(db=>db.Set<RiskReview>().AsNoTracking().SingleAsync(r=>r.Id==rider2));
        Assert.Equal((RiskReviewStatus.Confirmed,2L,(Guid?)w.People["far"].Id,"confirmed_fraud"),(decided.Status,decided.Version,decided.DecidedBy,decided.ReasonCode));
        Assert.Equal(1,await w.Read(db=>db.Set<AuditEntry>().CountAsync(a=>a.Action=="risk.decide"&&a.ResourceId==rider2)));
    }

    private static string Export(Guid? city)
    {
        var from=DateTimeOffset.UtcNow.AddDays(-1).ToString("O");var to=DateTimeOffset.UtcNow.AddHours(1).ToString("O");
        return "{\"kind\":\"trips\",\"from\":\""+from+"\",\"to\":\""+to+"\",\"exportFormat\":\"csv\""+(city is {} id?",\"cityId\":\""+id+"\"":"")+"}";
    }

    [PostgresFact]
    public async Task Report_exports_of_another_city_are_neither_created_nor_downloaded()
    {
        await using var w=await BWorld.CreateAsync("b4export");
        var c=await B2Cities.CreateAsync(w);
        await c.Refused("ctl","POST","/api/v1/reports/exports",Export(w.Elsewhere));
        await c.Refused("far","POST","/api/v1/reports/exports",Export(w.City));
        await c.Refused("nocity","POST","/api/v1/reports/exports",Export(null));
        await c.Refused("nocity","POST","/api/v1/reports/exports",Export(w.City));
        Assert.Equal(0,await w.Read(db=>db.Set<ReportExport>().CountAsync()));

        // An export without a city is accepted from city staff (LiveReportSource.AllowsAsync), and its rows are
        // read inside the staff member's own city (CityAsync: the staff city wins over the selection).
        var job=B2Cities.Id(await c.Ok("ctl","POST","/api/v1/reports/exports",Export(null)));
        var stored=await w.Read(db=>db.Set<ReportExport>().AsNoTracking().SingleAsync());
        Assert.Equal((job,w.People["ctl"].Id,(Guid?)null),(stored.Id,stored.OwnerId,stored.Selection.CityId));
        await using(var scope=w.Factory.Services.CreateAsyncScope())
        {
            var rows=scope.ServiceProvider.GetRequiredService<IReportRows>();
            // The source checks the session itself, so it is asked with the one this person signed in with.
            var actor=Assert.IsType<AuthenticatedActor>(await scope.ServiceProvider.GetRequiredService<IReportExportAuthority>().ResolveAsync(w.People["ctl"].Id,default));
            await Assert.ThrowsAsync<Nuqla.Application.Common.AppFault>(()=>rows.ReadAsync(actor with{SessionId=Guid.NewGuid()},"createExport",stored.Selection,null,100,default));
            var read=await rows.ReadAsync(actor,"createExport",stored.Selection,null,100,default);
            Assert.Contains(read,r=>r.Id==c.Trip1);
            Assert.DoesNotContain(read,r=>r.Id==c.Trip2);
        }
        // Another staff member, even the owner, cannot read the job.
        foreach(var who in new[]{"far","owner","nocity"})await c.Refused(who,"GET",$"/api/v1/reports/exports/{job}");
        await c.Ok("ctl","GET",$"/api/v1/reports/exports/{job}");
        // The owner may export either city.
        await c.Ok("owner","POST","/api/v1/reports/exports",Export(w.Elsewhere));
        Assert.Equal(2,await w.Read(db=>db.Set<ReportExport>().CountAsync()));
    }

    private static string Notice(string audience,Guid? city)=>"{\"title\":\"Test notice\",\"body\":\"Test body\",\"audience\":\""+audience+"\""+
        (city is {} id?",\"cityId\":\""+id+"\"":"")+"}";

    private static (Guid Id,int Count) Preview(string json)
    {
        using var doc=JsonDocument.Parse(json);
        return (doc.RootElement.GetProperty("id").GetGuid(),doc.RootElement.GetProperty("recipientCount").GetInt32());
    }

    [PostgresFact]
    public async Task Notices_reach_only_the_senders_city_and_never_another_citys_people()
    {
        await using var w=await BWorld.CreateAsync("b4notice");
        var c=await B2Cities.CreateAsync(w);
        // LiveNoticeAudience.MayReachAsync: a city staff member reaches only their own city, never "every city".
        foreach(var audience in new[]{"captains","riders","all"})
        {
            await w.Expect(403,"ctl","POST","/api/v1/notifications/preview",Notice(audience,w.Elsewhere));
            await w.Expect(403,"ctl","POST","/api/v1/notifications/preview",Notice(audience,null));
            await w.Expect(403,"nocity","POST","/api/v1/notifications/preview",Notice(audience,w.City));
        }
        Assert.Equal(0,await w.Read(db=>db.Set<NoticeDraft>().CountAsync()));

        // Counts are per city: the captain registered there, the rider who travelled there.
        Assert.Equal(1,Preview(await c.Ok("ctl","POST","/api/v1/notifications/preview",Notice("captains",w.City))).Count);
        Assert.Equal(1,Preview(await c.Ok("ctl","POST","/api/v1/notifications/preview",Notice("riders",w.City))).Count);
        var far=Preview(await c.Ok("far","POST","/api/v1/notifications/preview",Notice("captains",w.Elsewhere)));
        Assert.Equal(1,far.Count);
        Assert.Equal(2,Preview(await c.Ok("owner","POST","/api/v1/notifications/preview",Notice("captains",null))).Count);

        // Another staff member's preview is not theirs to send.
        await c.Refused("ctl","POST","/api/v1/notifications","{\"previewId\":\""+far.Id+"\"}");
        await c.Refused("owner","POST","/api/v1/notifications","{\"previewId\":\""+far.Id+"\"}");
        Assert.Equal(0,await w.Read(db=>db.Set<OutboxMessage>().CountAsync(m=>m.EventType=="support.notice.broadcast.requested")));
        // Its own sender publishes it once, to the other city's captain only.
        await c.Ok("far","POST","/api/v1/notifications","{\"previewId\":\""+far.Id+"\"}");
        var sent=await w.Read(db=>db.Set<OutboxMessage>().AsNoTracking().Where(m=>m.EventType=="support.notice.broadcast.requested").ToListAsync());
        var message=Assert.Single(sent);
        Assert.Equal(far.Id,message.Id);
        Assert.Contains(c.Captain2.ToString(),message.Payload,StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(c.Captain1.ToString(),message.Payload,StringComparison.OrdinalIgnoreCase);
    }

    private static (Guid? City,int Reviews,int Trips) Dashboard(string json)
    {
        using var doc=JsonDocument.Parse(json);
        var root=doc.RootElement;
        return (root.TryGetProperty("cityId",out var city)?city.GetGuid():null,root.GetProperty("pendingCaptainReviews").GetInt32(),
            root.GetProperty("daily").EnumerateArray().Sum(d=>d.GetProperty("trips").GetInt32()));
    }

    [PostgresFact]
    public async Task Dashboard_totals_count_only_the_staff_members_city()
    {
        await using var w=await BWorld.CreateAsync("b4dash");
        var c=await B2Cities.CreateAsync(w);
        await PendingDocuments(c);
        Assert.Equal((w.City,1,1),Dashboard(await c.Ok("ctl","GET","/api/v1/dashboard")));
        Assert.Equal((w.Elsewhere,1,1),Dashboard(await c.Ok("far","GET","/api/v1/dashboard")));
        // Staff of every city see all of them together, and no single city is named.
        var all=await c.Ok("owner","GET","/api/v1/dashboard");
        Assert.Equal((null,2,2),Dashboard(all));
        using(var doc=JsonDocument.Parse(all))Assert.Equal("كل المدن",doc.RootElement.GetProperty("cityName").GetString());
        var (s,body)=await w.Send("nocity","GET","/api/v1/dashboard");
        Assert.True(s is 403 or 404 or 503,$"nocity dashboard: {s} {body}");
        // Analytics of the other city are refused, not answered.
        await c.Refused("ctl","GET",$"/api/v1/dashboard/analytics?cityId={w.Elsewhere}");
        await c.Ok("owner","GET",$"/api/v1/dashboard/analytics?cityId={w.Elsewhere}");
    }
}
