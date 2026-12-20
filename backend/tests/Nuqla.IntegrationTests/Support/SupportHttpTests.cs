using Microsoft.AspNetCore.Routing;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Storage;
using Nuqla.Domain.Fleet;
using Nuqla.Domain.Pricing;
using Nuqla.Domain.Promotions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Hosting;
using Npgsql;
using Nuqla.Api.Composition;
using Nuqla.Api.Support;
using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Application.Support;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Support;
using Nuqla.Infrastructure.Persistence;
using Nuqla.Infrastructure.Persistence.Configurations;
using Nuqla.Infrastructure.Support;

namespace Nuqla.IntegrationTests.Support;

/// <summary>Real HTTP middleware, signed-in database sessions, PostgreSQL, actual
/// idempotency and advisory locks. Explicit test-only external authority, never
/// a production default. All database tables live in one private schema.</summary>
public sealed class SupportHttpTests
{
    private static readonly string Schema = "support_http_" + Guid.NewGuid().ToString("N");
    private static readonly WireValidator Wire = WireValidator.FromEmbeddedContract();
    private static readonly DateTimeOffset Now = new(2026, 12, 13, 4, 0, 0, TimeSpan.Zero);
    private const string Tickets = "/api/v1/tickets";
    private const string Notices = "/api/v1/notifications";

    public sealed class TestModelCustomizer(ModelCustomizerDependencies dependencies) : RelationalModelCustomizer(dependencies)
    {
        public override void Customize(ModelBuilder modelBuilder, DbContext context)
        {
            base.Customize(modelBuilder, context);
            SupportConfiguration.Configure(modelBuilder, Schema);
            foreach (var entity in modelBuilder.Model.GetEntityTypes())
                if (entity.GetTableName() is not null) entity.SetSchema(Schema);
        }
    }

