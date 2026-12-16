using Microsoft.EntityFrameworkCore;
using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Domain.Authorization;
using Nuqla.Domain.Identity;
using Nuqla.Infrastructure.Authorization;
using Nuqla.Infrastructure.Persistence.Configurations;
using Npgsql;

namespace Nuqla.IntegrationTests.Authorization;

public sealed class ResourceAuthorizationTests
{
    private sealed class ScopedDb(DbContextOptions<ScopedDb> options) : DbContext(options)
    {
        protected override void OnModelCreating(ModelBuilder model)
        {
            model.ApplyConfiguration(new UserAccountConfiguration());
            model.ApplyConfiguration(new LoginSessionConfiguration());
            ResourceAuthorizationConfiguration.Apply(model);
        }
    }

    private static ScopedDb Open(string cs) => new(new DbContextOptionsBuilder<ScopedDb>().UseNpgsql(cs).Options);

    [Fact]
    public void Opt_in_model_has_exact_composite_key_and_revocation_constraints()
    {
        using var db = Open("Host=localhost;Database=nuqla_test;Username=test");
        var type = db.Model.FindEntityType(typeof(ResourceGrant))!;
        Assert.Equal(new[] { "ActorId", "Permission", "ResourceKind", "ResourceId" },
            type.FindPrimaryKey()!.Properties.Select(x => x.Name));
        Assert.True(type.FindProperty("Version")!.IsConcurrencyToken);
        Assert.Contains("ck_resource_grant_state", db.Database.GenerateCreateScript());
    }

    [PostgresFact]
    public async Task Persisted_scope_is_exact_live_and_revocation_waits_for_caller_transaction()
    {
        var source = Environment.GetEnvironmentVariable("NUQLA_TEST_POSTGRES");
        Assert.False(string.IsNullOrWhiteSpace(source));
        var cs = new NpgsqlConnectionStringBuilder(source);
        Assert.EndsWith("_test", cs.Database ?? "", StringComparison.Ordinal);
        cs.Database = "nuqla_id02_" + Guid.NewGuid().ToString("N") + "_test";
        var connection = cs.ConnectionString;
        var now = DateTimeOffset.UtcNow;
        var actorId = Guid.NewGuid(); var issuer = Guid.NewGuid(); var resource = Guid.NewGuid();
        var sessionId = Guid.NewGuid(); var futureSessionId = Guid.NewGuid(); const string permission = "cap-01.reviewCaptain";
        var actor = new AuthenticatedActor(actorId, sessionId, "control", [permission]);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        var ct = timeout.Token;
        await using var setup = Open(connection);
        try
        {
            await setup.Database.EnsureCreatedAsync(ct);
            var account = new UserAccount(actorId, "+967700000001", "control", now);
            account.SetPermissions([permission]);
            setup.Add(account);
            setup.Add(new LoginSession(sessionId, actorId, Guid.NewGuid(), "access", "refresh", now));
            setup.Add(new LoginSession(futureSessionId, actorId, Guid.NewGuid(), "future-access", "future-refresh", now.AddHours(1)));
            setup.Add(new ResourceGrant(actorId, permission, "captain", resource, issuer, now));
            await setup.SaveChangesAsync(ct);

            await using (var outside = Open(connection))
                await Assert.ThrowsAsync<InvalidOperationException>(() =>
                    new PostgresResourceAuthorization(outside, TimeProvider.System).RequireAsync(actor, permission, "captain", resource, ct));

            async Task Denied(AuthenticatedActor caller, string p, string kind, Guid id)
            {
                await using var db = Open(connection);
                await using var tx = await db.Database.BeginTransactionAsync(ct);
                var error = await Assert.ThrowsAsync<AppFault>(() =>
                    new PostgresResourceAuthorization(db, TimeProvider.System).RequireAsync(caller, p, kind, id, ct));
                Assert.Equal(403, error.Status);
            }

            await Denied(actor, permission, "captain", Guid.NewGuid());
            await Denied(actor, "cap-01.reviewDocument", "captain", resource);
            await Denied(actor, permission, "vehicle", resource);
            await Denied(actor with { SessionId = Guid.NewGuid() }, permission, "captain", resource);
            await Denied(actor with { Role = "captain" }, permission, "captain", resource);
            await Denied(actor with { SessionId = futureSessionId }, permission, "captain", resource);

            // Persisted permission is authoritative even when the caller carries stale claims.
            await using (var changed = Open(connection))
            {
                var stored = await changed.Set<UserAccount>().SingleAsync(ct);
                stored.SetPermissions([]);
                await changed.SaveChangesAsync(ct);
            }
            await Denied(actor, permission, "captain", resource);
            await using (var restored = Open(connection))
            {
                var stored = await restored.Set<UserAccount>().SingleAsync(ct);
                stored.SetPermissions([permission]);
                await restored.SaveChangesAsync(ct);
            }

            await using var reader = Open(connection);
            await using var readTx = await reader.Database.BeginTransactionAsync(ct);
            var auth = new PostgresResourceAuthorization(reader, TimeProvider.System);
            Assert.Equal(1L, await auth.RequireAsync(actor, permission, "captain", resource, ct));
            await using var writer = Open(connection);
            var row = await writer.Set<ResourceGrant>().SingleAsync(ct);
            row.Revoke(issuer, 1, DateTimeOffset.UtcNow);
            var revoke = writer.SaveChangesAsync(ct);
            // Observe the independent writer waiting in PostgreSQL, not just a timer.
            await using var observer = new NpgsqlConnection(connection);
            await observer.OpenAsync(ct);
            var waiting = false;
            for (var i = 0; i < 100 && !waiting; i++)
            {
                await using var query = new NpgsqlCommand("""
                    SELECT EXISTS (SELECT 1 FROM pg_stat_activity
                      WHERE datname = current_database() AND wait_event_type = 'Lock'
                      AND query ILIKE '%UPDATE%resource_grants%')
                    """, observer);
                waiting = (bool)(await query.ExecuteScalarAsync(ct))!;
                if (!waiting) await Task.Delay(50, ct);
            }
            await readTx.RollbackAsync(ct);
            await revoke;
            Assert.True(waiting, "Revocation must wait on the caller's row lock.");
            await Denied(actor, permission, "captain", resource);
        }
        finally
        {
            await setup.Database.EnsureDeletedAsync(CancellationToken.None);
        }
    }
}
