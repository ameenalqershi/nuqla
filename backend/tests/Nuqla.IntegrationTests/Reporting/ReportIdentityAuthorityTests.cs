using Microsoft.EntityFrameworkCore;
using Npgsql;
using Nuqla.Application.Identity;
using Nuqla.Application.Reporting;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Reporting;
using Nuqla.Infrastructure.Persistence.Configurations;
using Nuqla.Infrastructure.Reporting;

namespace Nuqla.IntegrationTests.Reporting;

public sealed class ReportIdentityAuthorityTests
{
    private static readonly DateTimeOffset Now = new(2026,12,13,5,0,0,TimeSpan.Zero);
    private static readonly ReportSelection Selection = new("trips",Now.AddDays(-1),Now);
    private static readonly string Schema = "report_identity_" + Guid.NewGuid().ToString("N");

    [Fact]
    public async Task Exact_operation_permission_and_current_identity_are_required_before_resource_policy()
    {
        var actor = new AuthenticatedActor(Guid.NewGuid(),Guid.NewGuid(),"control",["adm-01.queryReport","adm-01.getExport"]);
        var sessions = new Sessions { Current = actor with { Permissions = ["adm-01.queryReport"] } };
        var data = new DataScope();
        var scope = new ReportSessionScope(sessions,data);
        Assert.False(await scope.AllowsAsync(actor,"getExport",Selection,default));
        Assert.Equal(0,data.Calls);
        Assert.True(await scope.AllowsAsync(actor,"queryReport",Selection,default));
        Assert.Equal("queryReport",data.Operation);
        Assert.Equal(sessions.Current,data.Actor);
        data.Allowed = false;
        Assert.False(await scope.AllowsAsync(actor,"queryReport",Selection,default));
        sessions.Current = actor with { SessionId = Guid.NewGuid() };
        Assert.False(await scope.AllowsAsync(actor,"queryReport",Selection,default));
        sessions.Current = null;
        Assert.False(await scope.AllowsAsync(actor,"queryReport",Selection,default));
        Assert.Equal(2,data.Calls);
    }

    [PostgresFact]
    public async Task Fresh_database_identity_rejects_revoked_expired_suspended_and_wrong_owner_sessions()
    {
        var connection = Environment.GetEnvironmentVariable("NUQLA_TEST_POSTGRES");
        Assert.False(string.IsNullOrWhiteSpace(connection));
        var builder = new NpgsqlConnectionStringBuilder(connection);
        Assert.EndsWith("_test",builder.Database ?? "",StringComparison.Ordinal);
        var options = new DbContextOptionsBuilder<IdentityContext>().UseNpgsql(builder.ConnectionString).Options;
        await using var db = new IdentityContext(options);
        try
        {
            await using (var sql = new NpgsqlConnection(builder.ConnectionString))
            {
                await sql.OpenAsync();
                await using var create = new NpgsqlCommand(db.Database.GenerateCreateScript(),sql);
                await create.ExecuteNonQueryAsync();
            }
            var owner = new UserAccount(Guid.NewGuid(),"+967700000001","control",Now.AddHours(-1));
            owner.SetPermissions(["adm-01.queryReport","adm-01.createExport"]);
            var rider = new UserAccount(Guid.NewGuid(),"+967700000002","rider",Now.AddHours(-1));
            var session = NewSession(owner.Id,Now);
            var riderSession = NewSession(rider.Id,Now);
            db.AddRange(owner,rider,session,riderSession);
            await db.SaveChangesAsync();
            await using var read = new IdentityContext(options);
            var clock = new Clock();
            var authority = new ReportIdentityAuthority(read,clock);
            var actor = Assert.IsType<AuthenticatedActor>(await authority.ReadCurrentAsync(owner.Id,session.Id,default));
            Assert.Equal(owner.Id,actor.Id);
            Assert.Equal(session.Id,(await authority.ResolveAsync(owner.Id,default))?.SessionId);
            Assert.Null(await authority.ReadCurrentAsync(owner.Id,riderSession.Id,default));
            Assert.Null(await authority.ResolveAsync(rider.Id,default));
            var data = new DataScope();
            var scope = new ReportSessionScope(authority,data);
            Assert.True(await scope.AllowsAsync(actor,"queryReport",Selection,default));
            owner.SetPermissions(["adm-01.createExport"]);
            await db.SaveChangesAsync();
            Assert.False(await scope.AllowsAsync(actor,"queryReport",Selection,default));
            Assert.Equal(1,data.Calls);
            clock.Value = Now.AddMinutes(15);
            Assert.Null(await authority.ReadCurrentAsync(owner.Id,session.Id,default));
            clock.Value = Now;
            session.Revoke(Now);
            await db.SaveChangesAsync();
            Assert.Null(await authority.ResolveAsync(owner.Id,default));
            var newer = NewSession(owner.Id,Now);
            db.Add(newer);
            await db.SaveChangesAsync();
            Assert.Equal(newer.Id,(await authority.ResolveAsync(owner.Id,default))?.SessionId);
            owner.Suspend();
            await db.SaveChangesAsync();
            Assert.Null(await authority.ResolveAsync(owner.Id,default));
        }
        finally
        {
            await using var sql = new NpgsqlConnection(builder.ConnectionString);
            await sql.OpenAsync();
            using var identifiers = new NpgsqlCommandBuilder();
            await using var drop = new NpgsqlCommand("DROP SCHEMA IF EXISTS "+identifiers.QuoteIdentifier(Schema)+" CASCADE",sql);
            await drop.ExecuteNonQueryAsync();
        }
    }

    private static LoginSession NewSession(Guid owner,DateTimeOffset now) =>
        new(Guid.NewGuid(),owner,Guid.NewGuid(),Guid.NewGuid().ToString("N"),Guid.NewGuid().ToString("N"),now);
    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Value {get;set;}=Now;
        public override DateTimeOffset GetUtcNow()=>Value;
    }
    private sealed class Sessions : IReportSessionAuthority
    {
        public AuthenticatedActor? Current {get;set;}
        public Task<AuthenticatedActor?> ReadCurrentAsync(Guid actorId,Guid sessionId,CancellationToken ct)=>Task.FromResult(Current);
    }
    private sealed class DataScope : IReportDataScope
    {
        public bool Allowed {get;set;}=true;
        public int Calls {get;private set;}
        public string? Operation {get;private set;}
        public AuthenticatedActor? Actor {get;private set;}
        public Task<bool> AllowsAsync(AuthenticatedActor current,string operation,ReportSelection selection,CancellationToken ct)
        {Calls++;Actor=current;Operation=operation;return Task.FromResult(Allowed);}
    }
    private sealed class IdentityContext(DbContextOptions<IdentityContext> options):DbContext(options)
    {
        protected override void OnModelCreating(ModelBuilder model)
        {
            model.ApplyConfiguration(new UserAccountConfiguration());
            model.ApplyConfiguration(new LoginSessionConfiguration());
            model.Entity<UserAccount>().ToTable("accounts",Schema);
            model.Entity<LoginSession>().ToTable("sessions",Schema);
        }
    }
}