    [Fact]
    public void CompositionRejectsMissingDependenciesAndInvalidWorkerOptionsBeforeMutation()
    {
        var services = new ServiceCollection();
        Assert.Throws<InvalidOperationException>(() => services.AddSupportCore());
        Assert.Throws<InvalidOperationException>(() => services.AddSupportInformation());
        Assert.Throws<InvalidOperationException>(() => services.AddSupportBroadcast());
        Assert.Throws<InvalidOperationException>(() => services.AddSupportPublicationDispatch());
        Assert.Throws<InvalidOperationException>(() => services.AddSupportAttachments());
        Assert.Throws<InvalidOperationException>(() => services.AddSupportPushConsumption());
        Assert.Throws<InvalidOperationException>(() => services.AddSupportPublicationWorker(new(1, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1))));
        Assert.Throws<InvalidOperationException>(() => services.AddSupportAttachmentVerificationWorker(new(1, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1))));
        Assert.Throws<InvalidOperationException>(() => services.AddSupportPushWorker(new(1, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1))));
        Assert.Throws<ArgumentOutOfRangeException>(() => services.AddSupportPushWorker(new(0, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1))));
        Assert.Empty(services);
    }

    [Fact]
    public async Task ExplicitCompositionResolvesScopedServicesWithoutDefaultWorkersAndRejectsDuplicates()
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Testing" });
        builder.Configuration["ConnectionStrings:Nuqla"] = "Host=localhost;Database=nuqla_test;Username=nuqla_test";
        builder.AddNuqla();
        var services = builder.Services;
        services.AddSingleton<ISupportTripAuthority, NoTrips>();
        services.AddSingleton<ISupportAssignmentAuthority, TestAssignment>();
        services.AddSingleton(new SupportInformationOptions("Asia/Aden", DayOfWeek.Sunday, null, "https://support.example.invalid/contact"));
        services.AddSingleton<INoticeAudienceAuthority, TestAudience>();
        services.AddSingleton<INoticePublicationAuthority, TestPublicationAuthority>();
        services.AddSingleton<IPrivateAttachmentStorage, TestStorage>();
        services.AddSingleton<ISupportPushProvider, TestPush>();
        // Duplicate external authority must be rejected, not silently selected.
        services.AddSingleton<ISupportTripAuthority, NoTrips>();
        var before = services.Count;
        Assert.Throws<InvalidOperationException>(() => services.AddSupportCore());
        Assert.Equal(before, services.Count);
        services.RemoveAt(services.Count - 1);
        services.AddSupportCore().AddSupportInformation().AddSupportBroadcast().AddSupportAttachments().AddSupportPublicationDispatch().AddSupportPushConsumption();
        before = services.Count;
        Assert.Throws<InvalidOperationException>(() => services.AddSupportCore());
        Assert.Throws<InvalidOperationException>(() => services.AddSupportPushConsumption());
        Assert.Equal(before, services.Count);
        Assert.DoesNotContain(services, s => s.ServiceType == typeof(IHostedService) &&
            (s.ImplementationType == typeof(NoticePushWorker) || s.ImplementationType == typeof(NoticePublicationWorker) || s.ImplementationType == typeof(AttachmentVerificationWorker)));
        services.AddSupportPublicationWorker(new(1, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1)))
            .AddSupportAttachmentVerificationWorker(new(1, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1)))
            .AddSupportPushWorker(new(1, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1)));
        before = services.Count;
        Assert.Throws<InvalidOperationException>(() => services.AddSupportPushWorker(new(1, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1))));
        Assert.Equal(before, services.Count);
        await using var app = builder.Build(); // No StartAsync: no background work or database connection.
        await using var first = app.Services.CreateAsyncScope();
        await using var second = app.Services.CreateAsyncScope();
        var sp = first.ServiceProvider;
        Assert.Same(sp.GetRequiredService<INoticePushStore>(), sp.GetRequiredService<INoticePushQueue>());
        Assert.Same(sp.GetRequiredService<INoticePublicationStore>(), sp.GetRequiredService<INoticePublicationQueue>());
        Assert.Same(sp.GetRequiredService<IAttachmentVerificationRequests>(), sp.GetRequiredService<IAttachmentVerificationQueue>());
        Assert.NotSame(sp.GetRequiredService<INoticePushStore>(), second.ServiceProvider.GetRequiredService<INoticePushStore>());
        Assert.NotNull(sp.GetRequiredService<SupportTicketService>());
        Assert.NotNull(sp.GetRequiredService<NoticeInboxService>());
        Assert.NotNull(sp.GetRequiredService<SupportInformationService>());
        Assert.NotNull(sp.GetRequiredService<NoticeBroadcastService>());
        Assert.NotNull(sp.GetRequiredService<NoticePublicationDispatcher>());
        Assert.NotNull(sp.GetRequiredService<AttachmentUploadService>());
        Assert.NotNull(sp.GetRequiredService<AttachmentVerificationConsumer>());
        Assert.NotNull(sp.GetRequiredService<NoticePushConsumer>());
        var workers = app.Services.GetServices<IHostedService>().ToArray();
        Assert.Single(workers.OfType<NoticePublicationWorker>());
        Assert.Single(workers.OfType<AttachmentVerificationWorker>());
        Assert.Single(workers.OfType<NoticePushWorker>());
    }

    [Fact]
    public async Task SelectiveInboxCompositionRejectsPartialMappingsAndLeavesOtherRoutesDisabled()
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Testing" });
        builder.WebHost.UseTestServer();
        builder.Configuration["ConnectionStrings:Nuqla"] = "Host=localhost;Database=nuqla_test;Username=nuqla_test";
        builder.AddNuqla();
        builder.Services.AddSupportRepository().AddSupportInbox();
        Assert.DoesNotContain(builder.Services, x => x.ServiceType == typeof(SupportTicketService) ||
            x.ServiceType == typeof(ISupportTripAuthority) || x.ServiceType == typeof(ISupportAssignmentAuthority) ||
            x.ServiceType == typeof(AttachmentUploadService) || x.ServiceType == typeof(NoticeBroadcastService));
        var count = builder.Services.Count;
        Assert.Throws<InvalidOperationException>(() => builder.Services.AddSupportInbox());
        Assert.Throws<InvalidOperationException>(() => builder.Services.AddSupportTickets());
        Assert.Equal(count, builder.Services.Count);
        await using var app = builder.Build();
        app.UseRouting();
        app.UseAuthentication();
        app.UseAuthorization();
        var routes = (IEndpointRouteBuilder)app;
        int Mapped() => routes.DataSources.SelectMany(x => x.Endpoints).Count();
        var initial = Mapped();
        app.MapSupportOperations();
        Assert.Equal(initial, Mapped());
        Assert.Throws<ArgumentException>(() => app.MapSupportOperations("listNotifications", "unknown"));
        Assert.Throws<ArgumentException>(() => app.MapSupportOperations("listNotifications", "listNotifications"));
        Assert.Throws<InvalidOperationException>(() => app.MapSupportOperations("listNotifications", "createTicket"));
        Assert.Equal(initial, Mapped());
        app.MapSupportOperations("listNotifications");
        Assert.Equal(initial + 1, Mapped());
        Assert.Throws<InvalidOperationException>(() => app.MapSupportOperations("readNotification", "listNotifications"));
        Assert.Equal(initial + 1, Mapped());
        await using (var scope = app.Services.CreateAsyncScope())
        {
            Assert.NotNull(scope.ServiceProvider.GetRequiredService<NoticeInboxService>());
            Assert.Null(scope.ServiceProvider.GetService<SupportTicketService>());
        }
        await app.StartAsync();
        using var client = app.GetTestClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(Notices)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(Tickets)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsync(Notices + "/" + Guid.NewGuid() + "/read", null)).StatusCode);
        await app.StopAsync();
    }

    [PostgresFact]
    public async Task InboxOnlyRoutesUseMigratedStorageAndRealSessionsWithoutExternalAdapters()
    {
        var connection = Environment.GetEnvironmentVariable("NUQLA_TEST_POSTGRES");
        Assert.False(string.IsNullOrWhiteSpace(connection));
        var pg = new NpgsqlConnectionStringBuilder(connection);
        Assert.EndsWith("_test", pg.Database ?? "", StringComparison.Ordinal);
        pg.Database = "nuqla_eng02_inbox_" + Guid.NewGuid().ToString("N") + "_test";
        var created = false;
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Testing" });
        builder.WebHost.UseTestServer();
        builder.Configuration["ConnectionStrings:Nuqla"] = pg.ConnectionString;
        builder.Configuration["Identity:OtpHashKey"] = "isolated-inbox-test-only";
        builder.AddNuqla();
        builder.Services.RemoveAll<TimeProvider>();
        var clock = new TestClock { Now = Now };
        builder.Services.AddSingleton<TimeProvider>(clock);
        builder.Services.AddSupportRepository().AddSupportInbox();
        await using var app = builder.Build();
        app.UseExceptionHandler();
        app.UseStatusCodePages();
        app.UseRouting();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapSupportOperations("listNotifications", "readNotification");
        try
        {
            await using (var setup = app.Services.CreateAsyncScope())
            {
                var db = setup.ServiceProvider.GetRequiredService<NuqlaDbContext>();
                await db.Database.GetService<IRelationalDatabaseCreator>().CreateAsync();
                created = true;
                await DatabaseMigrator.MigrateAsync(db);
                Assert.Empty(await db.Database.GetPendingMigrationsAsync());
                Assert.Null(setup.ServiceProvider.GetService<SupportTicketService>());
                Assert.Null(setup.ServiceProvider.GetService<IPrivateAttachmentStorage>());
                Assert.Null(setup.ServiceProvider.GetService<INoticeAudienceAuthority>());
                Assert.Null(setup.ServiceProvider.GetService<ISupportPushProvider>());
            }
            await app.StartAsync();
            using var owner = app.GetTestClient();
            using var other = app.GetTestClient();
            using var control = app.GetTestClient();
            using var denied = app.GetTestClient();
            Assert.Equal(HttpStatusCode.Unauthorized, (await owner.GetAsync(Notices)).StatusCode);
            var ownerSession = await SeedSession(app, owner, "rider");
            var otherSession = await SeedSession(app, other, "captain");
            var controlSession = await SeedSession(app, control, "control", "eng-02.listNotifications");
            await SeedSession(app, denied, "control");
            var own = Enumerable.Range(0, 3).Select(i => new RecipientNotice(ownerSession.ActorId,
                "Inbox " + i, "Private body", "support", Now.AddMinutes(-1 - i))).ToArray(); // newest first
            var foreign = new RecipientNotice(otherSession.ActorId, "Other", "Private other", "support", Now.AddMinutes(-1));
            var staffNotice = new RecipientNotice(controlSession.ActorId, "Control", "Private control", "support", Now.AddMinutes(-1));
            await using (var seed = app.Services.CreateAsyncScope())
            {
                var db = seed.ServiceProvider.GetRequiredService<NuqlaDbContext>();
                db.AddRange(own.Cast<object>().Append(foreign).Append(staffNotice));
                await db.SaveChangesAsync();
            }
            var firstPage = await owner.GetAsync(Notices + "?limit=2");
            Assert.True(firstPage.Headers.CacheControl?.Private);
            Assert.True(firstPage.Headers.CacheControl?.NoStore);
            var page = await Read<NoticePage>(firstPage);
            Assert.Equal(own.Take(2).Select(x => x.Id), page.Items.Select(x => x.Id));
            Assert.NotNull(page.NextCursor);
            var tail = await Read<NoticePage>(await owner.GetAsync(Notices + "?limit=2&cursor=" + page.NextCursor));
            Assert.Equal(own[2].Id, Assert.Single(tail.Items).Id);
            Assert.Null(tail.NextCursor);
            Assert.Equal(foreign.Id, Assert.Single((await Read<NoticePage>(await other.GetAsync(Notices))).Items).Id);
            Assert.Equal(staffNotice.Id, Assert.Single((await Read<NoticePage>(await control.GetAsync(Notices))).Items).Id);
            Assert.Equal(HttpStatusCode.Forbidden, (await denied.GetAsync(Notices)).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, (await owner.GetAsync(Notices + "?cursor=invalid")).StatusCode);
            string ReadPath(Guid id) => Notices + "/" + id + "/read";
            Assert.Equal(HttpStatusCode.NotFound, (await other.PostAsync(ReadPath(own[0].Id), null)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await control.PostAsync(ReadPath(staffNotice.Id), null)).StatusCode);
            var attempts = await Task.WhenAll(owner.PostAsync(ReadPath(own[0].Id), null),
                owner.PostAsync(ReadPath(own[0].Id), null));
            Assert.All(attempts, response =>
            {
                Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
                Assert.True(response.Headers.CacheControl?.NoStore);
            });
            await using (var check = app.Services.CreateAsyncScope())
            {
                var db = check.ServiceProvider.GetRequiredService<NuqlaDbContext>();
                var rows = await db.Set<RecipientNotice>().AsNoTracking().ToListAsync();
                Assert.Equal(Now, rows.Single(x => x.Id == own[0].Id).ReadAt);
                Assert.All(rows.Where(x => x.Id != own[0].Id), x => Assert.Null(x.ReadAt));
                Assert.Empty(await db.OutboxMessages.ToListAsync());
            }
            // Every request must consult current persisted permissions and account state,
            // even while the original access token is still valid.
            await using (var change = app.Services.CreateAsyncScope())
            {
                var db = change.ServiceProvider.GetRequiredService<NuqlaDbContext>();
                var account = await db.Set<UserAccount>().SingleAsync(x => x.Id == controlSession.ActorId);
                account.SetPermissions(["eng-02.readNotification"]);
                await db.SaveChangesAsync();
            }
            Assert.Equal(HttpStatusCode.Forbidden, (await control.GetAsync(Notices)).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await control.PostAsync(ReadPath(own[1].Id), null)).StatusCode);
            Assert.Equal(HttpStatusCode.NoContent, (await control.PostAsync(ReadPath(staffNotice.Id), null)).StatusCode);
            await using (var change = app.Services.CreateAsyncScope())
            {
                var db = change.ServiceProvider.GetRequiredService<NuqlaDbContext>();
                var account = await db.Set<UserAccount>().SingleAsync(x => x.Id == controlSession.ActorId);
                account.SetPermissions([]);
                var captain = await db.Set<UserAccount>().SingleAsync(x => x.Id == otherSession.ActorId);
                captain.Suspend();
                await db.SaveChangesAsync();
            }
            Assert.Equal(HttpStatusCode.Forbidden, (await control.PostAsync(ReadPath(staffNotice.Id), null)).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, (await other.GetAsync(Notices)).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, (await other.PostAsync(ReadPath(foreign.Id), null)).StatusCode);
            await using (var check = app.Services.CreateAsyncScope())
            {
                var db = check.ServiceProvider.GetRequiredService<NuqlaDbContext>();
                var rows = await db.Set<RecipientNotice>().AsNoTracking().ToListAsync();
                Assert.Equal(Now, rows.Single(x => x.Id == staffNotice.Id).ReadAt);
                Assert.Null(rows.Single(x => x.Id == foreign.Id).ReadAt);
                Assert.Null(rows.Single(x => x.Id == own[1].Id).ReadAt);
            }
            Assert.Equal(HttpStatusCode.NotFound, (await owner.GetAsync(Tickets)).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await owner.PostAsync(Notices + "/preview", null)).StatusCode);
            await using (var logout = app.Services.CreateAsyncScope())
                await logout.ServiceProvider.GetRequiredService<SessionService>().LogoutAsync(ownerSession.AccessToken, default);
            Assert.Equal(HttpStatusCode.Unauthorized, (await owner.GetAsync(Notices)).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, (await owner.PostAsync(ReadPath(own[1].Id), null)).StatusCode);
        }
        finally
        {
            await app.StopAsync();
            if (created)
            {
                var options = new DbContextOptionsBuilder<NuqlaDbContext>();
                NuqlaDbContext.Configure(options, pg.ConnectionString);
                await using var db = new NuqlaDbContext(options.Options);
                await db.Database.EnsureDeletedAsync();
            }
        }
    }

    [PostgresFact]
    public Task TicketAndInboxHttpJourneysUseRealSessionsTransactionsAndReplay() => RunJourney(false);

    [PostgresFact]
    public Task SupportMigrationPreservesPriorDataAndQualifiesAllHttpRoutes() => RunJourney(true);

    [Fact]
    public void SupportStorageFollowsPromotionIntegrityAndMatchesModel()
    {
        var options = new DbContextOptionsBuilder<NuqlaDbContext>();
        NuqlaDbContext.Configure(options, "Host=localhost;Database=nuqla_test;Username=nuqla_test");
        using var db = new NuqlaDbContext(options.Options);
        Assert.False(db.Database.HasPendingModelChanges());
        var migrations = db.Database.GetMigrations().ToArray();
        var index = Array.FindIndex(migrations, m => m.EndsWith("_SupportStorage", StringComparison.Ordinal));
        Assert.True(index > 0);
        Assert.Equal("20261213051324_PromotionQuoteIntegrity", migrations[index - 1]);
        foreach (var table in new[] { "tickets", "notices", "notice_drafts", "ticket_attachments" })
            Assert.Contains(db.Model.GetEntityTypes(), e => e.GetSchema() == "support" && e.GetTableName() == table);
    }

    private static async Task RunJourney(bool migrated)
    {
        var connection = Environment.GetEnvironmentVariable("NUQLA_TEST_POSTGRES");
        Assert.False(string.IsNullOrWhiteSpace(connection));
        var pg = new NpgsqlConnectionStringBuilder(connection);
        Assert.EndsWith("_test", pg.Database ?? "", StringComparison.Ordinal);
        if (migrated) pg.Database = "nuqla_eng02_" + Guid.NewGuid().ToString("N") + "_test";
        var databaseCreated = false;
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Testing" });
        builder.WebHost.UseTestServer();
        builder.Configuration["ConnectionStrings:Nuqla"] = pg.ConnectionString;
        builder.Configuration["Identity:OtpHashKey"] = "isolated-support-http-test-only";
        builder.AddNuqla();
        if (!migrated) builder.Services.AddDbContext<NuqlaDbContext>(o => o.ReplaceService<IModelCustomizer, TestModelCustomizer>());
        builder.Services.RemoveAll<TimeProvider>();
        var clock = new TestClock { Now = Now };
        builder.Services.AddSingleton<TimeProvider>(clock);
        builder.Services.AddSingleton<ISupportTripAuthority, NoTrips>();
        builder.Services.AddSingleton<ISupportAssignmentAuthority, TestAssignment>();
        builder.Services.AddSingleton(new SupportInformationOptions("Asia/Aden", DayOfWeek.Sunday, null, "https://support.example.invalid/contact"));
        var audience = new TestAudience();
        var dispatchScope = new TestPublicationAuthority();
        builder.Services.AddSingleton<INoticePublicationAuthority>(dispatchScope);
        var storage = new TestStorage();
        var push = new TestPush();
        var reportScope = new TestReportingScope();
        builder.Services.AddSingleton<ISupportReportingScope>(reportScope);
        builder.Services.AddSingleton<ISupportPushProvider>(push);
        builder.Services.AddSingleton<INoticeAudienceAuthority>(audience);
        builder.Services.AddSingleton<IPrivateAttachmentStorage>(storage);
        builder.Services.AddSupportCore().AddSupportInformation().AddSupportBroadcast().AddSupportAttachments().AddSupportPublicationDispatch().AddSupportPushConsumption().AddSupportReportingProjection();
        await using var app = builder.Build();
        app.UseExceptionHandler();
        app.UseStatusCodePages();
        app.UseRouting();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapSupport();
        app.MapSupportInformation();
        app.MapSupportBroadcast();
        app.MapSupportAttachments();
        try
        {
            await using (var scope = app.Services.CreateAsyncScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<NuqlaDbContext>();
                if (migrated)
                {
                    await db.Database.GetService<IRelationalDatabaseCreator>().CreateAsync();
                    databaseCreated = true;
                    await db.GetService<IMigrator>().MigrateAsync("20261213051324_PromotionQuoteIntegrity");
                    var prior = new UserAccount(Guid.NewGuid(), IdentityTestHost.Phone(), "rider", Now.AddDays(-1));
                    var category = new FleetCategory(Guid.NewGuid(), "Preserved fleet", 4, true, null);
                    var tariff = new FareTariff(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 1,
                        100, 200, 60, 0, 30, 10000, 1250, Now, true);
                    var promotion = new VersionedPromotion(new PromotionTerms(Guid.NewGuid(), "SUPPORTSERIAL", "Preserved promotion",
                        Now.AddDays(-1), Now.AddDays(1), true, DiscountKind.Percentage,
                        PromotionEligibility.All, 1000, null, null, 3, null, Guid.NewGuid()));
                    // The offer is written as the older server wrote it, before personal offers existed.
                    await db.Database.ExecuteSqlInterpolatedAsync($"""
                        INSERT INTO promotions.catalog ("Id","Code","Title","ValidFrom","ValidTo","Enabled","Kind","Eligibility","BasisPoints","TotalQuota","Version")
                        VALUES ({promotion.Id},{promotion.Code},{promotion.Title},{promotion.ValidFrom},{promotion.ValidTo},true,'Percentage','All',1000,3,1)
                        """);
                    db.AddRange(prior, category, tariff);
                    await db.SaveChangesAsync();
                    await DatabaseMigrator.MigrateAsync(db);
                    await DatabaseMigrator.MigrateAsync(db);
                    Assert.Empty(await db.Database.GetPendingMigrationsAsync());
                    Assert.Equal(db.Database.GetMigrations().ToArray(), (await db.Database.GetAppliedMigrationsAsync()).ToArray());
                    db.ChangeTracker.Clear();
                    Assert.NotNull(await db.Set<UserAccount>().FindAsync(prior.Id));
                    Assert.Equal("Preserved fleet", (await db.Set<FleetCategory>().FindAsync(category.Id))!.Name);
                    Assert.Equal(tariff.PerKilometer, (await db.Set<FareTariff>().FindAsync(tariff.Id, tariff.Version))!.PerKilometer);
                    Assert.Equal("Preserved promotion", (await db.Set<VersionedPromotion>().FindAsync(promotion.Id))!.Title);
                }
                else
                {
                    Assert.All(db.Model.GetEntityTypes().Where(e => e.GetTableName() is not null), e => Assert.Equal(Schema, e.GetSchema()));
                    await using var c = new NpgsqlConnection(pg.ConnectionString);
                    await c.OpenAsync();
                    await using var command = new NpgsqlCommand(db.Database.GenerateCreateScript(), c);
                    await command.ExecuteNonQueryAsync();
                }
            }
            await app.StartAsync();
            using var rider = app.GetTestClient();
            using var stranger = app.GetTestClient();
            using var staff = app.GetTestClient();
            using var noPermission = app.GetTestClient();
            Assert.Equal(HttpStatusCode.Unauthorized, (await rider.GetAsync(Tickets)).StatusCode);
            var riderSession = await SeedSession(app, rider, "rider");
            var strangerSession = await SeedSession(app, stranger, "rider");
            var control = await SeedSession(app, staff, "control", "eng-02.updateTicket", "eng-02.getTicket",
                "eng-02.listTickets", "eng-02.addTicketMessage", "eng-02.closeTicket", "eng-02.getSupportSummary",
                "eng-02.previewNotification", "eng-02.sendNotification", "eng-02.getAttachmentAccess");
            await SeedSession(app, noPermission, "control");
            // External signing and scanning are test doubles; HTTP, session,
            // state transitions, database transactions and idempotency are real.
            const string uploads = "/api/v1/attachments/uploads";
            var uploadInput = new FileUploadRequest("receipt.pdf", "application/pdf", 100, new string('a', 64), "ticket");
            var uploadKey = Guid.NewGuid().ToString();
            storage.Unavailable = true;
            await AssertStorageUnavailable(await Send(rider, HttpMethod.Post, uploads, uploadInput, uploadKey));
            storage.Unavailable = false;
            storage.InvalidSignedUrl = true;
            await AssertStorageUnavailable(await Send(rider, HttpMethod.Post, uploads, uploadInput, uploadKey));
            storage.InvalidSignedUrl = false;
            foreach (var invalidHeaders in new UploadHeader[][]
            {
                [new("Content-Type", "application/pdf"), new("content-type", "application/pdf")],
                [new("Authorization", "private-signed-token")],
                [new("Proxy-Authorization", "private-signed-token")],
                [new("Host", "storage.example.invalid")],
                [new("Transfer-Encoding", "chunked")],
                [new("Content-Type", "image/png")],
                [new("Content-Length", "101")],
                [new("X-Signature", "value\r\nInjected: value")],
                [new("Invalid Name", "value")]
            })
            {
                storage.Headers = invalidHeaders;
                await AssertStorageUnavailable(await Send(rider, HttpMethod.Post, uploads, uploadInput, uploadKey));
            }
            storage.Headers = null;
            storage.UrlOverride = "https://storage.example.invalid/put#private-signed-token";
            await AssertStorageUnavailable(await Send(rider, HttpMethod.Post, uploads, uploadInput, uploadKey));
            storage.UrlOverride = null;
            var upload = await Read<UploadTicket>(await Send(rider, HttpMethod.Post, uploads, uploadInput, uploadKey));
            await using (var retryScope = app.Services.CreateAsyncScope())
            {
                var db = retryScope.ServiceProvider.GetRequiredService<NuqlaDbContext>();
                Assert.Equal(upload.UploadId, Assert.Single(await db.Set<SupportAttachment>().AsNoTracking().ToListAsync()).Id);
                Assert.Single(await db.IdempotencyRecords.Where(x => x.OperationId == "createAttachmentUpload").ToListAsync());
            }
            var uploadReplay = await Read<UploadTicket>(await Send(rider, HttpMethod.Post, uploads, uploadInput, uploadKey));
            Assert.Equal(upload.UploadId, uploadReplay.UploadId);
            Assert.Equal("PUT", upload.Method);
            var uploadPath = uploads + "/" + upload.UploadId;
            var accessPath = "/api/v1/attachments/" + upload.UploadId + "/access";
            Assert.Equal("pending", (await Read<UploadState>(await rider.GetAsync(uploadPath))).Status);
            Assert.Equal(HttpStatusCode.NotFound, (await stranger.GetAsync(uploadPath)).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await rider.GetAsync(accessPath)).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await Send(stranger, HttpMethod.Post, uploadPath + "/complete", new {}, Guid.NewGuid().ToString())).StatusCode);
            var completeKey = Guid.NewGuid().ToString();
            Assert.Equal("verifying", (await Read<UploadState>(await Send(rider, HttpMethod.Post, uploadPath + "/complete", new {}, completeKey))).Status);
            Assert.Equal(HttpStatusCode.NotFound, (await rider.GetAsync(accessPath)).StatusCode);
            Guid verificationEvent;
            await using (var eventScope = app.Services.CreateAsyncScope())
            {
                var db = eventScope.ServiceProvider.GetRequiredService<NuqlaDbContext>();
                verificationEvent = (await db.OutboxMessages.AsNoTracking().SingleAsync(o => o.EventType == "support.attachment.verify.requested")).Id;
            }
            async Task<AttachmentConsumptionResult> Consume(Guid eventId)
            {
                await using var scope = app.Services.CreateAsyncScope();
                return await scope.ServiceProvider.GetRequiredService<AttachmentVerificationConsumer>().ConsumeAsync(eventId, default);
            }
            async Task<IReadOnlyList<Guid>> PendingVerification(Guid? after = null)
            {
                await using var scope = app.Services.CreateAsyncScope();
                return await scope.ServiceProvider.GetRequiredService<IAttachmentVerificationQueue>().ReadPendingAsync(after, 10, default);
            }
            using var attachmentWorker = new AttachmentVerificationWorker(app.Services.GetRequiredService<IServiceScopeFactory>(), clock,
                new AttachmentVerificationWorkerOptions(10, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(30)),
                NullLogger<AttachmentVerificationWorker>.Instance);
            Assert.Equal(verificationEvent, Assert.Single(await PendingVerification()));
            Assert.Empty(await PendingVerification(verificationEvent));
            Assert.Equal(AttachmentConsumptionResult.Missing, await Consume(Guid.NewGuid()));
            storage.FailScan = true;
            await Assert.ThrowsAsync<InvalidOperationException>(() => Consume(verificationEvent));
            Assert.Equal(1, await attachmentWorker.RunBatchAsync(default));
            Assert.Equal(verificationEvent, Assert.Single(await PendingVerification()));
            Assert.Equal("verifying", (await Read<UploadState>(await rider.GetAsync(uploadPath))).Status);
            Assert.Equal(HttpStatusCode.NotFound, (await rider.GetAsync(accessPath)).StatusCode);
            await using (var failedScope = app.Services.CreateAsyncScope())
            {
                var db = failedScope.ServiceProvider.GetRequiredService<NuqlaDbContext>();
                Assert.Null((await db.OutboxMessages.SingleAsync(o => o.Id == verificationEvent)).PublishedAt);
            }
            storage.FailScan = false;
            var scanResults = await Task.WhenAll(Consume(verificationEvent), Consume(verificationEvent));
            Assert.Contains(AttachmentConsumptionResult.Processed, scanResults);
            Assert.Contains(AttachmentConsumptionResult.AlreadyProcessed, scanResults);
            Assert.Equal(AttachmentConsumptionResult.AlreadyProcessed, await Consume(verificationEvent));
            Assert.Empty(await PendingVerification());
            Assert.Equal(0, await attachmentWorker.RunBatchAsync(default));
            var ready = await Read<UploadState>(await Send(rider, HttpMethod.Post, uploadPath + "/complete", new {}, completeKey));
            Assert.Equal("ready", ready.Status);
            Assert.Equal(upload.UploadId, ready.AttachmentId);
            storage.Unavailable = true;
            await AssertStorageUnavailable(await rider.GetAsync(accessPath));
            Assert.Equal(HttpStatusCode.NotFound, (await stranger.GetAsync(accessPath)).StatusCode);
            storage.Unavailable = false;
            storage.InvalidSignedUrl = true;
            await AssertStorageUnavailable(await rider.GetAsync(accessPath));
            storage.InvalidSignedUrl = false;
            storage.UrlOverride = "https://user@storage.example.invalid/read";
            await AssertStorageUnavailable(await rider.GetAsync(accessPath));
            storage.UrlOverride = "https://storage.example.invalid/read#private-signed-token";
            await AssertStorageUnavailable(await rider.GetAsync(accessPath));
            storage.UrlOverride = null;
            Assert.Equal(Now.AddMinutes(2), (await Read<AttachmentAccess>(await rider.GetAsync(accessPath))).ExpiresAt);
            Assert.Equal(HttpStatusCode.NotFound, (await staff.GetAsync(accessPath)).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await stranger.GetAsync(accessPath)).StatusCode);
            var input = new TicketInput("Lost item", "trip", "Details", AttachmentIds: [upload.UploadId]);
            var key = Guid.NewGuid().ToString();
            var responses = await Task.WhenAll(Enumerable.Range(0, 3).Select(_ => Send(rider, HttpMethod.Post, Tickets, input, key)));
            var results = await Task.WhenAll(responses.Select(Read<Ticket>));
            var created = results[0];
            Assert.All(results, t => Assert.Equal(created.Id, t.Id));
            Assert.All(responses, r => Assert.Equal("\"1\"", r.Headers.ETag?.Tag));
            Assert.Equal(HttpStatusCode.Conflict, (await Send(rider, HttpMethod.Post, Tickets, input with { Subject = "Changed" }, key)).StatusCode);
            Assert.Single((await Read<TicketPage>(await rider.GetAsync(Tickets))).Items);
            Assert.Empty((await Read<TicketPage>(await stranger.GetAsync(Tickets))).Items);
            var path = Tickets + "/" + created.Id;
            Assert.Equal(HttpStatusCode.NotFound, (await stranger.GetAsync(path)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await noPermission.GetAsync(path)).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await staff.GetAsync(path)).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, (await Send(staff, HttpMethod.Put, path, new TicketUpdate("inProgress", control.ActorId))).StatusCode);
            var assigned = await Read<Ticket>(await Send(staff, HttpMethod.Put, path, new TicketUpdate("inProgress", control.ActorId), version: 1));
            Assert.Equal(2, assigned.Version);
            Assert.Equal(upload.UploadId, Assert.Single(assigned.Messages[0].Attachments!).Id);
            Assert.Equal(Now.AddMinutes(2), (await Read<AttachmentAccess>(await staff.GetAsync(accessPath))).ExpiresAt);
            Assert.Equal("immutable-test-version", storage.LastReadVersion);
            Assert.Equal(HttpStatusCode.PreconditionFailed, (await Send(staff, HttpMethod.Put, path, new TicketUpdate("inProgress", control.ActorId), version: 1)).StatusCode);
            var replyKey = Guid.NewGuid().ToString();
            var reply = await Read<Nuqla.Contracts.V1.TicketMessage>(await Send(staff, HttpMethod.Post, path + "/messages", new MessageInput("Private reply"), replyKey));
            var replay = await Read<Nuqla.Contracts.V1.TicketMessage>(await Send(staff, HttpMethod.Post, path + "/messages", new MessageInput("Private reply"), replyKey));
            Assert.Equal(reply.Id, replay.Id);
            var closed = await Read<Ticket>(await Send(staff, HttpMethod.Post, path + "/close", new Reason("resolved"), Guid.NewGuid().ToString(), 3));
            Assert.Equal("closed", closed.Status);
            Assert.Equal(4, closed.Version);
            Assert.Equal(2, closed.Messages.Count);
            Assert.Equal(reply.Id, closed.Messages[^1].Id);
            Assert.Equal(1, (await Read<SupportSummary>(await staff.GetAsync(Tickets + "/summary"))).ClosedThisWeek);
            Assert.Equal(HttpStatusCode.Forbidden, (await rider.GetAsync(Tickets + "/summary")).StatusCode);
            var inbox = await Read<NoticePage>(await rider.GetAsync(Notices));
            Assert.Equal(2, inbox.Items.Count);
            Assert.All(inbox.Items, n => Assert.DoesNotContain("Private reply", n.Body));
            Assert.Empty((await Read<NoticePage>(await stranger.GetAsync(Notices))).Items);
            var read = Notices + "/" + inbox.Items[0].Id + "/read";
            Assert.Equal(HttpStatusCode.NotFound, (await stranger.PostAsync(read, null)).StatusCode);
            Assert.Equal(HttpStatusCode.NoContent, (await rider.PostAsync(read, null)).StatusCode);
            Assert.Equal(HttpStatusCode.NoContent, (await rider.PostAsync(read, null)).StatusCode);
            Assert.NotNull((await Read<NoticePage>(await rider.GetAsync(Notices))).Items.Single(n => n.Id == inbox.Items[0].Id).ReadAt);
            Assert.Equal("https://support.example.invalid/contact", (await Read<SupportContact>(await rider.GetAsync("/api/v1/support/contact"))).Uri);
            // A publication receipt is not proof of actual delivery.
            audience.Ids = [riderSession.ActorId, strangerSession.ActorId];
            var noticeInput = new NoticeInput("Service notice", "Planned maintenance", "riders", ScheduledAt: Now.AddMinutes(5));
            Assert.Equal(HttpStatusCode.Forbidden, (await Send(rider, HttpMethod.Post, Notices + "/preview", noticeInput)).StatusCode);
            var preview = await Read<NoticePreview>(await Send(staff, HttpMethod.Post, Notices + "/preview", noticeInput));
            Assert.Equal(2, preview.RecipientCount);
            var confirm = new NoticeConfirmation(preview.Id);
            audience.Ids = [riderSession.ActorId, Guid.NewGuid()];
            Assert.Equal(HttpStatusCode.Conflict, (await Send(staff, HttpMethod.Post, Notices, confirm, Guid.NewGuid().ToString())).StatusCode);
            audience.Ids = [strangerSession.ActorId, riderSession.ActorId];
            var publicationKey = Guid.NewGuid().ToString();
            var published = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ => Send(staff, HttpMethod.Post, Notices, confirm, publicationKey)));
            var receipts = await Task.WhenAll(published.Select(Read<Notice>));
            Assert.All(receipts, r => Assert.Equal(preview.Id, r.Id));
            Assert.Equal(HttpStatusCode.Conflict, (await Send(staff, HttpMethod.Post, Notices, confirm, Guid.NewGuid().ToString())).StatusCode);
            Assert.Equal(2, (await Read<NoticePage>(await rider.GetAsync(Notices))).Items.Count);
            await using var final = app.Services.CreateAsyncScope();
            var verify = final.ServiceProvider.GetRequiredService<NuqlaDbContext>();
            var storedTicket = Assert.Single(await verify.Set<SupportTicket>().ToListAsync());
            Assert.Equal("resolved", storedTicket.ClosureReason);
            Assert.Equal(2, storedTicket.Messages.Count);
            Assert.Equal(2, await verify.Set<RecipientNotice>().CountAsync(n => n.RecipientId == riderSession.ActorId));
            Assert.Equal(2, await verify.OutboxMessages.CountAsync(o => o.EventType == "support.notice.push.requested"));
            var consumedVerification = Assert.Single(await verify.OutboxMessages.Where(o => o.EventType == "support.attachment.verify.requested").ToListAsync());
            Assert.NotNull(consumedVerification.PublishedAt);
            Assert.Single(await verify.OutboxMessages.Where(o => o.EventType == "support.notice.broadcast.requested").ToListAsync());
            var storedAttachment = Assert.Single(await verify.Set<SupportAttachment>().ToListAsync());
            Assert.Equal(storedTicket.Id, storedAttachment.TicketId);
            var uploadRecord = Assert.Single(await verify.IdempotencyRecords.Where(r => r.OperationId == "createAttachmentUpload").ToListAsync());
            Assert.DoesNotContain("https://", uploadRecord.ResponseJson);
            async Task<PublicationDispatchResult> Dispatch()
            {
                await using var scope = app.Services.CreateAsyncScope();
                return await scope.ServiceProvider.GetRequiredService<NoticePublicationDispatcher>().DispatchAsync(preview.Id, default);
            }
            async Task<IReadOnlyList<Guid>> Due(Guid? after = null)
            {
                await using var scope = app.Services.CreateAsyncScope();
                return await scope.ServiceProvider.GetRequiredService<INoticePublicationQueue>().ReadDueAsync(clock.GetUtcNow(), after, 10, default);
            }
            using var worker = new NoticePublicationWorker(app.Services.GetRequiredService<IServiceScopeFactory>(), clock,
                new NoticePublicationWorkerOptions(10, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(30)),
                NullLogger<NoticePublicationWorker>.Instance);
            Assert.Empty(await Due());
            Assert.Equal(0, await worker.RunBatchAsync(default));
            Assert.Equal(PublicationDispatchResult.NotDue, await Dispatch());
            clock.Now = Now.AddMinutes(5);
            Assert.Equal(preview.Id, Assert.Single(await Due()));
            Assert.Empty(await Due(preview.Id));
            Assert.Equal(PublicationDispatchResult.ScopeBlocked, await Dispatch());
            Assert.Equal(1, await worker.RunBatchAsync(default));
            Assert.Equal(preview.Id, Assert.Single(await Due()));
            dispatchScope.Eligibility = new PublicationEligibility([riderSession.ActorId, Guid.NewGuid()], true);
            await Assert.ThrowsAsync<InvalidOperationException>(Dispatch);
            // Only the rider opts into marketing. A fresh account read must
            // exclude the stranger even though both were in the confirmed set.
            var pushEvents = await verify.OutboxMessages.AsNoTracking().Where(o => o.EventType == "support.notice.push.requested").OrderBy(o => o.Id).Select(o => o.Id).ToListAsync();
            Assert.Equal(2, pushEvents.Count);
            async Task<PushConsumptionResult> ConsumePush(Guid eventId)
            {
                await using var scope = app.Services.CreateAsyncScope();
                return await scope.ServiceProvider.GetRequiredService<NoticePushConsumer>().ConsumeAsync(eventId, default);
            }
            async Task<IReadOnlyList<Guid>> PendingPush(Guid? after = null)
            {
                await using var scope = app.Services.CreateAsyncScope();
                return await scope.ServiceProvider.GetRequiredService<INoticePushQueue>().ReadPendingAsync(after, 10, default);
            }
            using var pushWorker = new NoticePushWorker(app.Services.GetRequiredService<IServiceScopeFactory>(), clock,
                new NoticePushWorkerOptions(1, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(30)),
                NullLogger<NoticePushWorker>.Instance);
            Assert.Equal(pushEvents, await PendingPush());
            Assert.Equal(pushEvents[1], Assert.Single(await PendingPush(pushEvents[0])));
            Assert.Equal(PushConsumptionResult.Missing, await ConsumePush(verificationEvent));
            push.Outcome = PushProviderOutcome.Retry;
            Assert.Equal(PushConsumptionResult.Retry, await ConsumePush(pushEvents[0]));
            Assert.Equal(1, await pushWorker.RunBatchAsync(default));
            Assert.Equal(2, push.Calls);
            Assert.Equal(pushEvents, await PendingPush());
            Assert.Null((await verify.OutboxMessages.AsNoTracking().SingleAsync(o => o.Id == pushEvents[0])).PublishedAt);
            Assert.Equal(NoticeDeliveryStatus.Pending, (await verify.Set<RecipientNotice>().AsNoTracking().SingleAsync(n => n.Id == pushEvents[0])).DeliveryStatus);
            push.Outcome = PushProviderOutcome.ConfirmedDelivery;
            var pushResults = await Task.WhenAll(ConsumePush(pushEvents[0]), ConsumePush(pushEvents[0]));
            Assert.Contains(PushConsumptionResult.Processed, pushResults);
            Assert.Contains(PushConsumptionResult.AlreadyProcessed, pushResults);
            Assert.Equal(3, push.Calls);
            Assert.Equal((pushEvents[0], riderSession.ActorId, pushEvents[0]), push.LastRequest);
            Assert.Equal(NoticeDeliveryStatus.Delivered, (await verify.Set<RecipientNotice>().AsNoTracking().SingleAsync(n => n.Id == pushEvents[0])).DeliveryStatus);
            var recipient = await verify.Set<UserAccount>().SingleAsync(a => a.Id == riderSession.ActorId);
            recipient.UpdatePreferences("ar", false, true);
            await verify.SaveChangesAsync();
            Assert.Equal(1, await pushWorker.RunBatchAsync(default));
            Assert.Empty(await PendingPush());
            Assert.Equal(0, await pushWorker.RunBatchAsync(default));
            Assert.Equal(PushConsumptionResult.AlreadyProcessed, await ConsumePush(pushEvents[1]));
            Assert.Equal(3, push.Calls);
            Assert.NotNull((await verify.OutboxMessages.AsNoTracking().SingleAsync(o => o.Id == pushEvents[1])).PublishedAt);
            Assert.Equal(NoticeDeliveryStatus.Pending, (await verify.Set<RecipientNotice>().AsNoTracking().SingleAsync(n => n.Id == pushEvents[1])).DeliveryStatus);
            dispatchScope.Eligibility = new PublicationEligibility([riderSession.ActorId, strangerSession.ActorId], true);
            var dispatchResults = await Task.WhenAll(Dispatch(), Dispatch());
            Assert.Contains(PublicationDispatchResult.Processed, dispatchResults);
            Assert.Contains(PublicationDispatchResult.AlreadyProcessed, dispatchResults);
            Assert.Equal(PublicationDispatchResult.AlreadyProcessed, await Dispatch());
            Assert.Empty(await Due());
            Assert.Equal(0, await worker.RunBatchAsync(default));
            var publicationInbox = await Read<NoticePage>(await rider.GetAsync(Notices));
            Assert.Equal(3, publicationInbox.Items.Count);
            var materialized = Assert.Single(publicationInbox.Items, n => n.ResourceId == preview.Id);
            Assert.Equal("broadcast", materialized.Kind);
            Assert.Equal("Service notice", materialized.Title);
            Assert.Empty((await Read<NoticePage>(await stranger.GetAsync(Notices))).Items);
            Assert.Equal(2, await verify.OutboxMessages.CountAsync(o => o.EventType == "support.notice.push.requested"));
            Assert.NotNull((await verify.OutboxMessages.AsNoTracking().SingleAsync(o => o.Id == preview.Id)).PublishedAt);

            // The reporting reader is an internal port, not a new HTTP route.
            // Use the actual session service and the same migrated support rows.
            using var reportClient = app.GetTestClient();
            var reportSession = await SeedSession(app, reportClient, "control",
                "adm-01.getDashboard", "adm-01.getRiderReport");
            await using var reporting = app.Services.CreateAsyncScope();
            var sessionService = reporting.ServiceProvider.GetRequiredService<SessionService>();
            var reportActor = Assert.IsType<AuthenticatedActor>(
                await sessionService.AuthenticateAsync(reportSession.AccessToken, default));
            var city = Guid.NewGuid();
            reportScope.ActorId = reportActor.Id;
            reportScope.CityId = city;
            reportScope.Ids = [storedTicket.Id];
            var reports = reporting.ServiceProvider.GetRequiredService<ISupportReportingReader>();
            var dashboard = new SupportReportRequest("getDashboard", city);
            var complaints = new SupportReportRequest("getRiderReport", city, Now.AddDays(-1), clock.GetUtcNow());
            var openFacts = Assert.IsType<SupportReportFacts>(await reports.ReadAsync(reportActor, dashboard, default));
            Assert.Equal("openSupportTickets", openFacts.Metric);
            Assert.Equal(0, openFacts.Count); // the real ticket was closed through HTTP
            var complaintFacts = Assert.IsType<SupportReportFacts>(await reports.ReadAsync(reportActor, complaints, default));
            Assert.Equal("riderComplaintTickets", complaintFacts.Metric);
            Assert.Equal(1, complaintFacts.Count);
            Assert.True(await reports.IsCurrentAsync(reportActor, complaints, complaintFacts, default));
            Assert.Null(await reports.ReadAsync(reportActor, complaints with { CityId = Guid.NewGuid() }, default));
            var requester = Assert.IsType<AuthenticatedActor>(
                await sessionService.AuthenticateAsync(riderSession.AccessToken, default));
            Assert.Null(await reports.ReadAsync(requester, complaints, default));
            reportScope.Revision = "changed";
            Assert.False(await reports.IsCurrentAsync(reportActor, complaints, complaintFacts, default));
            await using (var logout = app.Services.CreateAsyncScope())
                await logout.ServiceProvider.GetRequiredService<SessionService>().LogoutAsync(reportSession.AccessToken, default);
            Assert.Null(await reports.ReadAsync(reportActor, complaints, default));
            Assert.False(await reports.IsCurrentAsync(reportActor, dashboard, openFacts, default));

        }
        finally
        {
            await app.StopAsync();
            if (migrated)
            {
                if (databaseCreated)
                {
                    var options = new DbContextOptionsBuilder<NuqlaDbContext>();
                    NuqlaDbContext.Configure(options, pg.ConnectionString);
                    await using var db = new NuqlaDbContext(options.Options);
                    await db.Database.EnsureDeletedAsync();
                }
            }
            else
            {
                await using var c = new NpgsqlConnection(pg.ConnectionString);
                await c.OpenAsync();
                using var identifiers = new NpgsqlCommandBuilder();
                await using var command = new NpgsqlCommand("DROP SCHEMA IF EXISTS " + identifiers.QuoteIdentifier(Schema) + " CASCADE", c);
                await command.ExecuteNonQueryAsync();
            }
        }
    }

    private static async Task<Session> SeedSession(WebApplication app, HttpClient client, string role, params string[] permissions)
    {
        await using var scope = app.Services.CreateAsyncScope();
        var repo = scope.ServiceProvider.GetRequiredService<IIdentityRepository>();
        var account = new UserAccount(Guid.NewGuid(), role == "control" ? "admin:" + Guid.NewGuid().ToString("N")[..12] : IdentityTestHost.Phone(), role, Now);
        if (role == "control") account.SetPermissions(permissions);
        repo.Add(account);
        var session = scope.ServiceProvider.GetRequiredService<SessionService>().Create(account);
        await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveAsync(default);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.AccessToken);
        return session;
    }

    private static async Task AssertStorageUnavailable(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.Contains("storage_unavailable", body);
        Assert.DoesNotContain("storage.example.invalid", body);
        Assert.DoesNotContain("private-signed-token", body);
    }

    private static async Task<T> Read<T>(HttpResponseMessage response)
    {
        var json = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, $"{response.StatusCode}: {json}");
        return Wire.Decode<T>(json);
    }

    private static async Task<HttpResponseMessage> Send(HttpClient client, HttpMethod method, string path,
        object body, string? key = null, long? version = null)
    {
        using var request = new HttpRequestMessage(method, path) { Content = JsonContent.Create(body, options: ContractJson.CreateOptions()) };
        if (key is not null) request.Headers.Add("Idempotency-Key", key);
        if (version is not null) request.Headers.IfMatch.Add(new EntityTagHeaderValue($"\"{version}\""));
        return await client.SendAsync(request);
    }

    private sealed class NoTrips : ISupportTripAuthority
    {
        public Task<bool> IsParticipantAsync(Guid actorId, string role, Guid tripId, CancellationToken ct) => Task.FromResult(false);
    }
    private sealed class TestAssignment : ISupportAssignmentAuthority
    {
        public Task<bool> CanTriageAsync(AuthenticatedActor actor, SupportTicket ticket, CancellationToken ct) => Task.FromResult(ticket.AssignedStaffId is null);
        public Task<bool> CanAssignAsync(AuthenticatedActor actor, SupportTicket ticket, Guid? targetStaffId, CancellationToken ct) => Task.FromResult(targetStaffId == actor.Id);
    }
    private sealed class TestAudience : INoticeAudienceAuthority
    {
        public IReadOnlyCollection<Guid>? Ids { get; set; }
        public Task<IReadOnlyCollection<Guid>?> ResolveAsync(AuthenticatedActor actor, string operation, string audience, Guid? cityId, CancellationToken ct) => Task.FromResult(Ids);
    }
    private sealed class TestStorage : IPrivateAttachmentStorage
    {
        public string? LastReadVersion { get; private set; }
        public bool FailScan { get; set; }
        public bool Unavailable { get; set; }
        public bool InvalidSignedUrl { get; set; }
        public IReadOnlyList<UploadHeader>? Headers { get; set; }
        public string? UrlOverride { get; set; }
        public Task<UploadTicket> SignPutAsync(SupportAttachment a, CancellationToken ct)
        {
            if (Unavailable) throw new AttachmentStorageUnavailableException();
            return Task.FromResult(new UploadTicket(a.Id, UrlOverride ?? (InvalidSignedUrl
                ? "http://storage.example.invalid/put?private-signed-token"
                : "https://storage.example.invalid/put"), a.ExpiresAt, "PUT", a.ContentType,
                Headers ?? [new UploadHeader("Content-Type", a.ContentType)]));
        }
        public Task<AttachmentAccess> SignReadAsync(Guid id, string objectVersion, DateTimeOffset expiresAt, CancellationToken ct)
        {
            if (Unavailable) throw new AttachmentStorageUnavailableException();
            LastReadVersion = objectVersion;
            return Task.FromResult(new AttachmentAccess(UrlOverride ?? (InvalidSignedUrl
                ? "http://storage.example.invalid/read?private-signed-token"
                : "https://storage.example.invalid/read"), expiresAt));
        }
        public Task DeleteAsync(Guid id, string? objectVersion, CancellationToken ct) => Task.CompletedTask;
        public Task<AttachmentVerificationEvidence> InspectAndScanAsync(Guid id, CancellationToken ct) =>
            FailScan ? Task.FromException<AttachmentVerificationEvidence>(new InvalidOperationException("Test scanner unavailable")) :
                Task.FromResult(new AttachmentVerificationEvidence("immutable-test-version", 100, "application/pdf", new string('a', 64), true));
    }
    private sealed class TestPublicationAuthority : INoticePublicationAuthority
    {
        public PublicationEligibility? Eligibility { get; set; }
        public Task<PublicationEligibility?> ReauthorizeAsync(NoticeDraft draft, IReadOnlyCollection<Guid> confirmedRecipients, CancellationToken ct) => Task.FromResult(Eligibility);
    }
    private sealed class TestPush : ISupportPushProvider
    {
        public PushProviderOutcome Outcome { get; set; }
        public int Calls { get; private set; }
        public (Guid, Guid, Guid) LastRequest { get; private set; }
        public Task<PushProviderOutcome> DeliverAsync(Guid eventId, Guid recipientId, Guid noticeId, CancellationToken ct)
        {
            Calls++;
            LastRequest = (eventId, recipientId, noticeId);
            return Task.FromResult(Outcome);
        }
    }
    // Explicit test-only complete cohort; never registered by production.
    private sealed class TestReportingScope : ISupportReportingScope
    {
        public Guid ActorId { get; set; }
        public Guid CityId { get; set; }
        public IReadOnlyCollection<Guid> Ids { get; set; } = [];
        public string Revision { get; set; } = "test-v1";
        public Task<SupportReportTicketScope?> ResolveAsync(AuthenticatedActor actor, SupportReportRequest request,
            DateTimeOffset observedAt, CancellationToken ct) =>
            Task.FromResult<SupportReportTicketScope?>(actor.Id == ActorId && request.CityId == CityId
                ? new(Revision, Ids, true) : null);
    }
}
