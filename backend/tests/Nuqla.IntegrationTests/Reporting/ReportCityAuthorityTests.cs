using Microsoft.EntityFrameworkCore;
using Nuqla.Application.CaptainOnboarding;
using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Application.Reporting;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Authorization;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Reporting;
using Nuqla.Infrastructure.CaptainOnboarding;
using Nuqla.Infrastructure.Persistence;
using Nuqla.Infrastructure.Reporting;
using Nuqla.IntegrationTests.Coverage;

namespace Nuqla.IntegrationTests.Reporting;

/// <summary>The report source against the stored session, permissions and city, and a finished file
/// against the city its owner has now. Real PostgreSQL and private files; invented people.</summary>
public sealed class ReportCityAuthorityTests
{
    private sealed record Desk(ReportIdentityAuthority Identity, LiveReportSource Source, ReportSessionScope Scope);
    private static Desk At(A4World w, NuqlaDbContext db)
    {
        var places = new CaptainRegistrationPolicy([new City(w.Cities[0].Id, "Near", true), new City(w.Cities[1].Id, "Far", true)],
            "identity", "license", new string('k', 40), new DocumentRequirements(Guid.NewGuid(), 1, ["identity", "license"], ["vehicle"]));
        var identity = new ReportIdentityAuthority(db, w.Clock);
        var source = new LiveReportSource(db, w.Clock, new(TimeZoneInfo.Utc, TimeSpan.FromMinutes(1)), places, identity);
        return new(identity, source, new(identity, source));
    }
    private static ReportSelection Trips(A4World w, Guid? city = null, string kind = "trips") => new(kind, w.Clock.Now.AddHours(-2), w.Clock.Now.AddHours(1), cityId: city);
    private static async Task<AuthenticatedActor> Actor(A4World w, UserAccount who)
    {
        await using var db = w.Db();
        return Assert.IsType<AuthenticatedActor>(await At(w, db).Identity.ResolveAsync(who.Id, default));
    }
    private static async Task Move(A4World w, UserAccount who, Guid city)
    {
        await using var db = w.Db();
        var assignment = await db.Set<StaffAssignment>().SingleAsync(a => a.ActorId == who.Id);
        assignment.Reassign(assignment.RoleId, city, who.Id == w.Owner.Id ? w.Near1.Id : w.Owner.Id, w.Clock.Now);
        await db.SaveChangesAsync();
    }

    [PostgresFact]
    public Task Every_reading_of_the_source_asks_for_the_session_the_permission_and_the_city_itself() => A4World.Run(async w =>
    {
        var actor = await Actor(w, w.Near1);
        var none = await Actor(w, w.NoCity);
        await using var db = w.Db();
        var source = At(w, db).Source;
        Func<AuthenticatedActor, Guid?, Task>[] readings =
        [
            (a, c) => source.ReadAsync(a, "createExport", Trips(w, c), null, 100, default), (a, c) => source.ReadAsync(a, "queryReport", Trips(w, c), null, 100, default),
            (a, c) => source.ReadAsync(a, Trips(w, c), default), (a, c) => source.RevenueAsync(a, Trips(w, c, "revenue"), default),
            (a, c) => source.PaymentsAsync(a, Trips(w, c, "payments"), default), (a, c) => source.CaptainsAsync(a, Trips(w, c, "captains"), default),
            (a, c) => source.RidersAsync(a, Trips(w, c, "riders"), default),
        ];
        async Task Refused(AuthenticatedActor who, Guid? city = null)
        {
            foreach (var read in readings) Assert.Equal(403, (await Assert.ThrowsAsync<AppFault>(() => read(who, city))).Status);
            Assert.Null(await source.DashboardAsync(who, default));
            Assert.Null(await source.AnalyticsAsync(who, city, null, null, default));
            Assert.Null(await source.ForecastAsync(who, city, default));
        }
        foreach (var read in readings) { await read(actor, null); await read(actor, w.Cities[0].Id); }
        Assert.NotNull(await source.DashboardAsync(actor, default));
        await Refused(actor with { SessionId = Guid.NewGuid() });
        await Refused(actor with { SessionId = none.SessionId });
        await Refused(none);
        foreach (var read in readings)
            Assert.Equal(403, (await Assert.ThrowsAsync<AppFault>(() => read(actor, w.Cities[1].Id))).Status);
        // An operation that is not a reading of rows has no rows.
        await Assert.ThrowsAsync<AppFault>(() => source.ReadAsync(actor, "getTripReport", Trips(w), null, 100, default));

        // The claims the caller carries say nothing: the stored permission and session count, also for a
        // next page of rows that were read before.
        var kept = await source.ReadAsync(actor, "createExport", Trips(w), null, 1, default);
        await using (var change = w.Db())
        {
            var account = await change.Set<UserAccount>().SingleAsync(a => a.Id == w.Near1.Id);
            account.SetPermissions([.. account.Permissions.Where(p => p != "adm-01.createExport")]);
            await change.SaveChangesAsync();
        }
        await Assert.ThrowsAsync<AppFault>(() => source.ReadAsync(actor, "createExport", Trips(w), kept[0].Id, 1, default));
        Assert.NotEmpty(await source.ReadAsync(actor, "queryReport", Trips(w), null, 1, default));
        await using (var change = w.Db())
            await change.Set<LoginSession>().Where(s => s.Id == actor.SessionId).ExecuteUpdateAsync(s => s.SetProperty(x => x.RevokedAt, w.Clock.Now));
        await Refused(actor);
    });

