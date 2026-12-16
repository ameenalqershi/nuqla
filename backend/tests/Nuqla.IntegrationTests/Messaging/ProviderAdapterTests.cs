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
using Nuqla.Infrastructure.Support;

namespace Nuqla.IntegrationTests.Messaging;

/// <summary>Adapters against recorded wire shapes. No provider account is contacted.</summary>
public sealed class ProviderAdapterTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 17, 8, 0, 0, TimeSpan.Zero);

    private sealed class Wire(Func<HttpRequestMessage, string, HttpResponseMessage> reply) : HttpMessageHandler
    {
        public List<(HttpRequestMessage Request, string Body)> Sent { get; } = [];
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(ct);
            Sent.Add((request, body));
            return reply(request, body);
        }
    }

    [Fact]
    public async Task TwilioSendsOneMessageAndHidesProviderFailures()
    {
        var status = HttpStatusCode.Created;
        var wire = new Wire((_, _) => new(status) { Content = new StringContent("+967777123456 rejected") });
        using var http = new HttpClient(wire);
        var options = new TwilioOptions("AC" + new string('a', 32), new string('b', 32), "+15005550006");
        options.Validate();
        var sender = new TwilioOtpSender(http, options, new TestClock { Now = Now });
        await sender.SendAsync(Guid.NewGuid(), "+967777123456", "012345", Now.AddMinutes(5), default);
        var (request, body) = Assert.Single(wire.Sent);
        Assert.Equal($"https://api.twilio.com/2010-04-01/Accounts/{options.AccountSid}/Messages.json", request.RequestUri!.AbsoluteUri);
        Assert.Equal("Basic", request.Headers.Authorization!.Scheme);
        var form = body.Split('&').Select(p => p.Split('=')).ToDictionary(p => p[0], p => WebUtility.UrlDecode(p[1]));
        Assert.Equal(("+967777123456", "+15005550006"), (form["To"], form["From"]));
        Assert.Contains("012345", form["Body"]);
        status = HttpStatusCode.BadRequest;
        var fault = await Assert.ThrowsAsync<AppFault>(() =>
            sender.SendAsync(Guid.NewGuid(), "+967777123456", "999999", Now.AddMinutes(5), default));
        Assert.Equal(503, fault.Status);
        Assert.DoesNotContain("777123456", fault.ToString());
        Assert.Throws<InvalidOperationException>(() => (options with { Sender = "12345" }).Validate());
        Assert.Throws<InvalidOperationException>(() => (options with { AccountSid = "" }).Validate());
    }

    [PostgresFact]
    public async Task PushReachesOnlyLiveSignInsAndAcceptanceIsNeverDelivery()
    {
        var cs = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("NUQLA_TEST_POSTGRES"));
        Assert.EndsWith("_test", cs.Database ?? "", StringComparison.Ordinal);
        cs.Database = "nuqla_push_" + Guid.NewGuid().ToString("N") + "_test";
        var options = new DbContextOptionsBuilder<NuqlaDbContext>();
        NuqlaDbContext.Configure(options, cs.ConnectionString);
        await using var db = new NuqlaDbContext(options.Options);
        using var rsa = RSA.Create(2048);
        using var account = new FirebaseAccount(JsonSerializer.Serialize(new
        {
            project_id = "nuqla-test", client_email = "push@nuqla-test.invalid",
            token_uri = "https://oauth2.googleapis.com/token", private_key = rsa.ExportPkcs8PrivateKeyPem(),
        }));
        var fcm = HttpStatusCode.OK; var reply = "{}";
        var wire = new Wire((r, body) =>
        {
            if (r.RequestUri!.Host != "oauth2.googleapis.com") return new(fcm) { Content = new StringContent(reply, Encoding.UTF8, "application/json") };
            var jwt = WebUtility.UrlDecode(body.Split("assertion=")[1]).Split('.');
            Assert.True(rsa.VerifyData(Encoding.ASCII.GetBytes(jwt[0] + "." + jwt[1]),
                System.Buffers.Text.Base64Url.DecodeFromChars(jwt[2]), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1));
            return new(HttpStatusCode.OK) { Content = new StringContent("{\"access_token\":\"short-lived\",\"expires_in\":3600}", Encoding.UTF8, "application/json") };
        });
        using var http = new HttpClient(wire);
        var clock = new TestClock { Now = Now };
        var work = new EfUnitOfWork(db);
        try
        {
            await db.Database.GetService<IRelationalDatabaseCreator>().CreateAsync();
            await DatabaseMigrator.MigrateAsync(db);
            var captain = new UserAccount(Guid.NewGuid(), IdentityTestHost.Phone(), "captain", Now);
            var rider = new UserAccount(Guid.NewGuid(), IdentityTestHost.Phone(), "rider", Now);
            LoginSession Login(UserAccount a) => new(Guid.NewGuid(), a.Id, Guid.NewGuid(),
                Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32)), Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32)), Now);
            var current = Login(captain); var signedOut = Login(captain); var other = Login(rider);
            db.AddRange(captain, rider, current, signedOut, other);
            await db.SaveChangesAsync();
            AuthenticatedActor Actor(UserAccount a, LoginSession s) => new(a.Id, s.Id, a.Role, []);
            var devices = new PushDeviceService(db, work, clock);
            string phone = new('a', 40), oldPhone = new('b', 40);
            await devices.RegisterAsync(Actor(rider, other), new PushDeviceInput(phone, "android"), default);
            await devices.RegisterAsync(Actor(captain, current), new PushDeviceInput(phone, "android"), default);
            await devices.RegisterAsync(Actor(captain, signedOut), new PushDeviceInput(oldPhone, "ios"), default);
            await Assert.ThrowsAsync<AppFault>(() => devices.RegisterAsync(Actor(rider, current), new PushDeviceInput(phone, "android"), default));
            await Assert.ThrowsAsync<AppFault>(() => devices.RegisterAsync(Actor(rider, other), new PushDeviceInput("short", "android"), default));
            Assert.Equal(2, await db.Set<PushDevice>().CountAsync());
            signedOut.Revoke(Now);
            await db.SaveChangesAsync();

            async Task<Guid> Notice(UserAccount to, DateTimeOffset at, string kind = "account")
            {
                await using var tx = await work.BeginAsync("notice", default);
                var notice = new RecipientNotice(to.Id, "سبب خاص", "تفاصيل خاصة", kind, at);
                new SupportNoticeStore(db).Stage(notice, true);
                await tx.CommitAsync(default);
                db.ChangeTracker.Clear();
                return notice.Id;
            }
            async Task<PushConsumptionResult> Consume(Guid id)
            {
                db.ChangeTracker.Clear();
                return await new NoticePushConsumer(new NoticePushStore(db), new FirebasePushProvider(db, http, account, clock), work, clock).ConsumeAsync(id, default);
            }
            async Task<NoticeDeliveryStatus> Status(Guid id) => (await db.Set<RecipientNotice>().AsNoTracking().SingleAsync(n => n.Id == id)).DeliveryStatus;
            (HttpRequestMessage Request, string Body)[] Messages() => wire.Sent.Where(s => s.Request.RequestUri!.Host == "fcm.googleapis.com").ToArray();

            var first = await Notice(captain, Now);
            fcm = HttpStatusCode.ServiceUnavailable;
            Assert.Equal(PushConsumptionResult.Retry, await Consume(first));
            fcm = HttpStatusCode.OK;
            Assert.Equal(PushConsumptionResult.Processed, await Consume(first));
            Assert.Equal(PushConsumptionResult.AlreadyProcessed, await Consume(first));
            Assert.Equal(NoticeDeliveryStatus.Pending, await Status(first));
            Assert.Equal(2, Messages().Length);
            Assert.All(Messages(), m =>
            {
                Assert.Equal("https://fcm.googleapis.com/v1/projects/nuqla-test/messages:send", m.Request.RequestUri!.AbsoluteUri);
                Assert.Equal("Bearer short-lived", m.Request.Headers.Authorization!.ToString());
                var message = JsonDocument.Parse(m.Body).RootElement.GetProperty("message");
                Assert.Equal(phone, message.GetProperty("token").GetString());
                Assert.Equal(first.ToString(), message.GetProperty("android").GetProperty("collapse_key").GetString());
                Assert.DoesNotContain("خاص", message.GetProperty("notification").GetProperty("body").GetString());
            });
            // One signed token serves both attempts.
            Assert.Single(wire.Sent, s => s.Request.RequestUri!.Host == "oauth2.googleapis.com");

            var late = await Notice(captain, Now.AddDays(-2));
            Assert.Equal(PushConsumptionResult.Suppressed, await Consume(late));
            // The rider's former phone now belongs to the captain's sign-in.
            var riderNotice = await Notice(rider, Now);
            Assert.Equal(PushConsumptionResult.Processed, await Consume(riderNotice));
            Assert.Equal(NoticeDeliveryStatus.Failed, await Status(riderNotice));
            Assert.Equal(2, Messages().Length);

            // Trip events carry their own fixed text; a trip request is worthless after seconds.
            Assert.Equal(PushConsumptionResult.Suppressed, await Consume(await Notice(captain, Now.AddSeconds(-31), RecipientNotice.OfferKind)));
            Assert.Equal(PushConsumptionResult.Processed, await Consume(await Notice(captain, Now.AddSeconds(-5), RecipientNotice.OfferKind)));
            var offer = JsonDocument.Parse(Messages()[^1].Body).RootElement.GetProperty("message");
            Assert.Equal("سبب خاص", offer.GetProperty("notification").GetProperty("title").GetString());
            Assert.Equal("25s", offer.GetProperty("android").GetProperty("ttl").GetString());
            Assert.Equal(3, Messages().Length);

            // The inbox runs from the newest to the oldest across pages, without trip requests.
            var newest = await Notice(captain, Now.AddSeconds(1), RecipientNotice.TripKind);
            var inbox = new SupportRepository(db);
            var page = await inbox.ListNoticesAsync(captain.Id, null, 2, default);
            Assert.Equal([newest, first], page.Select(n => n.Id));
            Assert.Equal([late], (await inbox.ListNoticesAsync(captain.Id, first, 2, default)).Select(n => n.Id));
            Assert.Empty(await inbox.ListNoticesAsync(rider.Id, first, 2, default));

            fcm = HttpStatusCode.NotFound;
            reply = "{\"error\":{\"details\":[{\"errorCode\":\"UNREGISTERED\"}]}}";
            var removed = await Notice(captain, Now);
            Assert.Equal(PushConsumptionResult.Processed, await Consume(removed));
            Assert.Equal(NoticeDeliveryStatus.Failed, await Status(removed));
            Assert.Equal(oldPhone, (await db.Set<PushDevice>().AsNoTracking().SingleAsync()).Token);
            Assert.Throws<InvalidOperationException>(() => new FirebaseAccount("{}"));
        }
        finally
        {
            NpgsqlConnection.ClearAllPools();
            await db.Database.EnsureDeletedAsync();
        }
    }
}
