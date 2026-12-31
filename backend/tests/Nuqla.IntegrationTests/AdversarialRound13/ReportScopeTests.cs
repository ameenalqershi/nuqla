using Microsoft.EntityFrameworkCore;
using Nuqla.Application.CaptainOnboarding;
using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Application.Reporting;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Authorization;
using Nuqla.Domain.Reporting;
using Nuqla.Infrastructure.CaptainOnboarding;
using Nuqla.Infrastructure.Reporting;
using Nuqla.IntegrationTests.Coverage;

namespace Nuqla.IntegrationTests.AdversarialRound13;

public sealed class ReportScopeTests
{
    // Actual PostgreSQL report source, identity, scope, export worker and
    // private file adapter. Only synthetic cities/trips in A4World.
    private static Task DownloadAfterMove(bool explicitCity, bool move) => A4World.Run(async w =>
    {
        var root = Path.Combine(Path.GetTempPath(), "nuqla-r13-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var city = w.Cities[0].Id;
            var other = w.Cities[1].Id;
            var policy = new CaptainRegistrationPolicy([new City(city, "Near", true), new City(other, "Far", true)],
                "identity", "license", new string('k', 40), new DocumentRequirements(Guid.NewGuid(), 1, ["identity", "license"], ["vehicle"]));
            var selection = new ReportSelection("trips", w.Clock.Now.AddHours(-2), w.Clock.Now.AddHours(1), cityId: explicitCity ? city : null);
            var job = new ReportExport(w.Near1.Id, selection, "csv");
            var files = new PrivateFileReportArtifacts(root);
            await using (var db = w.Db())
            {
                db.Add(job); await db.SaveChangesAsync();
                var identity = new ReportIdentityAuthority(db, w.Clock);
                var source = new LiveReportSource(db, w.Clock, new(TimeZoneInfo.Utc, TimeSpan.FromMinutes(1)), policy, identity);
                var scope = new ReportSessionScope(identity, source);
                var worker = new ReportExportWorker(new ReportExportQueue(db), identity, scope, source, files, w.Clock);
                Assert.True(await worker.RunNextCsvAsync(default));
            }
            await using (var db = w.Db())
            {
                var ready = await db.Set<ReportExport>().SingleAsync(e => e.Id == job.Id);
                Assert.Equal(ReportExportStatus.Ready, ready.Status);
                await using var stream = await files.OpenAsync(ready.ArtifactKey!, default);
                Assert.NotNull(stream);
                using var reader = new StreamReader(stream);
                var csv = await reader.ReadToEndAsync();
                Assert.All(w.Cities[0].Trips, id => Assert.Contains(id.ToString("D"), csv));
                Assert.All(w.Cities[1].Trips, id => Assert.DoesNotContain(id.ToString("D"), csv));
            }
            if (move)
            {
                await using var db = w.Db();
                var assignment = await db.Set<StaffAssignment>().SingleAsync(a => a.ActorId == w.Near1.Id);
                assignment.Reassign(assignment.RoleId, other, w.Owner.Id, w.Clock.Now);
                await db.SaveChangesAsync();
            }
            await using (var db = w.Db())
            {
                var identity = new ReportIdentityAuthority(db, w.Clock);
                var actor = await identity.ResolveAsync(w.Near1.Id, default);
                Assert.NotNull(actor);
                var source = new LiveReportSource(db, w.Clock, new(TimeZoneInfo.Utc, TimeSpan.FromMinutes(1)), policy, identity);
                var download = new ReportDownloadService(new ReportExportRepository(db), new ReportSessionScope(identity, source), files, w.Clock);
                if (move)
                {
                    // Old file contains old-city trips. The current city
                    // must not authorize that historical data.
                    var fault = await Assert.ThrowsAsync<AppFault>(async () =>
                    {
                        var result = await download.OpenAsync(actor, job.Id, default);
                        await result.Content.DisposeAsync();
                    });
                    Assert.Contains(fault.Status, new[] { 403, 404 });
                }
                else
                {
                    var result = await download.OpenAsync(actor, job.Id, default);
                    await using var content = result.Content;
                    Assert.True(content.Length > 0);
                }
            }
        }
        finally { Directory.Delete(root, recursive: true); }
    });

    [PostgresFact] public Task UnfilteredOldCityExportMustBeDeniedAfterReassignment() => DownloadAfterMove(false, true);
    [PostgresFact] public Task ExplicitOldCityExportMustBeDeniedAfterReassignment() => DownloadAfterMove(true, true);
    [PostgresFact] public Task CurrentCityExportRemainsReadableBeforeReassignment() => DownloadAfterMove(false, false);

    private static Task SourceBoundary(string kind) => A4World.Run(async w =>
    {
        var city = w.Cities[0].Id;
        var other = w.Cities[1].Id;
        var policy = new CaptainRegistrationPolicy([new City(city, "Near", true), new City(other, "Far", true)],
            "identity", "license", new string('k', 40), new DocumentRequirements(Guid.NewGuid(), 1, ["identity", "license"], ["vehicle"]));
        await using var db = w.Db();
        var identity = new ReportIdentityAuthority(db, w.Clock);
        var actor = await identity.ResolveAsync(kind == "noAssignment" ? w.NoCity.Id : w.Near1.Id, default);
        Assert.NotNull(actor);
        if (kind == "wrongSession") actor = actor with { SessionId = Guid.NewGuid() };
        var source = new LiveReportSource(db, w.Clock, new(TimeZoneInfo.Utc, TimeSpan.FromMinutes(1)), policy, identity);
        var selection = new ReportSelection("trips", w.Clock.Now.AddHours(-2), w.Clock.Now.AddHours(1),
            cityId: kind == "foreignCity" ? other : null);
        // IReportRows explicitly requires live authority in the source query.
        // The outer ReportSessionScope has its own separate checks.
        var ex = await Record.ExceptionAsync(async () =>
        {
            var rows = await source.ReadAsync(actor, "createExport", selection, null, 100, default);
            Assert.Empty(rows);
        });
        if (ex is not null) Assert.IsType<AppFault>(ex);
    });

    [PostgresFact] public Task ReportSourceWithoutAssignmentMustNotReturnRows() => SourceBoundary("noAssignment");
    [PostgresFact] public Task ReportSourceWithWrongSessionMustNotReturnRows() => SourceBoundary("wrongSession");
    [PostgresFact] public Task ReportSourceForForeignCityMustNotReturnRows() => SourceBoundary("foreignCity");
}
