using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;
using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Application.Support;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Support;
using Nuqla.Infrastructure.Messaging;
using Nuqla.Infrastructure.Persistence;

namespace Nuqla.IntegrationTests.Regression.Round09;

public sealed class PushDeviceAuthorityTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 31, 0, 0, 0, TimeSpan.Zero);
    private static string Hash() => Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
    private static string Token() => "fake-device-" + Guid.NewGuid().ToString("N");

    private sealed record Fixture(DbContextOptions<NuqlaDbContext> Options, TestClock Clock,
        UserAccount First, UserAccount Second, LoginSession FirstSession, LoginSession SecondSession)
    {
        public NuqlaDbContext Open() => new(Options);
        public AuthenticatedActor Actor(UserAccount a, LoginSession s) => new(a.Id, s.Id, a.Role, []);
        public async Task Register(UserAccount a, LoginSession s, string token)
        {
            await using var db = Open();
            await new PushDeviceService(db, new EfUnitOfWork(db), Clock)
                .RegisterAsync(Actor(a, s), new PushDeviceInput(token, "android"), default);
        }
    }

    private static async Task Run(Func<Fixture, Task> test, DateTimeOffset? firstCreated = null)
    {
        var cs = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("NUQLA_TEST_POSTGRES"));
        Assert.EndsWith("_test", cs.Database ?? "", StringComparison.Ordinal);
        cs.Database = "nuqla_round9_" + Guid.NewGuid().ToString("N") + "_test";
        var options = new DbContextOptionsBuilder<NuqlaDbContext>();
        NuqlaDbContext.Configure(options, cs.ConnectionString);
        await using var setup = new NuqlaDbContext(options.Options);
        var clock = new TestClock { Now = Now };
        try
        {
            await setup.Database.GetService<IRelationalDatabaseCreator>().CreateAsync();
            await DatabaseMigrator.MigrateAsync(setup);
            var first = new UserAccount(Guid.NewGuid(), IdentityTestHost.Phone(), "rider", Now.AddHours(-2));
            var second = new UserAccount(Guid.NewGuid(), IdentityTestHost.Phone(), "rider", Now.AddHours(-2));
            LoginSession Login(UserAccount a, DateTimeOffset created) =>
                new(Guid.NewGuid(), a.Id, Guid.NewGuid(), Hash(), Hash(), created);
            var firstSession = Login(first, firstCreated ?? Now);
            var secondSession = Login(second, Now);
            setup.AddRange(first, second, firstSession, secondSession);
            await setup.SaveChangesAsync();
            await test(new(options.Options, clock, first, second, firstSession, secondSession));
        }
        finally { NpgsqlConnection.ClearAllPools(); await setup.Database.EnsureDeletedAsync(); }
    }

    // These invoke the actual application service, not an HTTP auth bypass.
    // The usual HTTP bearer middleware is a separate protection layer.
    [PostgresFact]
    public Task ExpiredAccessSessionCannotRebindAnotherAccountsDevice() => Run(async f =>
    {
        var token = Token();
        await f.Register(f.Second, f.SecondSession, token);
        f.Clock.Now = f.FirstSession.AccessExpiresAt;
        await Assert.ThrowsAsync<AppFault>(() => f.Register(f.First, f.FirstSession, token));
        await using var db = f.Open();
        Assert.Equal(f.Second.Id, (await db.Set<PushDevice>().SingleAsync()).ActorId);
    }, Now.AddMinutes(-14));

    [PostgresFact]
    public Task FutureSessionCannotRegisterDevice() => Run(async f =>
    {
        await Assert.ThrowsAsync<AppFault>(() => f.Register(f.First, f.FirstSession, Token()));
        await using var db = f.Open();
        Assert.Empty(await db.Set<PushDevice>().ToListAsync());
    }, Now.AddMinutes(1));

    [PostgresFact]
    public Task SuspendedAccountCannotRegisterDeviceEvenIfSessionRowStillExists() => Run(async f =>
    {
        await using (var db = f.Open())
        {
            var a = await db.Set<UserAccount>().SingleAsync(x => x.Id == f.First.Id);
            a.Suspend();
            await db.SaveChangesAsync();
        }
        await Assert.ThrowsAsync<AppFault>(() => f.Register(f.First, f.FirstSession, Token()));
        await using var verify = f.Open();
        Assert.Empty(await verify.Set<PushDevice>().ToListAsync());
    });

    [PostgresFact]
    public Task RevokedSessionCannotRebindDevice() => Run(async f =>
    {
        var token = Token();
        await f.Register(f.Second, f.SecondSession, token);
        await using (var db = f.Open())
        {
            var s = await db.Set<LoginSession>().SingleAsync(x => x.Id == f.FirstSession.Id);
            s.Revoke(Now);
            await db.SaveChangesAsync();
        }
        await Assert.ThrowsAsync<AppFault>(() => f.Register(f.First, f.FirstSession, token));
        await using var verify = f.Open();
        Assert.Equal(f.Second.Id, (await verify.Set<PushDevice>().SingleAsync()).ActorId);
    });

    [PostgresFact]
    public Task ValidAccountSwitchReusesOneDeviceRow() => Run(async f =>
    {
        var token = Token();
        await f.Register(f.First, f.FirstSession, token);
        f.Clock.Now = Now.AddSeconds(1);
        await f.Register(f.Second, f.SecondSession, token);
        await using var db = f.Open();
        var row = await db.Set<PushDevice>().SingleAsync();
        Assert.Equal(f.Second.Id, row.ActorId);
        Assert.Equal(f.SecondSession.FamilyId, row.SessionFamilyId);
    });

    // A fake provider delays the UNREGISTERED answer until another account
    // has legitimately registered the same device. Never contact real FCM.
    [PostgresFact]
    public Task LateProviderRejectionCannotDeleteNewAccountBinding() => Run(async f =>
    {
        var token = Token();
        await f.Register(f.First, f.FirstSession, token);
        var notice = new RecipientNotice(f.First.Id, "test", "test", "account", Now);
        await using (var db = f.Open())
        {
            db.Add(notice);
            await db.SaveChangesAsync();
        }
        using var rsa = RSA.Create(2048);
        using var account = new FirebaseAccount(JsonSerializer.Serialize(new
        {
            project_id = "nuqla-test", client_email = "push@nuqla-test.invalid",
            token_uri = "https://oauth2.googleapis.com/token", private_key = rsa.ExportPkcs8PrivateKeyPem()
        }));
        var sends = 0;
        using var http = new HttpClient(new FakeProvider(async request =>
        {
            if (request.RequestUri!.Host == "oauth2.googleapis.com")
                return Json(HttpStatusCode.OK, "{\"access_token\":\"fake-only\",\"expires_in\":3600}");
            Assert.Equal("fcm.googleapis.com", request.RequestUri.Host);
            sends++;
            f.Clock.Now = Now.AddSeconds(1);
            await f.Register(f.Second, f.SecondSession, token);
            return Json(HttpStatusCode.NotFound, "{\"error\":{\"details\":[{\"errorCode\":\"UNREGISTERED\"}]}}");
        }));
        await using (var db = f.Open())
            await new FirebasePushProvider(db, http, account, f.Clock).DeliverAsync(Guid.NewGuid(), f.First.Id, notice.Id, default);
        Assert.Equal(1, sends);
        await using var verify = f.Open();
        var current = Assert.Single(await verify.Set<PushDevice>().ToListAsync());
        Assert.Equal(f.Second.Id, current.ActorId);
        Assert.Equal(f.SecondSession.FamilyId, current.SessionFamilyId);
    });

    private static HttpResponseMessage Json(HttpStatusCode code, string content) =>
        new(code) { Content = new StringContent(content, Encoding.UTF8, "application/json") };

    private sealed class FakeProvider(Func<HttpRequestMessage, Task<HttpResponseMessage>> reply) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => reply(request);
    }
}
