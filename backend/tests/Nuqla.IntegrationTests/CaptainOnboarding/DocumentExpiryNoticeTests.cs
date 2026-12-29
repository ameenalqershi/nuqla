using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;
using Nuqla.Domain.CaptainOnboarding;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Support;
using Nuqla.Infrastructure.CaptainOnboarding;
using Nuqla.Infrastructure.Persistence;

namespace Nuqla.IntegrationTests.CaptainOnboarding;

/// <summary>A captain hears once that a document ends within a week, and once that it has ended.</summary>
public sealed class DocumentExpiryNoticeTests
{
    [PostgresFact]
    public async Task ACaptainHearsOnceBeforeADocumentEndsAndOnceWhenItHas()
    {
        var cs = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("NUQLA_TEST_POSTGRES"));
        Assert.EndsWith("_test", cs.Database ?? "", StringComparison.Ordinal);
        cs.Database = "nuqla_expiry_" + Guid.NewGuid().ToString("N") + "_test";
        var options = new DbContextOptionsBuilder<NuqlaDbContext>();
        NuqlaDbContext.Configure(options, cs.ConnectionString);
        NuqlaDbContext Context() => new(options.Options);
        var start = new DateTimeOffset(2026, 12, 1, 6, 0, 0, TimeSpan.Zero);
        var clock = new TestClock { Now = start };
        UserAccount Captain() => new(Guid.NewGuid(), IdentityTestHost.Phone(), "captain", start);
        // Ends in ten days; ends in ten days but a new copy waits; ends much later; suspended.
        UserAccount soon = Captain(), renewed = Captain(), later = Captain(), suspended = Captain();
        suspended.Suspend();
        var reviewer = new UserAccount(Guid.NewGuid(), "admin:expiry", "control", start);
        DocumentReview Paper(UserAccount captain, int days, bool approve = true, int sentAfterMinutes = 0)
        {
            var paper = new DocumentReview(Guid.NewGuid(), captain.Id, null, null, "driving_license", Guid.NewGuid(),
                start.AddMinutes(sentAfterMinutes), start.AddDays(days));
            if (approve) paper.Decide(1, true, reviewer.Id, Guid.NewGuid(), start.AddMinutes(sentAfterMinutes + 1));
            return paper;
        }

        async Task<int> Tell()
        {
            await using var db = Context();
            return await new DocumentExpiryNotices(db, clock).TellAsync(default);
        }

        try
        {
            await using (var db = Context())
            {
                await db.Database.GetService<IRelationalDatabaseCreator>().CreateAsync();
                await DatabaseMigrator.MigrateAsync(db);
                db.AddRange(soon, renewed, later, suspended, reviewer);
                await db.SaveChangesAsync();
                db.AddRange(new[] { soon, renewed, later, suspended }.Select(c => new CaptainReviewRevision(c.Id)));
                await db.SaveChangesAsync();
                db.AddRange(Paper(soon, 10), Paper(renewed, 10), Paper(renewed, 90, approve: false, sentAfterMinutes: 5),
                    Paper(later, 90), Paper(suspended, 10));
                await db.SaveChangesAsync();
            }

            clock.Now = start.AddDays(2);
            Assert.Equal(0, await Tell());
            clock.Now = start.AddDays(4);
            Assert.Equal(1, await Tell());
            Assert.Equal(0, await Tell());
            clock.Now = start.AddDays(9);
            Assert.Equal(0, await Tell());
            clock.Now = start.AddDays(10).AddMinutes(1);
            // Two servers at the same moment still tell the captain once.
            Assert.Equal(1, (await Task.WhenAll(Tell(), Tell())).Sum());
            clock.Now = start.AddDays(12);
            Assert.Equal(0, await Tell());

            await using var read = Context();
            var notices = await read.Set<RecipientNotice>().AsNoTracking().OrderBy(n => n.CreatedAt).ToListAsync();
            Assert.Equal([DocumentExpiryNotices.Soon, DocumentExpiryNotices.Ended], notices.Select(n => n.Kind));
            Assert.All(notices, n =>
            {
                Assert.Equal(soon.Id, n.RecipientId);
                Assert.Equal(("captain", (Guid?)soon.Id), (n.ResourceKind, n.ResourceId));
            });
        }
        finally
        {
            NpgsqlConnection.ClearAllPools();
            await using var db = Context();
            await db.Database.EnsureDeletedAsync();
        }
    }
}
