using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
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

    [PostgresFact]
    public async Task TicketAndInboxHttpJourneysUseRealSessionsTransactionsAndReplay()
    {
        var connection = Environment.GetEnvironmentVariable("NUQLA_TEST_POSTGRES");
        Assert.False(string.IsNullOrWhiteSpace(connection));
        var pg = new NpgsqlConnectionStringBuilder(connection);
        Assert.EndsWith("_test", pg.Database ?? "", StringComparison.Ordinal);
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Testing" });
        builder.WebHost.UseTestServer();
        builder.Configuration["ConnectionStrings:Nuqla"] = pg.ConnectionString;
        builder.Configuration["Identity:OtpHashKey"] = "isolated-support-http-test-only";
        builder.AddNuqla();
        builder.Services.AddDbContext<NuqlaDbContext>(o => o.ReplaceService<IModelCustomizer, TestModelCustomizer>());
        builder.Services.RemoveAll<TimeProvider>();
        builder.Services.AddSingleton<TimeProvider>(new TestClock { Now = Now });
        builder.Services.AddSingleton<ISupportTripAuthority, NoTrips>();
        builder.Services.AddSingleton<ISupportAssignmentAuthority, TestAssignment>();
        builder.Services.AddSingleton(new SupportInformationOptions("Asia/Aden", DayOfWeek.Sunday, null, "https://support.example.invalid/contact"));
        builder.Services.AddSupportCore().AddSupportInformation();
        await using var app = builder.Build();
        app.UseExceptionHandler();
        app.UseStatusCodePages();
        app.UseRouting();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapSupport();
        app.MapSupportInformation();
        try
        {
            await using (var scope = app.Services.CreateAsyncScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<NuqlaDbContext>();
                Assert.All(db.Model.GetEntityTypes().Where(e => e.GetTableName() is not null), e => Assert.Equal(Schema, e.GetSchema()));
                await using var c = new NpgsqlConnection(pg.ConnectionString);
                await c.OpenAsync();
                await using var command = new NpgsqlCommand(db.Database.GenerateCreateScript(), c);
                await command.ExecuteNonQueryAsync();
            }
            await app.StartAsync();
            using var rider = app.GetTestClient();
            using var stranger = app.GetTestClient();
            using var staff = app.GetTestClient();
            using var noPermission = app.GetTestClient();
            Assert.Equal(HttpStatusCode.Unauthorized, (await rider.GetAsync(Tickets)).StatusCode);
            var riderSession = await SeedSession(app, rider, "rider");
            await SeedSession(app, stranger, "rider");
            var control = await SeedSession(app, staff, "control", "eng-02.updateTicket", "eng-02.getTicket",
                "eng-02.listTickets", "eng-02.addTicketMessage", "eng-02.closeTicket", "eng-02.getSupportSummary");
            await SeedSession(app, noPermission, "control");
            var input = new TicketInput("Lost item", "trip", "Details");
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
            await using var final = app.Services.CreateAsyncScope();
            var verify = final.ServiceProvider.GetRequiredService<NuqlaDbContext>();
            var storedTicket = Assert.Single(await verify.Set<SupportTicket>().ToListAsync());
            Assert.Equal("resolved", storedTicket.ClosureReason);
            Assert.Equal(2, storedTicket.Messages.Count);
            Assert.Equal(2, await verify.Set<RecipientNotice>().CountAsync(n => n.RecipientId == riderSession.ActorId));
            Assert.Equal(2, await verify.OutboxMessages.CountAsync(o => o.EventType == "support.notice.push.requested"));
        }
        finally
        {
            await app.StopAsync();
            await using var c = new NpgsqlConnection(pg.ConnectionString);
            await c.OpenAsync();
            using var identifiers = new NpgsqlCommandBuilder();
            await using var command = new NpgsqlCommand("DROP SCHEMA IF EXISTS " + identifiers.QuoteIdentifier(Schema) + " CASCADE", c);
            await command.ExecuteNonQueryAsync();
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
}