    [PostgresFact]
    public Task Figures_and_rows_read_before_a_move_are_not_handed_over_after_it() => A4World.Run(async w =>
    {
        var actor = await Actor(w, w.Near1);
        await using var db = w.Db();
        var source = At(w, db).Source;
        var data = Assert.IsType<TripReportData>(await source.ReadAsync(actor, Trips(w), default));
        Assert.True(await source.IsTripSnapshotCurrentAsync(actor, data.Fence, default));
        Assert.Equal(w.Cities[0].Trips.Order(), (await source.ReadAsync(actor, "createExport", Trips(w), null, 100, default)).Select(r => r.Id).Order());
        await Move(w, w.Near1, w.Cities[1].Id);
        Assert.False(await source.IsTripSnapshotCurrentAsync(actor, data.Fence, default));
        Assert.Equal(w.Cities[1].Trips.Order(), (await source.ReadAsync(actor, "createExport", Trips(w), null, 100, default)).Select(r => r.Id).Order());
    });

    [PostgresFact]
    public Task A_finished_file_follows_the_city_its_owner_has_now() => A4World.Run(async w =>
    {
        var folder = Directory.CreateTempSubdirectory("nuqla-city-").FullName;
        try
        {
            var files = new PrivateFileReportArtifacts(folder);
            async Task<Guid> Queue(UserAccount who, Guid? city = null)
            {
                await using var db = w.Db();
                var job = new ReportExport(who.Id, Trips(w, city), "csv");
                db.Add(job); await db.SaveChangesAsync();
                return job.Id;
            }
            async Task<Guid> Made(UserAccount who, Guid? city = null)
            {
                var id = await Queue(who, city);
                await using var db = w.Db();
                var desk = At(w, db);
                Assert.True(await new ReportExportWorker(new ReportExportQueue(db), desk.Identity, desk.Scope, desk.Source, files, w.Clock).RunNextCsvAsync(default));
                return id;
            }
            // Zero when both the file and its status are served, otherwise the refusal both give.
            async Task<int> Read(UserAccount who, Guid id)
            {
                var actor = await Actor(w, who);
                await using var db = w.Db();
                var scope = At(w, db).Scope;
                var file = await Record.ExceptionAsync(async () => await (await new ReportDownloadService(new ReportExportRepository(db), scope, files, w.Clock).OpenAsync(actor, id, default)).Content.DisposeAsync());
                var status = await Record.ExceptionAsync(() => new ReportExportService(new ReportExportRepository(db), scope, new Links(), null!, w.Clock).GetAsync(actor, id, default));
                Assert.Equal((file as AppFault)?.Status, (status as AppFault)?.Status);
                Assert.True(file is null or AppFault, file?.ToString());
                return (file as AppFault)?.Status ?? 0;
            }
            Guid near = w.Cities[0].Id, far = w.Cities[1].Id;
            Guid mine = await Made(w.Near1), named = await Made(w.Near1, near);
            Guid all = await Made(w.Owner), one = await Made(w.Owner, near);
            await using (var db = w.Db())
                Assert.Equal([near, near, null, near], new[] { mine, named, all, one }.Select(id => db.Set<ReportExport>().Single(e => e.Id == id).CityId));
            foreach (var id in new[] { mine, named }) Assert.Equal(0, await Read(w.Near1, id));
            foreach (var id in new[] { all, one }) Assert.Equal(0, await Read(w.Owner, id));

            await Move(w, w.Near1, far);
            foreach (var id in new[] { mine, named }) Assert.Equal(403, await Read(w.Near1, id));
            // A file of every city is not a file of the one city its owner has left.
            await Move(w, w.Owner, near);
            Assert.Equal((403, 0), (await Read(w.Owner, all), await Read(w.Owner, one)));
            // Back in the city, the file is theirs again, and a new job without a file can be followed.
            await Move(w, w.Near1, near);
            Assert.Equal(0, await Read(w.Near1, mine));
            var waiting = await Queue(w.Near1);
            await Move(w, w.Near1, far);
            await using var last = w.Db();
            Assert.Equal("queued", (await new ReportExportService(new ReportExportRepository(last), At(w, last).Scope, new Links(), null!, w.Clock)
                .GetAsync(await Actor(w, w.Near1), waiting, default)).Status);
        }
        finally { Directory.Delete(folder, true); }
    });

    private sealed class Links : IReportArtifactLinks
    { public Task<Uri> CreateReadLinkAsync(string artifactKey, DateTimeOffset expiresAt, CancellationToken ct) => Task.FromResult(new Uri("https://files.example.test/report")); }
}
