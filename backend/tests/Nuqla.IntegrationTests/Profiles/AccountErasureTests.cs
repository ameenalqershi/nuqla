using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Application.Support;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Support;
using Nuqla.Infrastructure.Identity;
using Nuqla.Infrastructure.Payments;
using Nuqla.Infrastructure.Persistence;
using Nuqla.Infrastructure.Profiles;
using Nuqla.IntegrationTests.Coverage;

namespace Nuqla.IntegrationTests.Profiles;

public sealed class AccountErasureTests
{
    private sealed class Files(Dictionary<Guid, Exception> broken) : IPrivateAttachmentStorage
    {
        public Task<UploadTicket> SignPutAsync(SupportAttachment attachment, CancellationToken ct) => throw new NotSupportedException();
        public Task<AttachmentAccess> SignReadAsync(Guid id, string objectVersion, DateTimeOffset expiresAt, CancellationToken ct) => throw new NotSupportedException();
        public Task<AttachmentVerificationEvidence> InspectAndScanAsync(Guid id, CancellationToken ct) => throw new NotSupportedException();
        public Task DeleteAsync(Guid id, string? objectVersion, CancellationToken ct) => broken.TryGetValue(id, out var e) ? Task.FromException(e) : Task.CompletedTask;
    }

    [PostgresFact]
    public Task AccountsThatCannotBeErasedYetNeverHideTheOthers() => A3World.Run(async w =>
    {
        const int waiting = 60;
        var asked = w.Clock.Now.AddDays(-31);
        var broken = new Dictionary<Guid, Exception>();
        UserAccount Leaving(int i, DateTimeOffset at)
        {
            var account = new UserAccount(Guid.NewGuid(), $"+96779{i:0000000}", "rider", at.AddDays(-1));
            account.RequestDeletion();
            return account;
        }
        var last = Leaving(waiting, asked);
        await using (var db = w.Db())
        {
            for (var i = 0; i < waiting; i++)
            {
                var account = Leaving(i, asked.AddHours(-1));
                var file = new SupportAttachment(account.Id, "photo.png", "image/png", 100, new string('a', 64), asked.AddHours(-1));
                // The first is broken in a way nobody foresaw; storage does not answer for the rest.
                broken[file.Id] = i == 0 ? new InvalidOperationException("broken record") : new AttachmentStorageUnavailableException();
                db.AddRange(account, file, new AccountDeletion(Guid.NewGuid(), account.Id, null, null, asked.AddHours(-1).AddSeconds(i)));
            }
            db.AddRange(last, new AccountDeletion(Guid.NewGuid(), last.Id, null, null, asked));
            await db.SaveChangesAsync();
        }
        async Task<int> Erase()
        {
            await using var db = w.Db();
            return await new AccountPrivacyService(db, null!, new EfUnitOfWork(db), null!, null!, w.Clock, storage: new Files(broken)).EraseDueAsync(default);
        }
        Assert.Equal(1, await Erase());
        await using (var db = w.Db())
        {
            Assert.NotNull((await db.Set<AccountDeletion>().SingleAsync(d => d.ActorId == last.Id)).ErasedAt);
            Assert.Equal(waiting, await db.Set<AccountDeletion>().CountAsync(d => d.ErasedAt == null));
        }
        broken.Clear();
        Assert.Equal(waiting, await Erase());
        Assert.Equal(0, await Erase());
    });

    [PostgresFact]
    public Task NobodyLeavesWhileMoneyIsOnItsWayToThem() => A3World.Run(async w =>
    {
        async Task<AppFault?> Leave(UserAccount who)
        {
            await using var db = w.Db();
            var work = new EfUnitOfWork(db); var sms = new TestSmsSender();
            var secrets = new SecretService(new ConfigurationBuilder().AddInMemoryCollection([new("Identity:OtpHashKey", new string('k', 32))]).Build(), new EphemeralDataProtectionProvider());
            var service = new AccountPrivacyService(db, new IdempotentCommand(db, work, w.Clock), work, secrets, sms, w.Clock);
            var actor = new AuthenticatedActor(who.Id, (await db.Set<LoginSession>().AsNoTracking().SingleAsync(s => s.ActorId == who.Id)).Id, who.Role, []);
            try
            {
                var code = await service.ChallengeDeletionAsync(actor, A3World.NewKey(), default);
                await service.DeleteAsync(actor, new(code.ChallengeId, sms.Codes[code.ChallengeId], "privacy"), A3World.NewKey(), default);
                return null;
            }
            catch (AppFault fault) { return fault; }
        }
        async Task Stays(UserAccount who, string word)
        {
            var fault = await Leave(who);
            Assert.Equal((409, "state_conflict"), (fault?.Status, fault?.Code));
            Assert.Contains(word, fault!.Message);
            await using var db = w.Db();
            Assert.Equal("active", (await db.Set<UserAccount>().SingleAsync(a => a.Id == who.Id)).Status);
        }

        var provider = await w.Provider();
        // A refund that nobody decided yet: the wallet is empty, and money is still owed.
        await w.Fund(1000);
        var fare = await w.Post<PaymentIntent>(w.Rider, "payments", new PaymentRequest(w.Trips[0], PaymentSettlement.WalletProvider, new(100_000, "YER")));
        Assert.Equal(0, await w.Balance(w.Rider));
        var refund = await w.Post<Refund>(w.First, "refunds", new RefundRequest(fare.Id, new(10_000, "YER"), "wrong_amount", "original"));
        await Stays(w.Rider, "استرداد");
        await w.Post<Refund>(w.Second, $"refunds/{refund.Id}/decision", new Decision("reject", "not_justified"), refund.Version);
        Assert.Null(await Leave(w.Rider));

        // A top-up that the provider has not answered.
        var quote = await w.Post<TopUpQuote>(w.Friend, "wallet/top-up-quotes", new TopUpQuoteRequest(new(100_000, "YER"), provider));
        await w.Post<PaymentIntent>(w.Friend, "wallet/top-ups", new TopUpRequest(quote.Id));
        await Stays(w.Friend, "شحن");
        w.Clock.Now = w.Clock.Now.AddMinutes(2);
        await w.Work();
        Assert.Equal(1000, await w.Balance(w.Friend));
        await Stays(w.Friend, "رصيد");
        await w.Balanced();
    });
}
