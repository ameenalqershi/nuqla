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

namespace Nuqla.IntegrationTests.Messaging;

/// <summary>A phone's push address belongs to the live sign-in that registered it last, and only that
/// registration is removed when the provider says it is gone.</summary>
public sealed class PushDeviceAuthorityTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 31, 0, 0, 0, TimeSpan.Zero);
    private static readonly string Phone = new('p', 40);

    private sealed record World(DbContextOptions<NuqlaDbContext> Options, TestClock Clock, UserAccount First, UserAccount Second,
        LoginSession FirstLogin, LoginSession SecondLogin)
    {
        public NuqlaDbContext Open() => new(Options);
        public async Task Register(UserAccount who, LoginSession login, string? role = null)
        {
            await using var db = Open();
            await new PushDeviceService(db, new EfUnitOfWork(db), Clock)
                .RegisterAsync(new(who.Id, login.Id, role ?? who.Role, []), new PushDeviceInput(Phone, "android"), default);
        }
        public async Task Change(Action<UserAccount, LoginSession> change)
        {
            await using var db = Open();
            change(await db.Set<UserAccount>().SingleAsync(a => a.Id == First.Id), await db.Set<LoginSession>().SingleAsync(s => s.Id == FirstLogin.Id));
            await db.SaveChangesAsync();
        }
        public async Task<PushDevice[]> Devices() { await using var db = Open(); return await db.Set<PushDevice>().AsNoTracking().ToArrayAsync(); }
    }

    private static async Task Run(Func<World, Task> test)
    {
        var cs = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("NUQLA_TEST_POSTGRES"));
        Assert.EndsWith("_test", cs.Database ?? "", StringComparison.Ordinal);
        cs.Database = "nuqla_push_" + Guid.NewGuid().ToString("N") + "_test";
        var options = new DbContextOptionsBuilder<NuqlaDbContext>();
        NuqlaDbContext.Configure(options, cs.ConnectionString);
        await using var db = new NuqlaDbContext(options.Options);
        try
        {
            await db.Database.GetService<IRelationalDatabaseCreator>().CreateAsync();
            await DatabaseMigrator.MigrateAsync(db);
            string Hash() => Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
            UserAccount Person() => new(Guid.NewGuid(), IdentityTestHost.Phone(), "rider", Now.AddDays(-1));
            LoginSession Login(UserAccount a) => new(Guid.NewGuid(), a.Id, Guid.NewGuid(), Hash(), Hash(), Now);
            var first = Person(); var second = Person(); var firstLogin = Login(first); var secondLogin = Login(second);
            db.AddRange(first, second, firstLogin, secondLogin);
            await db.SaveChangesAsync();
            await test(new(options.Options, new TestClock { Now = Now }, first, second, firstLogin, secondLogin));
        }
        finally { NpgsqlConnection.ClearAllPools(); await db.Database.EnsureDeletedAsync(); }
    }

    private static async Task Refused(Func<Task> register)
    {
        var fault = await Assert.ThrowsAsync<AppFault>(register);
        Assert.Equal((401, "invalid_or_expired_token"), (fault.Status, fault.Code));
    }

    [PostgresFact]
    public Task OnlyALiveSignInOfAnActiveAccountTakesOverThePhone() => Run(async w =>
    {
        await w.Register(w.Second, w.SecondLogin);
        Task Attempt() => w.Register(w.First, w.FirstLogin);
        w.Clock.Now = Now.AddTicks(-10); await Refused(Attempt);          // not created yet
        w.Clock.Now = w.FirstLogin.AccessExpiresAt; await Refused(Attempt); // expired at this very moment
        w.Clock.Now = Now.AddSeconds(1);
        await Refused(() => w.Register(w.First, w.SecondLogin));
        await Refused(() => w.Register(w.First, w.FirstLogin, "captain"));
        await w.Change((account, _) => account.Suspend()); await Refused(Attempt);
        Assert.Equal(w.Second.Id, Assert.Single(await w.Devices()).ActorId);
        await w.Change((account, _) => account.Reactivate());
        await Attempt();
        Assert.Equal(w.First.Id, Assert.Single(await w.Devices()).ActorId);
        await w.Change((_, login) => login.Revoke(Now.AddSeconds(2))); await Refused(Attempt);
    });

    /// <summary>While the provider answers "unregistered", the phone is registered again.</summary>
    [PostgresFact]
    public async Task ALateUnregisteredAnswerNeverRemovesANewerRegistration()
    {
        await Late(otherAccount: true, seconds: 1);
        await Late(otherAccount: true, seconds: 0);
        await Late(otherAccount: false, seconds: 1);
    }

    private static Task Late(bool otherAccount, int seconds) => Run(async w =>
    {
        await w.Register(w.First, w.FirstLogin);
        var id = await Deliver(w, async () =>
        {
            w.Clock.Now = Now.AddSeconds(seconds);
            await (otherAccount ? w.Register(w.Second, w.SecondLogin) : w.Register(w.First, w.FirstLogin));
        });
        var device = Assert.Single(await w.Devices());
        Assert.Equal(otherAccount ? (w.Second.Id, w.SecondLogin.FamilyId) : (w.First.Id, w.FirstLogin.FamilyId), (device.ActorId, device.SessionFamilyId));
        // The answer about an unchanged registration still removes it.
        if (!otherAccount) { await Deliver(w, () => Task.CompletedTask, id); Assert.Empty(await w.Devices()); }
    });

    private static async Task<Guid> Deliver(World w, Func<Task> meanwhile, Guid? existing = null)
    {
        await using var db = w.Open();
        var id = existing;
        if (id is null)
        {
            var notice = new RecipientNotice(w.First.Id, "test", "test", "account", Now);
            db.Add(notice); await db.SaveChangesAsync(); id = notice.Id;
        }
        using var rsa = RSA.Create(2048);
        using var account = new FirebaseAccount(JsonSerializer.Serialize(new
        {
            project_id = "nuqla-test", client_email = "push@nuqla-test.invalid",
            token_uri = "https://oauth2.googleapis.com/token", private_key = rsa.ExportPkcs8PrivateKeyPem(),
        }));
        using var http = new HttpClient(new Provider(async request =>
        {
            if (request.RequestUri!.Host == "oauth2.googleapis.com") return Json(HttpStatusCode.OK, "{\"access_token\":\"fake\",\"expires_in\":3600}");
            await meanwhile();
            return Json(HttpStatusCode.NotFound, "{\"error\":{\"details\":[{\"errorCode\":\"UNREGISTERED\"}]}}");
        }));
        Assert.Equal(PushProviderOutcome.PermanentFailure,
            await new FirebasePushProvider(db, http, account, w.Clock).DeliverAsync(Guid.NewGuid(), w.First.Id, id.Value, default));
        return id.Value;
    }

    private static HttpResponseMessage Json(HttpStatusCode code, string body) => new(code) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    private sealed class Provider(Func<HttpRequestMessage, Task<HttpResponseMessage>> reply) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => reply(request);
    }
}
