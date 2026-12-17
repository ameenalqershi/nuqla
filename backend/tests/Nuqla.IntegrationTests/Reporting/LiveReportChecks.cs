using Microsoft.EntityFrameworkCore;
using Nuqla.Application.CaptainOnboarding;
using Nuqla.Application.Common;
using Nuqla.Application.Finance;
using Nuqla.Application.Identity;
using Nuqla.Application.Reporting;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Authorization;
using Nuqla.Domain.CaptainOnboarding;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Reporting;
using Nuqla.Infrastructure.CaptainOnboarding;
using Nuqla.Infrastructure.Finance;
using Nuqla.Infrastructure.Persistence;
using Nuqla.Infrastructure.Reporting;

namespace Nuqla.IntegrationTests.Reporting;

/// <summary>Report figures after one real completed, paid and rated trip. Called at the
/// end of the full trip journey, so every figure comes from rows that journey wrote.</summary>
internal static class LiveReportChecks
{
    public static async Task RunAsync(Func<NuqlaDbContext> context, TimeProvider clock, DateTimeOffset booked, Guid cityId,
        Guid trip, Guid captain, Money fare, long commission)
    {
        string[] permissions = ["adm-01.getDashboard", "adm-01.getDemandForecast", "adm-01.getAnalyticsSummary", "adm-01.getTripReport", "adm-01.getRevenueReport",
            "adm-01.getPaymentReport", "adm-01.getCaptainReport", "adm-01.getRiderReport", "adm-01.createExport", "adm-01.getExport", "fin-01.getFinancialDashboard"];
        var now = clock.GetUtcNow();
        var staff = new UserAccount(Guid.NewGuid(), "admin:reports", "control", now);
        staff.SetPermissions(permissions);
        var session = new LoginSession(Guid.NewGuid(), staff.Id, Guid.NewGuid(), new string('a', 64), new string('b', 64), now);
        var role = new StaffRoleRecord(Guid.NewGuid(), 1, "Reports", "Reports", false, permissions);
        await using (var db = context())
        {
            db.AddRange(staff, role); await db.SaveChangesAsync();
            db.AddRange(session, new StaffAssignment(staff.Id, role.Id, cityId, "reports@example.test", null, now),
                new CaptainRegistrationRecord(captain, cityId, now));
            await db.SaveChangesAsync();
        }
        var actor = new AuthenticatedActor(staff.Id, session.Id, "control", permissions);
        var empty = Guid.NewGuid();
        var places = new CaptainRegistrationPolicy([new City(cityId, "Served", true), new City(empty, "Empty", true)], "id", "license",
            new string('k', 40), new DocumentRequirements(Guid.NewGuid(), 1, ["id", "license"], ["vehicle"]));
        await using var read = context();
        var identity = new ReportIdentityAuthority(read, clock);
        var source = new LiveReportSource(read, clock, new(TimeZoneInfo.FindSystemTimeZoneById("Asia/Aden"), TimeSpan.FromMinutes(1)), places, identity);
        var scope = new ReportSessionScope(identity, source);
        var boards = new DashboardReportService(source, scope, clock, new(4, 2, 5000, 10000, TimeSpan.FromMinutes(1)));
        var operational = new OperationalReportService(source, scope);
        var filter = new ReportFilter(booked.AddHours(-1), now.AddSeconds(1));

        var board = await boards.DashboardAsync(actor, default);
        Assert.Equal((cityId, "Served"), (board.CityId, board.CityName));
        Assert.Equal(fare, board.TodayRevenue);
        Assert.True(board.TodayTrips > 0);
        // Nothing happened yesterday, so there is no percentage to show.
        Assert.Null(board.TripChangeBasisPoints); Assert.Null(board.RevenueChangeBasisPoints);
        Assert.Equal(7, board.Daily.Count);
        Assert.Equal((fare, board.TodayTrips), (board.Daily[^1].Amount, board.Daily[^1].Trips));
        Assert.All(board.Daily.Take(6), d => Assert.Equal((0L, 0), (d.Amount.MinorUnits, d.Trips)));

        var trips = await new TripReportService(source, scope).GetAsync(actor, filter, default);
        Assert.Equal((board.TodayTrips, 1, "Served"), (trips.TotalTrips, trips.CompletedTrips, trips.TopCityName));
        Assert.Equal(fare, trips.AverageFare);
        Assert.Equal(1, (await new TripReportService(source, scope).GetAsync(actor, filter with { Status = "completed" }, default)).TotalTrips);
        Assert.Equal(400, (await Assert.ThrowsAsync<AppFault>(() =>
            new TripReportService(source, scope).GetAsync(actor, filter with { Status = "lost" }, default))).Status);

        var revenue = await operational.RevenueAsync(actor, filter, default);
        Assert.Equal((fare.MinorUnits, commission, fare.MinorUnits - commission, 0L),
            (revenue.GrossRevenue.MinorUnits, revenue.Commission.MinorUnits, revenue.CaptainPayable.MinorUnits, revenue.Refunds.MinorUnits));
        Assert.Equal((10000, 0), (revenue.CashBasisPoints, revenue.ElectronicBasisPoints));
        var payments = await operational.PaymentsAsync(actor, filter, default);
        Assert.Equal((10000, 0, 0, 0), (payments.SuccessBasisPoints, payments.PendingCount, payments.FailedCount, payments.ReconciliationMismatchCount));
        var captains = await operational.CaptainsAsync(actor, filter, default);
        Assert.Equal(1, captains.ActiveCaptains);
        Assert.True(captains.AverageAcceptanceBasisPoints > 0);
        // Duty is stamped by the database clock, not this journey's clock; its hours are checked in DutyHistoryPersistenceTests.
        Assert.Equal(400, (await Assert.ThrowsAsync<AppFault>(() =>
            operational.CaptainsAsync(actor, filter with { CategoryId = Guid.NewGuid() }, default))).Status);
        var riders = await operational.RidersAsync(actor, filter, default);
        Assert.Equal((1, 1, 0), (riders.ActiveRiders, riders.NewRiders, riders.RetentionBasisPoints));
        var analytics = await boards.AnalyticsAsync(actor, null, null, null, default);
        Assert.Equal(5, analytics.SatisfactionRating);
        Assert.Equal(board.Daily.Select(d => (d.Day, (double)d.Trips)), analytics.Daily.Select(d => (d.Key, d.Value)));
        Assert.Equal(trips.CompletedBasisPoints, analytics.CompletionBasisPoints);
        Assert.Equal(TimeSpan.FromHours(3), analytics.PeakTo - analytics.PeakFrom);

        // Seven days later less one hour, this hour of the week is the busiest one ahead.
        var later = new At(now.AddDays(7).AddHours(-1));
        await using (var ahead = context())
        {
            await ahead.Set<LoginSession>().Where(s => s.Id == session.Id).ExecuteUpdateAsync(x => x.SetProperty(s => s.AccessExpiresAt, now.AddDays(8)));
            var who = new ReportIdentityAuthority(ahead, later);
            var future = new LiveReportSource(ahead, later, new(TimeZoneInfo.FindSystemTimeZoneById("Asia/Aden"), TimeSpan.FromMinutes(1)), places, who);
            var forecasts = new DashboardReportService(future, new ReportSessionScope(who, future), later, new(4, 2, 5000, 10000, TimeSpan.FromMinutes(1)));
            var forecast = await forecasts.ForecastAsync(actor, null, default);
            var hour = new DateTimeOffset(booked.UtcTicks - booked.UtcTicks % TimeSpan.TicksPerHour, TimeSpan.Zero);
            var busiest = forecast.ForecastZones.Single(z => z.Demand == "high");
            Assert.Equal(hour.AddDays(7), busiest.PeakAt);
            Assert.Equal((cityId, 1, 7), (forecast.CityId, forecast.RecommendedCaptainCount, forecast.HistoricalDaily.Count));
            Assert.All(forecast.Zones, z => Assert.Equal(0, z.AvailableCaptains));
            Assert.Equal(403, (await Assert.ThrowsAsync<AppFault>(() => forecasts.ForecastAsync(actor, empty, default))).Status);
            await ahead.Set<LoginSession>().Where(s => s.Id == session.Id).ExecuteUpdateAsync(x => x.SetProperty(s => s.AccessExpiresAt, session.AccessExpiresAt));
        }
        Assert.Equal(403, (await Assert.ThrowsAsync<AppFault>(() => operational.RevenueAsync(actor, filter with { CityId = empty }, default))).Status);
        // Every report as a file: written by the worker, downloaded by its owner, equal to the figures above.
        var folder = Directory.CreateTempSubdirectory("nuqla-reports-").FullName;
        try
        {
            var files = new PrivateFileReportArtifacts(folder);
            var found = new Dictionary<string, (string[] Head, string[][] Rows)>();
            ReportExport last = null!;
            foreach (var kind in new[] { "trips", "revenue", "payments", "captains", "riders" })
            {
                await using var db = context();
                var job = new ReportExport(staff.Id, new(kind, filter.From, filter.To), "csv");
                db.Add(job); await db.SaveChangesAsync(); last = job;
                await using var work = context();
                var authority = new ReportIdentityAuthority(work, clock);
                var live = new LiveReportSource(work, clock, new(TimeZoneInfo.FindSystemTimeZoneById("Asia/Aden"), TimeSpan.FromMinutes(1)), places, authority);
                Assert.True(await new ReportExportWorker(new ReportExportQueue(work), authority, new ReportSessionScope(authority, live), live, files, clock).RunNextCsvAsync(default));
                var download = await new ReportDownloadService(new ReportExportRepository(read), scope, files, clock).OpenAsync(actor, job.Id, default);
                using var text = new StreamReader(download.Content);
                var lines = (await text.ReadToEndAsync()).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(l => l.Split(',')).ToArray();
                found[kind] = (lines[0], lines[1..]);
            }
            decimal Sum(string kind, string column)
            {
                var at = Array.FindIndex(found[kind].Head, h => h.Contains(column, StringComparison.Ordinal));
                return found[kind].Rows.Where(r => r[at] != "").Sum(r => decimal.Parse(r[at], System.Globalization.CultureInfo.InvariantCulture));
            }
            Assert.Equal(board.TodayTrips, found["trips"].Rows.Length);
            Assert.Contains(found["trips"].Rows, r => r[0] == trip.ToString() && r[1].Contains("Served • مكتملة", StringComparison.Ordinal));
            Assert.Equal(fare.MinorUnits / 100m, Sum("trips", "الأجرة"));
            Assert.Equal(commission / 100m, Sum("revenue", "عمولة المنصة"));
            Assert.Equal((fare.MinorUnits - commission) / 100m, Sum("revenue", "مستحق الكابتن"));
            Assert.Equal(fare.MinorUnits / 100m, Sum("payments", "المبلغ"));
            Assert.Equal(captain.ToString(), Assert.Single(found["captains"].Rows)[0]);
            Assert.Equal(1, Sum("captains", "الرحلات المكتملة"));
            Assert.Equal(5, Sum("captains", "التقييم"));
            Assert.Equal(board.TodayTrips, Sum("riders", "الرحلات المطلوبة"));
            Assert.StartsWith("\"عميل ", Assert.Single(found["riders"].Rows)[1]);
            Assert.Equal(404, (await Assert.ThrowsAsync<AppFault>(() => new ReportDownloadService(new ReportExportRepository(read), scope, files, clock)
                .OpenAsync(actor with { Id = Guid.NewGuid() }, last.Id, default))).Status);
        }
        finally { Directory.Delete(folder, true); }
        // Nothing that cannot be produced is accepted as a job.
        Assert.Equal(400, (await Assert.ThrowsAsync<AppFault>(() => scope.AllowsAsync(actor, "createExport", new("audit", filter.From, filter.To), default))).Status);
        Assert.Equal(400, (await Assert.ThrowsAsync<AppFault>(() => scope.AllowsAsync(actor, "createExport", new("trips", filter.To.AddDays(-93), filter.To), default))).Status);
        Assert.False(await scope.AllowsAsync(actor, "createExport", new("trips", filter.From, filter.To, cityId: empty), default));

        // The financial centre, before and after the week of this trip closes.
        var money = await source.FinancialAsync(actor, null, null, null, default);
        Assert.Equal((fare, new Money(commission, "YER"), fare, 0L), (money.Revenue, money.Commission, money.Cash, money.Electronic.MinorUnits));
        Assert.Equal((10000, 0, 0, 0, 0), (money.CashBasisPoints, money.ElectronicBasisPoints, money.ReconciliationMismatchCount, money.FailedPayments, money.PendingRefunds));
        Assert.Equal((7, fare, board.TodayTrips), (money.Daily.Count, money.Daily[^1].Amount, money.Daily[^1].Trips));
        Assert.Equal((0L, 0L), (money.PendingSettlement.MinorUnits, money.PaidSettlement.MinorUnits));
        Assert.Equal(403, (await Assert.ThrowsAsync<AppFault>(() => source.FinancialAsync(actor, empty, null, null, default))).Status);
        Assert.Equal(403, (await Assert.ThrowsAsync<AppFault>(() => source.FinancialAsync(actor with { Role = "captain" }, null, null, null, default))).Status);
        Assert.Equal(400, (await Assert.ThrowsAsync<AppFault>(() => source.FinancialAsync(actor, null, now, null, default))).Status);
        var week = new CashSettlementWeek(TimeZoneInfo.FindSystemTimeZoneById("Asia/Aden"), DayOfWeek.Saturday);
        var policy = new CashSettlementPolicy(Guid.NewGuid(), 1, 100);
        async Task<(int, int)> Cycle(DateTimeOffset at)
        {
            await using var db = context();
            var then = new At(at);
            return await new CashSettlementCycleService(db, then, week, new(db, then, policy)).PrepareDueAsync(default);
        }
        var closes = week.StartOf(week.StartOf(now).AddDays(8));
        Assert.Equal((0, 0), await Cycle(closes.AddMinutes(5)));
        Assert.Equal((1, 0), await Cycle(closes.AddMinutes(11)));
        Assert.Equal((0, 0), await Cycle(closes.AddMinutes(41)));
        money = await source.FinancialAsync(actor, null, null, null, default);
        Assert.Equal((commission, 0L), (money.PendingSettlement.MinorUnits, money.PaidSettlement.MinorUnits));

        // Losing the assignment closes every report at once.
        await using (var db = context())
        {
            db.Remove(await db.Set<StaffAssignment>().FindAsync(staff.Id) ?? throw new InvalidOperationException());
            await db.SaveChangesAsync();
        }
        Assert.Equal(403, (await Assert.ThrowsAsync<AppFault>(() => boards.DashboardAsync(actor, default))).Status);
        Assert.Equal(403, (await Assert.ThrowsAsync<AppFault>(() => operational.RevenueAsync(actor, filter, default))).Status);
        Assert.Equal(403, (await Assert.ThrowsAsync<AppFault>(() => source.FinancialAsync(actor, null, null, null, default))).Status);
    }

    private sealed class At(DateTimeOffset now) : TimeProvider { public override DateTimeOffset GetUtcNow() => now; }
}
