using Nuqla.Infrastructure.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Application.Support;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Payments;
using Nuqla.Domain.Support;
using Nuqla.Infrastructure.Persistence;
using Nuqla.Infrastructure.Profiles;
using Nuqla.Infrastructure.Payments;
using Nuqla.IntegrationTests.Coverage;
using RefundRequest = Nuqla.Contracts.V1.RefundRequest;

namespace Nuqla.IntegrationTests.Regression.Round12;

public sealed class AccountErasureTests
{
    private sealed class FakeStorage(HashSet<Guid> unavailable) : IPrivateAttachmentStorage
    {
        public Task<UploadTicket> SignPutAsync(SupportAttachment attachment, CancellationToken ct) => throw new NotSupportedException();
        public Task<AttachmentAccess> SignReadAsync(Guid id, string objectVersion, DateTimeOffset expiresAt, CancellationToken ct) => throw new NotSupportedException();
        public Task<AttachmentVerificationEvidence> InspectAndScanAsync(Guid id, CancellationToken ct) => throw new NotSupportedException();
        public Task DeleteAsync(Guid id, string? objectVersion, CancellationToken ct) =>
            unavailable.Contains(id) ? Task.FromException(new AttachmentStorageUnavailableException()) : Task.CompletedTask;
    }

    private static async Task Backlog(A3World w, int blocked)
    {
        var unavailable = new HashSet<Guid>();
        var due = w.Clock.Now.AddDays(-31);
        var healthy = new UserAccount(Guid.NewGuid(), "+967790001000", "rider", due.AddDays(-1));
        healthy.RequestDeletion();
        await using (var db = w.Db())
        {
            for (var i = 0; i < blocked; i++)
            {
                var person = new UserAccount(Guid.NewGuid(), "+9677" + (91001000 + i).ToString(), "rider", due.AddDays(-2));
                person.RequestDeletion();
                var file = new SupportAttachment(person.Id, "test.png", "image/png", 100, new string('a', 64), due.AddDays(-1));
                unavailable.Add(file.Id);
                db.AddRange(person, file, new AccountDeletion(Guid.NewGuid(), person.Id, "privacy", null, due.AddMinutes(-1)));
            }
            db.AddRange(healthy, new AccountDeletion(Guid.NewGuid(), healthy.Id, "privacy", "test", due));
            await db.SaveChangesAsync();
        }
        for (var pass = 0; pass < 2; pass++)
        {
            await using var db = w.Db();
            var work = new EfUnitOfWork(db);
            // Worker only; no OTP or idempotency calls on this path.
            var worker = new AccountPrivacyService(db, null!, work, null!, null!, w.Clock, storage: new FakeStorage(unavailable));
            await worker.EraseDueAsync(default);
        }
        await using var verify = w.Db();
        var good = await verify.Set<AccountDeletion>().SingleAsync(d => d.ActorId == healthy.Id);
        Assert.NotNull(good.ErasedAt);
        Assert.Null(good.Notes);
        Assert.StartsWith(UserAccount.ErasedPhone, (await verify.Set<UserAccount>().SingleAsync(a => a.Id == healthy.Id)).Phone);
        Assert.Equal(blocked, await verify.Set<AccountDeletion>().CountAsync(d => d.ErasedAt == null));
    }

    [PostgresFact] public Task FortyNineDeferredFilesCannotBlockHealthyErasure() => A3World.Run(w => Backlog(w, 49));
    [PostgresFact] public Task FiftyDeferredFilesCannotStarveHealthyErasure() => A3World.Run(w => Backlog(w, 50));

    private static async Task<AppFault?> RequestDeletion(A3World w, UserAccount user)
    {
        await using var scope = w.App.Services.CreateAsyncScope();
        // The money host has no code key of its own; the round's workflow passed one in the environment.
        var secrets = new SecretService(new ConfigurationBuilder().AddInMemoryCollection([new("Identity:OtpHashKey", new string('k', 32))]).Build(),
            scope.ServiceProvider.GetRequiredService<Microsoft.AspNetCore.DataProtection.IDataProtectionProvider>());
        var sms = new TestSmsSender();
        await using var db = w.Db();
        var work = new EfUnitOfWork(db);
        var svc = new AccountPrivacyService(db, new IdempotentCommand(db, work, w.Clock), work, secrets, sms, w.Clock);
        var session = await db.Set<LoginSession>().AsNoTracking().SingleAsync(s => s.ActorId == user.Id && s.RevokedAt == null);
        var actor = new AuthenticatedActor(user.Id, session.Id, "rider", []);
        try
        {
            var challenge = await svc.ChallengeDeletionAsync(actor, A3World.NewKey(), default);
            await svc.DeleteAsync(actor, new AccountDeletionRequest(challenge.ChallengeId, sms.Codes[challenge.ChallengeId], "privacy"), A3World.NewKey(), default);
            return null;
        }
        catch (AppFault e) { return e; }
    }

    // A pending top-up is not yet a wallet balance; deletion must not leave
    // money arriving after a user has been signed out for account erasure.
    [PostgresFact]
    public Task RiderWithPendingTopUpCannotEnterDeletion() => A3World.Run(async w =>
    {
        var quote = await w.Post<TopUpQuote>(w.Friend, "wallet/top-up-quotes", new TopUpQuoteRequest(new(100000, "YER"), await w.Provider()));
        var top = await w.Post<PaymentIntent>(w.Friend, "wallet/top-ups", new TopUpRequest(quote.Id));
        Assert.Equal("pending", top.Status);
        Assert.Equal(0, await w.Balance(w.Friend));
        var result = await RequestDeletion(w, w.Friend);
        Assert.NotNull(result);
        Assert.Equal(409, result.Status);
        await using var verify = w.Db();
        Assert.Equal("active", (await verify.Set<UserAccount>().SingleAsync(a => a.Id == w.Friend.Id)).Status);
        Assert.False(await verify.Set<AccountDeletion>().AnyAsync(d => d.ActorId == w.Friend.Id));
        await w.Balanced();
    });

    [PostgresFact]
    public Task RiderWithPendingRefundCannotEnterDeletion() => A3World.Run(async w =>
    {
        await w.Fund(1000);
        var fare = await w.Post<PaymentIntent>(w.Rider, "payments",
            new PaymentRequest(w.Trips[0], PaymentSettlement.WalletProvider, new(100000, "YER")));
        Assert.Equal("succeeded", fare.Status);
        Assert.Equal(0, await w.Balance(w.Rider));
        var refund = await w.Post<Refund>(w.First, "refunds", new RefundRequest(fare.Id, new(10000, "YER"), "wrong_amount", "original"));
        Assert.Equal("pending", refund.Status);
        var result = await RequestDeletion(w, w.Rider);
        Assert.NotNull(result);
        Assert.Equal(409, result.Status);
        await using var verify = w.Db();
        Assert.Equal("active", (await verify.Set<UserAccount>().SingleAsync(a => a.Id == w.Rider.Id)).Status);
        await w.Balanced();
    });

    [PostgresFact]
    public Task RiderWithoutOpenMoneyOrTripsCanRequestDeletion() => A3World.Run(async w =>
    {
        Assert.Equal(0, await w.Balance(w.Friend));
        Assert.Null(await RequestDeletion(w, w.Friend));
        await using var verify = w.Db();
        Assert.Equal("pendingDeletion", (await verify.Set<UserAccount>().SingleAsync(a => a.Id == w.Friend.Id)).Status);
        Assert.True(await verify.Set<AccountDeletion>().AnyAsync(d => d.ActorId == w.Friend.Id));
    });
}
