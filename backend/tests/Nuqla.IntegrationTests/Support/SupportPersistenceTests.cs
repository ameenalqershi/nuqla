using Microsoft.EntityFrameworkCore;
using Npgsql;
using Nuqla.Domain.Support;
using Nuqla.Domain.Identity;
using Nuqla.Application.Support;
using Nuqla.Infrastructure.Persistence;
using Nuqla.Infrastructure.Persistence.Configurations;
using Nuqla.Infrastructure.Support;

namespace Nuqla.IntegrationTests.Support;

public sealed class SupportPersistenceTests
{
    // Private schema, not the shared production migration snapshot. No other
    // test or agent's data is modified.
    private static readonly string Schema = "support_test_" + Guid.NewGuid().ToString("N");

    [PostgresFact]
    public async Task TicketsAndNoticesSurviveReloadAndRejectStaleUpdates()
    {
        var connection = Environment.GetEnvironmentVariable("NUQLA_TEST_POSTGRES");
        Assert.False(string.IsNullOrWhiteSpace(connection));
        var builder = new NpgsqlConnectionStringBuilder(connection);
        Assert.EndsWith("_test", builder.Database ?? "", StringComparison.Ordinal);
        var options = new DbContextOptionsBuilder<SupportTestContext>()
            .UseNpgsql(builder.ConnectionString).Options;
        var owner = Guid.NewGuid();
        var staff = Guid.NewGuid();
        var attachment = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        var ticket = new SupportTicket(owner, TicketRequesterRole.Rider, "Help",
            "trip", "First", now, attachmentIds: [attachment]);
        var notice = new RecipientNotice(owner, "Notice", "Body", "support", now,
            ticket.Id, "ticket");

        await using var setup = new SupportTestContext(options);
        try
        {
            await CreateSchemaAsync(setup, builder.ConnectionString);
            setup.AddRange(ticket, notice);
            await setup.SaveChangesAsync();

            await using var first = new SupportTestContext(options);
            await using var second = new SupportTestContext(options);
            var one = new SupportRepository(first);
            var two = new SupportRepository(second);
            var a = Assert.IsType<SupportTicket>(await one.GetTicketAsync(ticket.Id, true, default));
            var b = Assert.IsType<SupportTicket>(await two.GetTicketAsync(ticket.Id, true, default));
            Assert.Equal(attachment, Assert.Single(Assert.Single(a.Messages).AttachmentIds));
            a.Assign(staff, true, staff, 1, now);
            a.AddMessage(owner, false, "Second", now.AddSeconds(1), 2);
            await first.SaveChangesAsync();
            b.AddMessage(owner, false, "Stale", now.AddSeconds(2), 1);
            await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => second.SaveChangesAsync());

            await using var fresh = new SupportTestContext(options);
            var repo = new SupportRepository(fresh);
            var loaded = Assert.IsType<SupportTicket>(await repo.GetTicketAsync(ticket.Id, false, default));
            Assert.Equal(3, loaded.Version);
            Assert.Equal(TicketStatus.InProgress, loaded.Status);
            Assert.Equal("Second", loaded.Messages[1].Body);
            Assert.Equal(staff, loaded.AssignedStaffId);
            Assert.Equal(ticket.Id, Assert.Single(await repo.ListTicketsAsync(owner, TicketRequesterRole.Rider, null, 10, default)).Id);
            Assert.Empty(await repo.ListTicketsAsync(owner, TicketRequesterRole.Captain, null, 10, default));
            Assert.Empty(await repo.ListTicketsAsync(Guid.NewGuid(), TicketRequesterRole.Rider, null, 10, default));
            Assert.Equal(ticket.Id, Assert.Single(await repo.ListTicketsAsync(staff, null, null, 10, default)).Id);
            Assert.Empty(await repo.ListTicketsAsync(staff, null, ticket.Id, 10, default));
            Assert.Empty(await repo.ListNoticesAsync(Guid.NewGuid(), null, 10, default));
            Assert.Null(await repo.GetNoticeAsync(Guid.NewGuid(), notice.Id, default));
            var own = Assert.IsType<RecipientNotice>(await repo.GetNoticeAsync(owner, notice.Id, default));
            own.MarkRead(owner, now.AddSeconds(5));
            await fresh.SaveChangesAsync();
            await using var verify = new SupportTestContext(options);
            Assert.NotNull((await new SupportRepository(verify).GetNoticeAsync(owner, notice.Id, default))!.ReadAt);
        }
        finally
        {
            // Schema is generated locally from a GUID, never from request input.
            await using var cleanup = new NpgsqlConnection(builder.ConnectionString);
            await cleanup.OpenAsync();
            using var identifiers = new NpgsqlCommandBuilder();
            await using var command = new NpgsqlCommand(
                "DROP SCHEMA IF EXISTS " + identifiers.QuoteIdentifier(Schema) + " CASCADE", cleanup);
            await command.ExecuteNonQueryAsync();
        }
    }

    [PostgresFact]
    public async Task NoticeAndOutboxCommitOrRollbackTogetherAndRespectPreferences()
    {
        var connection = Environment.GetEnvironmentVariable("NUQLA_TEST_POSTGRES");
        Assert.False(string.IsNullOrWhiteSpace(connection));
        var builder = new NpgsqlConnectionStringBuilder(connection);
        Assert.EndsWith("_test", builder.Database ?? "", StringComparison.Ordinal);
        var options = new DbContextOptionsBuilder<SupportTestContext>()
            .UseNpgsql(builder.ConnectionString).Options;
        var owner = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        var account = new UserAccount(owner, "+967777000000", "rider", now);
        account.UpdatePreferences("en", true, false);
        var ticket = new SupportTicket(owner, TicketRequesterRole.Rider, "Private subject", "trip", "Private body", now);
        await using var setup = new SupportTestContext(options);
        try
        {
            await CreateSchemaAsync(setup, builder.ConnectionString);
            setup.Add(account);
            await setup.SaveChangesAsync();
            await using (var db = new SupportTestContext(options))
            {
                var publisher = new SupportNoticePublisher(new SupportNoticeStore(db));
                await using var tx = await db.Database.BeginTransactionAsync();
                await publisher.StageAsync(ticket, SupportNoticeKind.StaffReply, now, default);
                await db.SaveChangesAsync();
                await tx.RollbackAsync();
            }
            await using (var db = new SupportTestContext(options))
            {
                Assert.Empty(await db.Set<RecipientNotice>().ToListAsync());
                Assert.Empty(await db.Set<OutboxMessage>().ToListAsync());
                var publisher = new SupportNoticePublisher(new SupportNoticeStore(db));
                await using var tx = await db.Database.BeginTransactionAsync();
                await publisher.StageAsync(ticket, SupportNoticeKind.StaffReply, now, default);
                await db.SaveChangesAsync();
                await tx.CommitAsync();
            }
            await using (var db = new SupportTestContext(options))
            {
                var notice = Assert.Single(await db.Set<RecipientNotice>().ToListAsync());
                var request = Assert.Single(await db.Set<OutboxMessage>().ToListAsync());
                Assert.Equal(notice.Id, request.Id);
                Assert.Equal("Support reply", notice.Title);
                Assert.Equal("A support agent replied to your ticket.", notice.Body);
                Assert.Equal(owner, notice.RecipientId);
                Assert.Equal(ticket.Id, notice.ResourceId);
                Assert.Equal("ticket", notice.ResourceKind);
                Assert.Equal(NoticeDeliveryStatus.Pending, notice.DeliveryStatus);
                Assert.Null(notice.DeliveryUpdatedAt);
                Assert.Null(request.PublishedAt);
                Assert.Equal("support.notice.push.requested", request.EventType);
                using var payload = System.Text.Json.JsonDocument.Parse(request.Payload);
                Assert.Equal(2, payload.RootElement.EnumerateObject().Count());
                Assert.Equal(notice.Id, payload.RootElement.GetProperty("noticeId").GetGuid());
                Assert.Equal(owner, payload.RootElement.GetProperty("recipientId").GetGuid());
                Assert.DoesNotContain("Private", request.Payload);
                var recipient = await db.Set<UserAccount>().SingleAsync();
                recipient.UpdatePreferences("ar", false, false);
                await db.SaveChangesAsync();
                await using var tx = await db.Database.BeginTransactionAsync();
                await new SupportNoticePublisher(new SupportNoticeStore(db))
                    .StageAsync(ticket, SupportNoticeKind.TicketClosed, now, default);
                await db.SaveChangesAsync();
                await tx.CommitAsync();
            }
            await using (var db = new SupportTestContext(options))
            {
                var recipient = await db.Set<UserAccount>().SingleAsync();
                recipient.Suspend();
                await db.SaveChangesAsync();
                await using var tx = await db.Database.BeginTransactionAsync();
                await new SupportNoticePublisher(new SupportNoticeStore(db))
                    .StageAsync(ticket, SupportNoticeKind.StaffReply, now, default);
                await db.SaveChangesAsync();
                await tx.CommitAsync();
            }
            await using var verify = new SupportTestContext(options);
            var notices = await verify.Set<RecipientNotice>().ToListAsync();
            Assert.Equal(2, notices.Count);
            Assert.Single(await verify.Set<OutboxMessage>().ToListAsync());
            var localized = Assert.Single(notices.Where(n => n.Title == "إغلاق التذكرة"));
            Assert.Equal("تم إغلاق تذكرة الدعم الخاصة بك.", localized.Body);
            Assert.All(notices, n =>
            {
                Assert.Equal(owner, n.RecipientId);
                Assert.Equal(NoticeDeliveryStatus.Pending, n.DeliveryStatus);
                Assert.Null(n.DeliveryUpdatedAt);
                Assert.DoesNotContain("Private", n.Body);
            });
        }
        finally
        {
            await using var cleanup = new NpgsqlConnection(builder.ConnectionString);
            await cleanup.OpenAsync();
            using var identifiers = new NpgsqlCommandBuilder();
            await using var command = new NpgsqlCommand(
                "DROP SCHEMA IF EXISTS " + identifiers.QuoteIdentifier(Schema) + " CASCADE", cleanup);
            await command.ExecuteNonQueryAsync();
        }
    }

    [PostgresFact]
    public async Task AttachmentOwnershipVerificationAndTicketLinkAreEnforcedInDatabase()
    {
        var connection = Environment.GetEnvironmentVariable("NUQLA_TEST_POSTGRES");
        Assert.False(string.IsNullOrWhiteSpace(connection));
        var builder = new NpgsqlConnectionStringBuilder(connection);
        Assert.EndsWith("_test", builder.Database ?? "", StringComparison.Ordinal);
        var options = new DbContextOptionsBuilder<SupportTestContext>()
            .UseNpgsql(builder.ConnectionString).Options;
        var owner = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        var hash = new string('a', 64);
        var ready = new SupportAttachment(owner, "receipt.pdf", "application/pdf", 100, hash, now);
        ready.BeginVerification(owner, now);
        ready.ApplyVerifiedEvidence("immutable-version", 100, "application/pdf", hash, true);
        var pending = new SupportAttachment(owner, "pending.pdf", "application/pdf", 100, hash, now);
        var ticket = new SupportTicket(owner, TicketRequesterRole.Rider, "Help", "trip", "Details", now);
        await using var setup = new SupportTestContext(options);
        try
        {
            await CreateSchemaAsync(setup, builder.ConnectionString);
            setup.AddRange(ready, pending, ticket);
            await setup.SaveChangesAsync();
            await using (var db = new SupportTestContext(options))
            {
                var authority = new SupportAttachmentAuthority(db);
                Assert.Empty(await authority.GetOwnedReadyAsync(Guid.NewGuid(), [ready.Id], default));
                Assert.Equal(ready.Id, Assert.Single(await authority.GetOwnedReadyAsync(owner, [ready.Id, pending.Id], default)).Id);
                Assert.Empty(await authority.GetTicketLinkedReadyAsync(ticket.Id, [ready.Id], default));
                await Assert.ThrowsAsync<InvalidOperationException>(() => authority.LinkOwnedReadyAsync(owner, ticket.Id, [ready.Id], default));
                await using var tx = await db.Database.BeginTransactionAsync();
                await authority.LinkOwnedReadyAsync(owner, ticket.Id, [ready.Id], default);
                await db.SaveChangesAsync();
                await tx.CommitAsync();
            }
            await using var fresh = new SupportTestContext(options);
            var verifier = new SupportAttachmentAuthority(fresh);
            Assert.Equal(ready.Id, Assert.Single(await verifier.GetTicketLinkedReadyAsync(ticket.Id, [ready.Id], default)).Id);
            Assert.Empty(await verifier.GetTicketLinkedReadyAsync(Guid.NewGuid(), [ready.Id], default));
            await using var transaction = await fresh.Database.BeginTransactionAsync();
            var conflict = await Assert.ThrowsAsync<Nuqla.Application.Common.AppFault>(() => verifier.LinkOwnedReadyAsync(owner, Guid.NewGuid(), [ready.Id], default));
            Assert.Equal(409, conflict.Status);
        }
        finally
        {
            await using var cleanup = new NpgsqlConnection(builder.ConnectionString);
            await cleanup.OpenAsync();
            using var identifiers = new NpgsqlCommandBuilder();
            await using var command = new NpgsqlCommand(
                "DROP SCHEMA IF EXISTS " + identifiers.QuoteIdentifier(Schema) + " CASCADE", cleanup);
            await command.ExecuteNonQueryAsync();
        }
    }

    [PostgresFact]
    public async Task UploadFinalizationAndVerificationRequestAreAtomic()
    {
        var connection = Environment.GetEnvironmentVariable("NUQLA_TEST_POSTGRES");
        Assert.False(string.IsNullOrWhiteSpace(connection));
        var builder = new NpgsqlConnectionStringBuilder(connection);
        Assert.EndsWith("_test", builder.Database ?? "", StringComparison.Ordinal);
        var options = new DbContextOptionsBuilder<SupportTestContext>().UseNpgsql(builder.ConnectionString).Options;
        var owner = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        var upload = new SupportAttachment(owner, "receipt.pdf", "application/pdf", 100, new string('a', 64), now);
        await using var setup = new SupportTestContext(options);
        try
        {
            await CreateSchemaAsync(setup, builder.ConnectionString);
            setup.Add(upload);
            await setup.SaveChangesAsync();
            await using (var db = new SupportTestContext(options))
            {
                var store = new AttachmentUploadStore(db);
                var row = Assert.IsType<SupportAttachment>(await store.FindAsync(upload.Id, true, default));
                row.BeginVerification(owner, now);
                Assert.Throws<InvalidOperationException>(() => store.StageVerification(row, now));
                await using var tx = await db.Database.BeginTransactionAsync();
                store.StageVerification(row, now);
                await db.SaveChangesAsync();
                await tx.RollbackAsync();
            }
            await using (var db = new SupportTestContext(options))
            {
                var store = new AttachmentUploadStore(db);
                Assert.Equal(AttachmentUploadStatus.Pending, (await store.FindAsync(upload.Id, false, default))!.Status);
                Assert.Empty(await db.Set<OutboxMessage>().ToListAsync());
                await using var tx = await db.Database.BeginTransactionAsync();
                var row = (await store.FindAsync(upload.Id, true, default))!;
                row.BeginVerification(owner, now);
                store.StageVerification(row, now);
                await db.SaveChangesAsync();
                await tx.CommitAsync();
            }
            await using var verify = new SupportTestContext(options);
            Assert.Equal(AttachmentUploadStatus.Verifying, (await new AttachmentUploadStore(verify).FindAsync(upload.Id, false, default))!.Status);
            var message = Assert.Single(await verify.Set<OutboxMessage>().ToListAsync());
            Assert.Equal("support.attachment.verify.requested", message.EventType);
            Assert.Contains(upload.Id.ToString(), message.Payload);
            Assert.DoesNotContain(upload.FileName, message.Payload);
        }
        finally
        {
            await using var cleanup = new NpgsqlConnection(builder.ConnectionString);
            await cleanup.OpenAsync();
            using var identifiers = new NpgsqlCommandBuilder();
            await using var command = new NpgsqlCommand(
                "DROP SCHEMA IF EXISTS " + identifiers.QuoteIdentifier(Schema) + " CASCADE", cleanup);
            await command.ExecuteNonQueryAsync();
        }
    }

    [PostgresFact]
    public async Task BroadcastConfirmationAndExactAudienceOutboxAreAtomic()
    {
        var connection = Environment.GetEnvironmentVariable("NUQLA_TEST_POSTGRES");
        Assert.False(string.IsNullOrWhiteSpace(connection));
        var builder = new NpgsqlConnectionStringBuilder(connection);
        Assert.EndsWith("_test", builder.Database ?? "", StringComparison.Ordinal);
        var options = new DbContextOptionsBuilder<SupportTestContext>().UseNpgsql(builder.ConnectionString).Options;
        var owner = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        var ids = new[] { Guid.NewGuid(), Guid.NewGuid() };
        var requestedSchedule = new DateTimeOffset(now.UtcTicks - now.UtcTicks % 10 + 1, TimeSpan.Zero).AddMinutes(5);
        var draft = new NoticeDraft(owner, "Title", "Body", "riders", ids, now, scheduledAt: requestedSchedule);
        Assert.Equal(requestedSchedule.AddTicks(9), draft.ScheduledAt);
        await using var setup = new SupportTestContext(options);
        try
        {
            await CreateSchemaAsync(setup, builder.ConnectionString);
            setup.Add(draft);
            await setup.SaveChangesAsync();
            await using (var db = new SupportTestContext(options))
            {
                var store = new NoticeBroadcastStore(db);
                var loaded = (await store.FindAsync(draft.Id, true, default))!;
                Assert.Equal(draft.RecipientFingerprint, loaded.RecipientFingerprint);
                Assert.Throws<InvalidOperationException>(() => loaded.Confirm(owner, [ids[0], Guid.NewGuid()], now));
                loaded.Confirm(owner, ids, now);
                Assert.Throws<InvalidOperationException>(() => store.StagePublication(loaded, ids, now));
                await using var tx = await db.Database.BeginTransactionAsync();
                Assert.Throws<InvalidOperationException>(() => store.StagePublication(loaded, [ids[0], Guid.NewGuid()], now));
                store.StagePublication(loaded, ids, now);
                await db.SaveChangesAsync();
                await tx.RollbackAsync();
            }
            await using (var db = new SupportTestContext(options))
            {
                var store = new NoticeBroadcastStore(db);
                Assert.Empty(await db.Set<OutboxMessage>().ToListAsync());
                await using var tx = await db.Database.BeginTransactionAsync();
                var loaded = (await store.FindAsync(draft.Id, true, default))!;
                Assert.Null(loaded.ConfirmedAt);
                loaded.Confirm(owner, ids.Reverse().ToArray(), now);
                store.StagePublication(loaded, ids, now);
                await db.SaveChangesAsync();
                await tx.CommitAsync();
            }
            await using var verify = new SupportTestContext(options);
            var confirmed = (await new NoticeBroadcastStore(verify).FindAsync(draft.Id, false, default))!;
            Assert.NotNull(confirmed.ConfirmedAt);
            Assert.Equal(draft.ScheduledAt, confirmed.ScheduledAt);
            Assert.Equal(draft.ExpiresAt, confirmed.ExpiresAt);
            Assert.Throws<InvalidOperationException>(() => confirmed.Confirm(owner, ids, now));
            var message = Assert.Single(await verify.Set<OutboxMessage>().ToListAsync());
            Assert.Equal(draft.Id, message.Id);
            Assert.Equal("support.notice.broadcast.requested", message.EventType);
            using var payload = System.Text.Json.JsonDocument.Parse(message.Payload);
            Assert.Equal(ids.OrderBy(x => x), payload.RootElement.GetProperty("recipientIds").EnumerateArray().Select(x => x.GetGuid()).OrderBy(x => x));
            Assert.Equal(draft.ScheduledAt!.Value, payload.RootElement.GetProperty("notBefore").GetDateTimeOffset());
        }
        finally
        {
            await using var cleanup = new NpgsqlConnection(builder.ConnectionString);
            await cleanup.OpenAsync();
            using var identifiers = new NpgsqlCommandBuilder();
            await using var command = new NpgsqlCommand(
                "DROP SCHEMA IF EXISTS " + identifiers.QuoteIdentifier(Schema) + " CASCADE", cleanup);
            await command.ExecuteNonQueryAsync();
        }
    }

    [PostgresFact]
    public async Task WeeklySummaryCountsOnlyAssignedClosedTicketsAndFreshPermission()
    {
        var connection = Environment.GetEnvironmentVariable("NUQLA_TEST_POSTGRES");
        Assert.False(string.IsNullOrWhiteSpace(connection));
        var builder = new NpgsqlConnectionStringBuilder(connection);
        Assert.EndsWith("_test", builder.Database ?? "", StringComparison.Ordinal);
        var options = new DbContextOptionsBuilder<SupportTestContext>().UseNpgsql(builder.ConnectionString).Options;
        var now = new DateTimeOffset(2026, 12, 13, 4, 0, 0, TimeSpan.Zero);
        var from = now.AddDays(-2);
        var staff = Guid.NewGuid();
        var other = Guid.NewGuid();
        var owner = Guid.NewGuid();
        const string permission = "eng-02.getSupportSummary";
        var account = new UserAccount(staff, "+10000000001", "control", now);
        account.SetPermissions([permission]);
        var actor = new Nuqla.Application.Identity.AuthenticatedActor(staff, Guid.NewGuid(), "control", [permission]);
        SupportTicket Closed(Guid assigned, DateTimeOffset at)
        {
            var ticket = new SupportTicket(owner, TicketRequesterRole.Rider, "Help", "trip", "Details", at.AddMinutes(-1));
            ticket.Assign(assigned, true, assigned, 1, at);
            ticket.Close(assigned, true, "resolved", 2, at);
            return ticket;
        }
        await using var setup = new SupportTestContext(options);
        try
        {
            await CreateSchemaAsync(setup, builder.ConnectionString);
            setup.AddRange(account, Closed(staff, from), Closed(staff, now), Closed(staff, from.AddSeconds(-1)),
                Closed(staff, now.AddSeconds(1)), Closed(other, now),
                new SupportTicket(owner, TicketRequesterRole.Rider, "Open", "trip", "Details", now));
            await setup.SaveChangesAsync();
            await using var db = new SupportTestContext(options);
            var reader = new SupportSummaryReader(db);
            Assert.Equal(2, await reader.CountAssignedClosedAsync(actor, from, now, default));
            Assert.Null(await reader.CountAssignedClosedAsync(actor with { Permissions = [] }, from, now, default));
            account.SetPermissions([]);
            await setup.SaveChangesAsync();
            Assert.Null(await reader.CountAssignedClosedAsync(actor, from, now, default));
        }
        finally
        {
            await using var cleanup = new NpgsqlConnection(builder.ConnectionString);
            await cleanup.OpenAsync();
            using var identifiers = new NpgsqlCommandBuilder();
            await using var command = new NpgsqlCommand(
                "DROP SCHEMA IF EXISTS " + identifiers.QuoteIdentifier(Schema) + " CASCADE", cleanup);
            await command.ExecuteNonQueryAsync();
        }
    }

    [PostgresFact]
    public async Task AssignmentPolicyChecksFreshStaffScopeAndActiveTarget()
    {
        var connection = Environment.GetEnvironmentVariable("NUQLA_TEST_POSTGRES");
        Assert.False(string.IsNullOrWhiteSpace(connection));
        var builder = new NpgsqlConnectionStringBuilder(connection);
        Assert.EndsWith("_test", builder.Database ?? "", StringComparison.Ordinal);
        var options = new DbContextOptionsBuilder<SupportTestContext>().UseNpgsql(builder.ConnectionString).Options;
        var now = new DateTimeOffset(2026, 12, 13, 4, 0, 0, TimeSpan.Zero);
        const string permission = "eng-02.updateTicket";
        var account = new UserAccount(Guid.NewGuid(), "+10000000001", "control", now);
        account.SetPermissions([permission]);
        var target = new UserAccount(Guid.NewGuid(), "+10000000002", "control", now);
        var actor = new Nuqla.Application.Identity.AuthenticatedActor(account.Id, Guid.NewGuid(), "control", [permission]);
        var ticket = new SupportTicket(Guid.NewGuid(), TicketRequesterRole.Rider, "Help", "trip", "Details", now);
        await using var setup = new SupportTestContext(options);
        try
        {
            await CreateSchemaAsync(setup, builder.ConnectionString);
            setup.AddRange(account, target, ticket);
            await setup.SaveChangesAsync();
            await using var db = new SupportTestContext(options);
            var scope = new TestAssignmentAuthority();
            var policy = new SupportResourcePolicy(db, new DeniedTripAuthority(), new SupportAttachmentAuthority(db), scope);
            Assert.False(await policy.CanAccessTicketAsync(actor, ticket, "updateTicket", default));
            scope.Triage = true;
            Assert.True(await policy.CanAccessTicketAsync(actor, ticket, "updateTicket", default));
            Assert.False(await policy.CanChangeAssignmentAsync(actor, ticket, target.Id, default));
            scope.Assign = true;
            Assert.True(await policy.CanChangeAssignmentAsync(actor, ticket, target.Id, default));
            Assert.False(await policy.CanChangeAssignmentAsync(actor, ticket, Guid.NewGuid(), default));
            target.Suspend();
            await setup.SaveChangesAsync();
            Assert.False(await policy.CanChangeAssignmentAsync(actor, ticket, target.Id, default));
            account.SetPermissions([]);
            await setup.SaveChangesAsync();
            Assert.False(await policy.CanAccessTicketAsync(actor, ticket, "updateTicket", default));
        }
        finally
        {
            await using var cleanup = new NpgsqlConnection(builder.ConnectionString);
            await cleanup.OpenAsync();
            using var identifiers = new NpgsqlCommandBuilder();
            await using var command = new NpgsqlCommand(
                "DROP SCHEMA IF EXISTS " + identifiers.QuoteIdentifier(Schema) + " CASCADE", cleanup);
            await command.ExecuteNonQueryAsync();
        }
    }

    private sealed class TestAssignmentAuthority : ISupportAssignmentAuthority
    {
        public bool Triage { get; set; }
        public bool Assign { get; set; }
        public Task<bool> CanTriageAsync(Nuqla.Application.Identity.AuthenticatedActor actor, SupportTicket ticket, CancellationToken ct) => Task.FromResult(Triage);
        public Task<bool> CanAssignAsync(Nuqla.Application.Identity.AuthenticatedActor actor, SupportTicket ticket, Guid? targetStaffId, CancellationToken ct) => Task.FromResult(Assign);
    }

    private sealed class DeniedTripAuthority : ISupportTripAuthority
    {
        public Task<bool> IsParticipantAsync(Guid actorId, string role, Guid tripId, CancellationToken ct) => Task.FromResult(false);
    }

    // Generated DDL contains regex quantifiers such as {64}. Execute directly via
    // Npgsql so EF RawSqlCommandBuilder cannot interpret braces as format placeholders.
    private static async Task CreateSchemaAsync(SupportTestContext db, string connectionString)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(db.Database.GenerateCreateScript(), connection);
        await command.ExecuteNonQueryAsync();
    }

    [PostgresFact]
    public async Task ReportingProjectionRequiresCompleteScopeAndFreshReportingSession()
    {
        var connection = Environment.GetEnvironmentVariable("NUQLA_TEST_POSTGRES");
        Assert.False(string.IsNullOrWhiteSpace(connection));
        var builder = new NpgsqlConnectionStringBuilder(connection);
        Assert.EndsWith("_test", builder.Database ?? "", StringComparison.Ordinal);
        var options = new DbContextOptionsBuilder<SupportTestContext>().UseNpgsql(builder.ConnectionString).Options;
        var now = new DateTimeOffset(2026, 12, 13, 4, 0, 0, TimeSpan.Zero);
        var owner = Guid.NewGuid();
        var staff = Guid.NewGuid();
        var account = new UserAccount(staff, "+10000000001", "control", now.AddMinutes(-1));
        account.SetPermissions(["adm-01.getDashboard", "adm-01.getRiderReport"]);
        var session = new LoginSession(Guid.NewGuid(), staff, Guid.NewGuid(), "test-access-hash", "test-refresh-hash", now.AddMinutes(-1));
        var actor = new Nuqla.Application.Identity.AuthenticatedActor(staff, session.Id, "control", account.Permissions);
        var open = new SupportTicket(owner, TicketRequesterRole.Rider, "Open", "trip", "Details", now.AddMinutes(-5));
        var closed = new SupportTicket(owner, TicketRequesterRole.Rider, "Closed", "trip", "Details", now.AddMinutes(-5));
        closed.Assign(staff, true, staff, 1, now.AddMinutes(-4));
        closed.Close(staff, true, "resolved", 2, now.AddMinutes(-3));
        var foreign = new SupportTicket(Guid.NewGuid(), TicketRequesterRole.Rider, "Foreign", "trip", "Details", now.AddMinutes(-5));
        var captain = new SupportTicket(Guid.NewGuid(), TicketRequesterRole.Captain, "Captain", "trip", "Details", now.AddMinutes(-5));
        var boundary = new SupportTicket(owner, TicketRequesterRole.Rider, "Boundary", "trip", "Details", now);
        await using var setup = new SupportTestContext(options);
        try
        {
            await CreateSchemaAsync(setup, builder.ConnectionString);
            setup.AddRange(account, session, open, closed, foreign, captain, boundary);
            await setup.SaveChangesAsync();
            await using var db = new SupportTestContext(options);
            var scope = new ReportScopeStub();
            var reader = new SupportReportingReader(db, scope, new ReportClock(now));
            var city = Guid.NewGuid();
            var dashboard = new SupportReportRequest("getDashboard", city);
            var complaints = new SupportReportRequest("getRiderReport", city, now.AddDays(-1), now);
            scope.Value = new("r1", [open.Id, closed.Id], true);
            var facts = Assert.IsType<SupportReportFacts>(await reader.ReadAsync(actor, dashboard, default));
            Assert.Equal("openSupportTickets", facts.Metric);
            Assert.Equal(1, facts.Count);
            Assert.Equal(now, facts.ObservedAt);
            Assert.Equal("r1", facts.ScopeRevision);
            Assert.True(await reader.IsCurrentAsync(actor, dashboard, facts, default));
            Assert.False(await reader.IsCurrentAsync(actor, dashboard with { CityId = Guid.NewGuid() }, facts, default));
            var complaintFacts = Assert.IsType<SupportReportFacts>(await reader.ReadAsync(actor, complaints, default));
            Assert.Equal("riderComplaintTickets", complaintFacts.Metric);
            Assert.Equal(2, complaintFacts.Count);
            open.AddMessage(owner, false, "Changed", now, 1);
            await setup.SaveChangesAsync();
            Assert.False(await reader.IsCurrentAsync(actor, dashboard, facts, default));
            // A same-revision cohort substitution must fail even when the
            // replacement has the same status/count and the revision is reused.
            scope.Value = new("r1", [open.Id], true);
            scope.Next = new("r1", [foreign.Id], true);
            Assert.Null(await reader.ReadAsync(actor, dashboard, default));
            scope.Value = new("r1", [open.Id, closed.Id], true);
            // Mutate one real row during the second authority lookup. The
            // unchanged scope IDs and unchanged open count must not hide it.
            scope.DuringRecheck = async () =>
            {
                open.AddMessage(owner, false, "Concurrent update", now, 2);
                await setup.SaveChangesAsync();
            };
            Assert.Null(await reader.ReadAsync(actor, dashboard, default));
            Assert.NotNull(await reader.ReadAsync(actor, dashboard, default));
            Assert.Null(await reader.ReadAsync(actor with { SessionId = Guid.NewGuid() }, dashboard, default));
            Assert.Null(await reader.ReadAsync(actor with { Permissions = ["eng-02.getSupportSummary"] }, dashboard, default));
            scope.Value = new("r2", [open.Id], false);
            Assert.Null(await reader.ReadAsync(actor, dashboard, default));
            scope.Value = new("r2", [open.Id, Guid.NewGuid()], true);
            Assert.Null(await reader.ReadAsync(actor, dashboard, default));
            scope.Value = new("r2", [open.Id, open.Id], true);
            Assert.Null(await reader.ReadAsync(actor, dashboard, default));
            scope.Value = new("r2", [captain.Id], true);
            Assert.Null(await reader.ReadAsync(actor, complaints, default));
            scope.Value = new("r2", [boundary.Id], true);
            Assert.Null(await reader.ReadAsync(actor, complaints, default));
            scope.Value = new("r2", [open.Id], true);
            scope.Next = new("r3", [foreign.Id], true);
            Assert.Null(await reader.ReadAsync(actor, dashboard, default));
            scope.Value = new("r4", [], true);
            Assert.Equal(0, Assert.IsType<SupportReportFacts>(await reader.ReadAsync(actor, dashboard, default)).Count);
            account.SetPermissions([]);
            await setup.SaveChangesAsync();
            Assert.Null(await reader.ReadAsync(actor, dashboard, default));
            account.SetPermissions(["adm-01.getDashboard"]);
            session.Revoke(now);
            await setup.SaveChangesAsync();
            Assert.Null(await reader.ReadAsync(actor, dashboard, default));
        }
        finally
        {
            await using var cleanup = new NpgsqlConnection(builder.ConnectionString);
            await cleanup.OpenAsync();
            using var identifiers = new NpgsqlCommandBuilder();
            await using var command = new NpgsqlCommand(
                "DROP SCHEMA IF EXISTS " + identifiers.QuoteIdentifier(Schema) + " CASCADE", cleanup);
            await command.ExecuteNonQueryAsync();
        }
    }

    private sealed class ReportClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class ReportScopeStub : ISupportReportingScope
    {
        public SupportReportTicketScope? Value { get; set; }
        public SupportReportTicketScope? Next { get; set; }
        private int _callsUntilMutation;
        private Func<Task>? _duringRecheck;
        public Func<Task>? DuringRecheck
        {
            set { _duringRecheck = value; _callsUntilMutation = 2; }
        }
        public async Task<SupportReportTicketScope?> ResolveAsync(Nuqla.Application.Identity.AuthenticatedActor actor,
            SupportReportRequest request, DateTimeOffset observedAt, CancellationToken ct)
        {
            var result = Value;
            if (Next is not null) { Value = Next; Next = null; }
            if (_duringRecheck is not null && --_callsUntilMutation == 0)
            {
                var mutate = _duringRecheck;
                _duringRecheck = null;
                await mutate();
            }
            return result;
        }
    }

    private sealed class SupportTestContext(DbContextOptions<SupportTestContext> options) : DbContext(options)
    {
        protected override void OnModelCreating(ModelBuilder model)
        {
            SupportConfiguration.Configure(model, Schema);
            model.Entity<UserAccount>().ToTable("accounts", Schema).HasKey(x => x.Id);
            model.Entity<LoginSession>().ToTable("sessions", Schema).HasKey(x => x.Id);
            model.Entity<OutboxMessage>().ToTable("outbox", Schema).HasKey(x => x.Id);
        }
    }
}
