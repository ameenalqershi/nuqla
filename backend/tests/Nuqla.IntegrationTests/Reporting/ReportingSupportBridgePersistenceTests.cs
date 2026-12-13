using Microsoft.EntityFrameworkCore;
using Npgsql;
using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Application.Reporting;
using Nuqla.Application.Support;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Reporting;
using Nuqla.Domain.Support;
using Nuqla.Infrastructure.Persistence;
using Nuqla.Infrastructure.Persistence.Configurations;
using Nuqla.Infrastructure.Reporting;
using Nuqla.Infrastructure.Support;

namespace Nuqla.IntegrationTests.Reporting;

public sealed class ReportingSupportBridgePersistenceTests
{
    private static readonly DateTimeOffset Now = new(2026,12,13,6,0,0,TimeSpan.Zero);
    private static readonly string Schema = "adm_support_bridge_" + Guid.NewGuid().ToString("N");

    [PostgresFact]
    public async Task Actual_support_reader_and_report_session_scope_reject_changed_ticket_evidence_and_revocation()
    {
        var connection = Environment.GetEnvironmentVariable("NUQLA_TEST_POSTGRES");
        Assert.False(string.IsNullOrWhiteSpace(connection));
        var builder = new NpgsqlConnectionStringBuilder(connection);
        Assert.EndsWith("_test", builder.Database ?? "", StringComparison.Ordinal);
        var options = new DbContextOptionsBuilder<BridgeContext>().UseNpgsql(builder.ConnectionString).Options;
        var owner = new UserAccount(Guid.NewGuid(),"+967700000001","control",Now.AddMinutes(-5));
        owner.SetPermissions(["adm-01.getRiderReport"]);
        var session = new LoginSession(Guid.NewGuid(),owner.Id,Guid.NewGuid(),
            Guid.NewGuid().ToString("N"),Guid.NewGuid().ToString("N"),Now.AddMinutes(-1));
        var rider = Guid.NewGuid();
        var ticket = new SupportTicket(rider,TicketRequesterRole.Rider,"Complaint","trip","Details",Now.AddMinutes(-5));
        var excluded = new SupportTicket(Guid.NewGuid(),TicketRequesterRole.Rider,"Outside scope","trip","Details",Now.AddMinutes(-5));
        var selection = new ReportSelection("riders",Now.AddDays(-1),Now,cityId:Guid.NewGuid());
        await using var setup = new BridgeContext(options);
        try
        {
            await using (var sql = new NpgsqlConnection(builder.ConnectionString))
            {
                await sql.OpenAsync();
                await using var create = new NpgsqlCommand(setup.Database.GenerateCreateScript(),sql);
                await create.ExecuteNonQueryAsync();
            }
            setup.AddRange(owner,session,ticket,excluded);
            await setup.SaveChangesAsync();
            await using var db = new BridgeContext(options);
            var clock = new Clock();
            var identity = new ReportIdentityAuthority(db,clock);
            var actor = Assert.IsType<AuthenticatedActor>(await identity.ReadCurrentAsync(owner.Id,session.Id,default));
            // Explicit controlled authorities, not a production classifier or ID-02 policy.
            var policy = new ResourceScope(actor,selection);
            var ticketScope = new TicketScope(actor,selection,ticket.Id);
            var reader = new ReportingComplaintReader(new SupportReportingReader(db,ticketScope,clock),
                new ReportSessionScope(identity,policy),clock);
            var read = await reader.ReadAsync(actor,selection,default);
            Assert.Equal(1,read.Count);
            var fence = Fence(actor,selection,read);
            await reader.RequireCurrentAsync(actor,read,fence,default);
            // Same count and selected ticket, but a changed durable ticket version.
            ticket.AddMessage(rider,false,"Changed",Now,1);
            await setup.SaveChangesAsync();
            Assert.Equal(503,(await Assert.ThrowsAsync<AppFault>(()=>reader.RequireCurrentAsync(actor,read,fence,default))).Status);
            var refreshed = await reader.ReadAsync(actor,selection,default);
            Assert.Equal(1,refreshed.Count);
            Assert.NotEqual(read.Evidence,refreshed.Evidence);
            await reader.RequireCurrentAsync(actor,refreshed,Fence(actor,selection,refreshed),default);
            // Identical count with a different authorized ticket cohort is not valid evidence.
            ticketScope.TicketId = excluded.Id;
            Assert.Equal(503,(await Assert.ThrowsAsync<AppFault>(()=>reader.RequireCurrentAsync(actor,refreshed,Fence(actor,selection,refreshed),default))).Status);
            ticketScope.TicketId = ticket.Id;
            ticketScope.Complete = false;
            Assert.Equal(503,(await Assert.ThrowsAsync<AppFault>(()=>reader.ReadAsync(actor,selection,default))).Status);
            ticketScope.Complete = true;
            policy.Allowed = false;
            Assert.Equal(403,(await Assert.ThrowsAsync<AppFault>(()=>reader.ReadAsync(actor,selection,default))).Status);
            policy.Allowed = true;
            session.Revoke(Now);
            await setup.SaveChangesAsync();
            Assert.Equal(403,(await Assert.ThrowsAsync<AppFault>(()=>reader.RequireCurrentAsync(actor,refreshed,Fence(actor,selection,refreshed),default))).Status);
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

    private static OperationalReportFence Fence(AuthenticatedActor actor,ReportSelection selection,ReportingComplaintRead read) =>
        new("getRiderReport",actor.Id,actor.SessionId,selection,[new("identity","test-identity"),new("trips","test-trips"),read.Evidence]);

    private sealed class Clock:TimeProvider { public override DateTimeOffset GetUtcNow()=>Now; }
    private sealed class ResourceScope(AuthenticatedActor expected,ReportSelection selection):IReportDataScope
    {
        public bool Allowed=true;
        public Task<bool> AllowsAsync(AuthenticatedActor current,string operation,ReportSelection candidate,CancellationToken ct)=>
            Task.FromResult(Allowed && current.Id==expected.Id && current.SessionId==expected.SessionId &&
                operation=="getRiderReport" && candidate==selection);
    }
    private sealed class TicketScope(AuthenticatedActor expected,ReportSelection selection,Guid ticketId):ISupportReportingScope
    {
        public Guid TicketId=ticketId;
        public bool Complete=true;
        public Task<SupportReportTicketScope?> ResolveAsync(AuthenticatedActor actor,SupportReportRequest request,DateTimeOffset observedAt,CancellationToken ct)
        {
            if(actor.Id!=expected.Id || actor.SessionId!=expected.SessionId ||
               request!=new SupportReportRequest("getRiderReport",selection.CityId!.Value,selection.From,selection.To,
                   selection.ZoneId,selection.CategoryId,selection.PaymentMethodId,selection.Status))
                return Task.FromResult<SupportReportTicketScope?>(null);
            return Task.FromResult<SupportReportTicketScope?>(new("test-scope", [TicketId], Complete));
        }
    }
    private sealed class BridgeContext(DbContextOptions<BridgeContext> options):DbContext(options)
    {
        protected override void OnModelCreating(ModelBuilder model)
        {
            SupportConfiguration.Configure(model,Schema);
            model.ApplyConfiguration(new UserAccountConfiguration());
            model.ApplyConfiguration(new LoginSessionConfiguration());
            model.Entity<UserAccount>().ToTable("accounts",Schema);
            model.Entity<LoginSession>().ToTable("sessions",Schema);
        }
    }
}
