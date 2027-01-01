using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Application.Support;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Support;

namespace Nuqla.IntegrationTests.Support;

// Application/contract boundary tests using isolated port doubles.
// Database transaction, replay and HTTP behavior need separate real integration tests.
public sealed partial class SupportApplicationTests
{
    private readonly Ports _ports = new();
    private readonly Guid _owner = Guid.NewGuid();
    private static readonly DateTimeOffset Now = new(2026, 12, 13, 3, 0, 0, TimeSpan.Zero);
    private AuthenticatedActor Actor(Guid id, string role = "rider", params string[] permissions)
        => new(id, Guid.NewGuid(), role, permissions);
    private SupportTicketService Tickets => new(_ports, _ports, _ports, new FixedClock(), new SupportNoticePublisher(_ports), _ports);
    private NoticeInboxService Notices => new(_ports, _ports, new FixedClock());
    private Task<Ticket> Create() => Tickets.CreateAsync(Actor(_owner),
        new TicketInput("Help", "trip", "Need help"), "create-ticket-key-001", default);

    [Fact]
    public async Task TicketIsCreatedAndReturnedThroughGeneratedContract()
    {
        var created = await Create();
        Assert.Equal("open", created.Status);
        Assert.Equal(1, created.Version);
        Assert.Equal(_owner, Assert.Single(created.Messages).SenderId);
        var fetched = await Tickets.GetAsync(Actor(_owner), created.Id, default);
        Assert.Equal(created.Id, fetched.Id);
        Assert.Equal("Need help", Assert.Single(fetched.Messages).Body);
    }

    [Fact]
    public async Task OtherOwnerAndStaffWithoutScopeCannotReadTicket()
    {
        var ticket = await Create();
        var outsider = await Assert.ThrowsAsync<AppFault>(() =>
            Tickets.GetAsync(Actor(Guid.NewGuid()), ticket.Id, default));
        Assert.Equal(404, outsider.Status);
        var staff = Guid.NewGuid();
        var noPermission = await Assert.ThrowsAsync<AppFault>(() =>
            Tickets.GetAsync(Actor(staff, "control"), ticket.Id, default));
        Assert.Equal(403, noPermission.Status);
        var noScope = await Assert.ThrowsAsync<AppFault>(() =>
            Tickets.GetAsync(Actor(staff, "control", "eng-02.getTicket"), ticket.Id, default));
        Assert.Equal(404, noScope.Status);
    }

    [Fact]
    public async Task RejectsUnownedTripAndAttachmentBeforeCreating()
    {
        var trip = new TicketInput("Help", "trip", "Message", Guid.NewGuid());
        Assert.Equal(404, (await Assert.ThrowsAsync<AppFault>(() =>
            Tickets.CreateAsync(Actor(_owner), trip, "create-ticket-key-002", default))).Status);
        var attachment = new TicketInput("Help", "trip", "Message",
            AttachmentIds: [Guid.NewGuid()]);
        Assert.Equal(404, (await Assert.ThrowsAsync<AppFault>(() =>
            Tickets.CreateAsync(Actor(_owner), attachment, "create-ticket-key-003", default))).Status);
        Assert.Empty(_ports.Tickets);
    }

    [Fact]
    public async Task MessageAndCloseRespectVersionAndStaffPermission()
    {
        var ticket = await Create();
        await Tickets.AddMessageAsync(Actor(_owner), ticket.Id, new MessageInput("Details"),
            "add-message-key-001", default);
        var staff = Actor(Guid.NewGuid(), "control", "eng-02.closeTicket");
        _ports.ControlScope = true;
        Assert.Equal(412, (await Assert.ThrowsAsync<AppFault>(() =>
            Tickets.CloseAsync(staff, ticket.Id, new Reason("resolved"), 1,
                "close-ticket-key-001", default))).Status);
        var closed = await Tickets.CloseAsync(staff, ticket.Id, new Reason("resolved"), 2,
            "close-ticket-key-002", default);
        Assert.Equal("closed", closed.Status);
        Assert.Equal(3, closed.Version);
        var notice = Assert.Single(_ports.Notices);
        Assert.Equal(_owner, notice.RecipientId);
        Assert.Equal("إغلاق التذكرة", notice.Title);
        Assert.False(Assert.Single(_ports.PushRequests));
        Assert.Equal(409, (await Assert.ThrowsAsync<AppFault>(() =>
            Tickets.AddMessageAsync(Actor(_owner), ticket.Id, new MessageInput("Again"),
                "add-message-key-002", default))).Status);
    }

    [Fact]
    public async Task InboxIsRecipientScopedAndReadRequiresOwnership()
    {
        var notice = new RecipientNotice(_owner, "Title", "Body", "support", Now);
        _ports.Notices.Add(notice);
        _ports.Notices.Add(new RecipientNotice(Guid.NewGuid(), "Other", "Private", "support", Now));
        var page = await Notices.ListAsync(Actor(_owner), null, 25, default);
        Assert.Equal(notice.Id, Assert.Single(page.Items).Id);
        Assert.Equal(404, (await Assert.ThrowsAsync<AppFault>(() =>
            Notices.MarkReadAsync(Actor(Guid.NewGuid()), notice.Id, default))).Status);
        Assert.Null(notice.ReadAt);
        await Notices.MarkReadAsync(Actor(_owner), notice.Id, default);
        Assert.Equal(Now, notice.ReadAt);
    }

    [Fact]
    public async Task InboxRejectsInvalidCursorAndControlWithoutPermission()
    {
        Assert.Equal(400, (await Assert.ThrowsAsync<AppFault>(() =>
            Notices.ListAsync(Actor(_owner), "broken", 25, default))).Status);
        Assert.Equal(403, (await Assert.ThrowsAsync<AppFault>(() =>
            Notices.ListAsync(Actor(_owner, "control"), null, 25, default))).Status);
    }

    [Fact]
    public async Task StaffReplyNotifiesOwnerInPreferredLanguageWithoutLeakingMessage()
    {
        var ticket = await Create();
        _ports.ControlScope = true;
        _ports.Preferences = new("en", true);
        var staff = Actor(Guid.NewGuid(), "control", "eng-02.addTicketMessage");
        await Tickets.AddMessageAsync(staff, ticket.Id, new MessageInput("Private ticket text"),
            "staff-message-key-001", default);
        var notice = Assert.Single(_ports.Notices);
        Assert.Equal(_owner, notice.RecipientId);
        Assert.Equal(ticket.Id, notice.ResourceId);
        Assert.Equal("Support reply", notice.Title);
        Assert.DoesNotContain("Private ticket text", notice.Body);
        Assert.True(Assert.Single(_ports.PushRequests));
        Assert.Equal(NoticeDeliveryStatus.Pending, notice.DeliveryStatus);
    }

    [Fact]
    public async Task InactiveRecipientDoesNotReceiveNewNotice()
    {
        var ticket = await Create();
        _ports.ControlScope = true;
        _ports.Preferences = null;
        await Tickets.CloseAsync(Actor(Guid.NewGuid(), "control", "eng-02.closeTicket"),
            ticket.Id, new Reason("resolved"), 1, "close-inactive-key-001", default);
        Assert.Empty(_ports.Notices);
        Assert.Empty(_ports.PushRequests);
    }

    private sealed class FixedClock(DateTimeOffset? at = null) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => at ?? Now;
    }

    [Fact]
    public async Task TicketListIsOwnerRoleScopedAndPaged()
    {
        var first = await Create();
        var second = await Create();
        await Tickets.CreateAsync(Actor(Guid.NewGuid()), new TicketInput("Other", "trip", "Private"), "other-ticket-key-001", default);
        await Tickets.CreateAsync(Actor(_owner, "captain"), new TicketInput("Captain", "trip", "Private"), "captain-ticket-key-001", default);
        var page = await Tickets.ListAsync(Actor(_owner), null, 1, default);
        Assert.Single(page.Items);
        Assert.NotNull(page.NextCursor);
        var next = await Tickets.ListAsync(Actor(_owner), page.NextCursor, 1, default);
        Assert.Single(next.Items);
        Assert.Null(next.NextCursor);
        Assert.Equal(new[] { first.Id, second.Id }.OrderBy(x => x), page.Items.Concat(next.Items).Select(x => x.Id).OrderBy(x => x));
        Assert.Equal(400, (await Assert.ThrowsAsync<AppFault>(() => Tickets.ListAsync(Actor(_owner), "bad", 25, default))).Status);
        Assert.Equal(400, (await Assert.ThrowsAsync<AppFault>(() => Tickets.ListAsync(Actor(_owner), null, 101, default))).Status);
    }

    [Fact]
    public async Task ControlListRequiresPermissionAndAssignedResourceScope()
    {
        var ticket = await Create();
        await Create();
        var staff = Guid.NewGuid();
        var domain = _ports.Tickets.Single(t => t.Id == ticket.Id);
        domain.Assign(staff, true, staff, 1, Now);
        Assert.Equal(403, (await Assert.ThrowsAsync<AppFault>(() => Tickets.ListAsync(Actor(staff, "control"), null, 25, default))).Status);
        var actor = Actor(staff, "control", "eng-02.listTickets");
        Assert.Equal(403, (await Assert.ThrowsAsync<AppFault>(() => Tickets.ListAsync(actor, null, 25, default))).Status);
        _ports.ControlScope = true;
        Assert.Equal(ticket.Id, Assert.Single((await Tickets.ListAsync(actor, null, 25, default)).Items).Id);
    }

    private AttachmentUploadService Uploads => new(_ports, _ports, _ports, _ports, _ports, new FixedClock());
    private static FileUploadRequest UploadRequest(string purpose = "ticket") =>
        new("receipt.pdf", "application/pdf", 100, new string('a', 64), purpose);

    [Fact]
    public async Task UploadOwnerOnlyAndVerificationRequiredForDownload()
    {
        var owner = Actor(_owner);
        var created = await Uploads.CreateAsync(owner, UploadRequest(), "upload-create-key-001", default);
        Assert.Equal("PUT", created.Method);
        Assert.Equal("pending", (await Uploads.GetStateAsync(owner, created.UploadId, default)).Status);
        Assert.Equal(404, (await Assert.ThrowsAsync<AppFault>(() => Uploads.GetStateAsync(Actor(Guid.NewGuid()), created.UploadId, default))).Status);
        Assert.Equal(404, (await Assert.ThrowsAsync<AppFault>(() => Uploads.GetAccessAsync(owner, created.UploadId, default))).Status);
        var completed = await Uploads.CompleteAsync(owner, created.UploadId, "upload-complete-key-001", default);
        Assert.Equal("verifying", completed.Status);
        await Uploads.CompleteAsync(owner, created.UploadId, "upload-complete-key-002", default);
        Assert.Equal(created.UploadId, Assert.Single(_ports.VerificationRequests));
        var verifier = new AttachmentVerificationService(_ports, _ports, _ports);
        await verifier.VerifyAsync(created.UploadId, default);
        var ready = await Uploads.GetStateAsync(owner, created.UploadId, default);
        Assert.Equal("ready", ready.Status);
        Assert.Equal(created.UploadId, ready.AttachmentId);
        Assert.Equal(404, (await Assert.ThrowsAsync<AppFault>(() => Uploads.GetAccessAsync(Actor(Guid.NewGuid()), created.UploadId, default))).Status);
        Assert.Equal(Now.AddMinutes(2), (await Uploads.GetAccessAsync(owner, created.UploadId, default)).ExpiresAt);
        Assert.Equal("immutable-v1", _ports.LastReadVersion);
    }

    [Fact]
    public async Task UnsafeStorageResponseAndUnownedPurposeAreDenied()
    {
        var owner = Actor(_owner);
        Assert.Equal(400, (await Assert.ThrowsAsync<AppFault>(() => Uploads.CreateAsync(owner, UploadRequest("identity"), "upload-purpose-key-001", default))).Status);
        _ports.UnsafeStorage = true;
        Assert.Equal(503, (await Assert.ThrowsAsync<AppFault>(() => Uploads.CreateAsync(owner, UploadRequest(), "upload-unsafe-key-001", default))).Status);
        Assert.Equal(403, (await Assert.ThrowsAsync<AppFault>(() => Uploads.CreateAsync(Actor(Guid.NewGuid(), "control"), UploadRequest(), "upload-control-key-001", default))).Status);
    }

    [Fact]
    public async Task VerificationFailureNeverGrantsDownload()
    {
        var owner = Actor(_owner);
        var upload = await Uploads.CreateAsync(owner, UploadRequest(), "upload-reject-key-001", default);
        await Uploads.CompleteAsync(owner, upload.UploadId, "upload-reject-complete-001", default);
        _ports.ScanClean = false;
        await new AttachmentVerificationService(_ports, _ports, _ports).VerifyAsync(upload.UploadId, default);
        var state = await Uploads.GetStateAsync(owner, upload.UploadId, default);
        Assert.Equal("rejected", state.Status);
        Assert.Null(state.AttachmentId);
        Assert.Equal(404, (await Assert.ThrowsAsync<AppFault>(() => Uploads.GetAccessAsync(owner, upload.UploadId, default))).Status);
    }

    private NoticeBroadcastService Broadcast => new(_ports, _ports, _ports, _ports, new FixedClock());

    [Fact]
    public async Task BroadcastRejectsChangedSameCountAudienceAndDeniesForeignPreview()
    {
        var staff = Actor(_owner, "control", "eng-02.previewNotification", "eng-02.sendNotification");
        var ids = new[] { Guid.NewGuid(), Guid.NewGuid() };
        _ports.AudienceIds = ids;
        var preview = await Broadcast.PreviewAsync(staff, new NoticeInput("Title", "Body", "riders"), default);
        Assert.Equal(2, preview.RecipientCount);
        var request = new NoticeConfirmation(preview.Id);
        Assert.Equal(404, (await Assert.ThrowsAsync<AppFault>(() => Broadcast.ConfirmAsync(
            Actor(Guid.NewGuid(), "control", "eng-02.sendNotification"), request, "broadcast-other-001", default))).Status);
        _ports.AudienceIds = [ids[0], Guid.NewGuid()];
        Assert.Equal(409, (await Assert.ThrowsAsync<AppFault>(() => Broadcast.ConfirmAsync(staff, request, "broadcast-changed-001", default))).Status);
        Assert.Empty(_ports.Publications);
        _ports.AudienceIds = ids.Reverse().ToArray();
        var receipt = await Broadcast.ConfirmAsync(staff, request, "broadcast-confirm-001", default);
        Assert.Equal(preview.Id, receipt.Id);
        Assert.Equal(preview.Id, Assert.Single(_ports.Publications));
        Assert.Equal(409, (await Assert.ThrowsAsync<AppFault>(() => Broadcast.ConfirmAsync(staff, request, "broadcast-repeat-001", default))).Status);
    }

    [Fact]
    public async Task BroadcastRequiresExplicitAudienceAuthorityBeyondPermission()
    {
        var staff = Actor(_owner, "control", "eng-02.previewNotification");
        Assert.Equal(403, (await Assert.ThrowsAsync<AppFault>(() => Broadcast.PreviewAsync(staff,
            new NoticeInput("Title", "Body", "all"), default))).Status);
        Assert.Empty(_ports.Drafts);
    }

    [Fact]
    public async Task SummaryUsesConfiguredLocalWeekAndDeniesMissingScope()
    {
        var staff = Actor(_owner, "control", "eng-02.getSupportSummary");
        var options = new SupportInformationOptions("Asia/Aden", DayOfWeek.Sunday, null, null);
        var service = new SupportInformationService(_ports, options, new FixedClock());
        Assert.Equal(403, (await Assert.ThrowsAsync<AppFault>(() => service.SummaryAsync(staff, default))).Status);
        _ports.SummaryCount = 3;
        Assert.Equal(3, (await service.SummaryAsync(staff, default)).ClosedThisWeek);
        var local = TimeZoneInfo.ConvertTime(Now, TimeZoneInfo.FindSystemTimeZoneById("Asia/Aden"));
        var expected = new DateTimeOffset(local.Date.AddDays(-(int)local.DayOfWeek), TimeSpan.FromHours(3)).ToUniversalTime();
        Assert.Equal(expected, _ports.SummaryFrom);
        Assert.Equal(Now, _ports.SummaryThrough);
        Assert.Equal(403, (await Assert.ThrowsAsync<AppFault>(() => service.SummaryAsync(Actor(_owner), default))).Status);
    }

    [Fact]
    public async Task ContactReturnsOnlyExplicitPublicConfiguration()
    {
        var actor = Actor(_owner);
        var options = new SupportInformationOptions("Asia/Aden", DayOfWeek.Sunday, null, null);
        Assert.Equal(404, (await Assert.ThrowsAsync<AppFault>(() => new SupportInformationService(_ports, options, new FixedClock()).ContactAsync(actor, default))).Status);
        var configured = options with { Uri = "https://support.example.invalid/contact" };
        var service = new SupportInformationService(_ports, configured, new FixedClock());
        Assert.Equal(configured.Uri, (await service.ContactAsync(actor, default)).Uri);
        Assert.Equal(403, (await Assert.ThrowsAsync<AppFault>(() => service.ContactAsync(Actor(_owner, "control"), default))).Status);
        await Assert.ThrowsAsync<InvalidOperationException>(() => new SupportInformationService(_ports, options with { Uri = "javascript:alert(1)" }, new FixedClock()).ContactAsync(actor, default));
    }

    [Fact]
    public async Task AdministrativeUpdateRequiresAssignmentScopeVersionAndSeparateMessagePermission()
    {
        var ticket = await Create();
        var staffId = Guid.NewGuid();
        var staff = Actor(staffId, "control", "eng-02.updateTicket");
        var request = new TicketUpdate("inProgress", staffId);
        Assert.Equal(404, (await Assert.ThrowsAsync<AppFault>(() => Tickets.UpdateAsync(staff, ticket.Id, request, 1, default))).Status);
        _ports.ControlScope = true;
        Assert.Equal(403, (await Assert.ThrowsAsync<AppFault>(() => Tickets.UpdateAsync(staff, ticket.Id, request, 1, default))).Status);
        _ports.AssignmentScope = true;
        var assigned = await Tickets.UpdateAsync(staff, ticket.Id, request, 1, default);
        Assert.Equal(2, assigned.Version);
        Assert.Equal(staffId, assigned.AssignedStaffId);
        Assert.Equal(412, (await Assert.ThrowsAsync<AppFault>(() => Tickets.UpdateAsync(staff, ticket.Id, request, 1, default))).Status);
        Assert.Equal(403, (await Assert.ThrowsAsync<AppFault>(() => Tickets.UpdateAsync(staff, ticket.Id,
            new TicketUpdate("inProgress", Message: "Reply"), 2, default))).Status);
        Assert.Equal(403, (await Assert.ThrowsAsync<AppFault>(() => Tickets.UpdateAsync(staff, ticket.Id,
            new TicketUpdate("closed", Message: "Resolved"), 2, default))).Status);
        var authorized = Actor(staffId, "control", "eng-02.updateTicket", "eng-02.addTicketMessage", "eng-02.closeTicket");
        var closed = await Tickets.UpdateAsync(authorized, ticket.Id, new TicketUpdate("closed", Message: "Resolved"), 2, default);
        Assert.Equal("closed", closed.Status);
        Assert.Equal(3, closed.Version);
        Assert.Equal("Resolved", closed.Messages[^1].Body);
        Assert.Single(_ports.Notices);
    }

    private sealed class Ports : ISupportRepository, ISupportResourcePolicy, IIdempotentCommand, IUnitOfWork, ISupportNoticeStore, IAttachmentUploadStore, IPrivateAttachmentStorage, INoticeBroadcastStore, INoticeAudienceAuthority, ISupportSummaryReader
    {
        public int? SummaryCount { get; set; }
        public DateTimeOffset SummaryFrom { get; private set; }
        public DateTimeOffset SummaryThrough { get; private set; }
        public Task<int?> CountAssignedClosedAsync(AuthenticatedActor actor, DateTimeOffset from, DateTimeOffset through, CancellationToken ct)
        {
            SummaryFrom = from;
            SummaryThrough = through;
            return Task.FromResult(SummaryCount);
        }
        public IReadOnlyCollection<Guid>? AudienceIds { get; set; }
        public List<NoticeDraft> Drafts { get; } = [];
        public List<Guid> Publications { get; } = [];
        public Task<IReadOnlyCollection<Guid>?> ResolveAsync(AuthenticatedActor actor, string operation,
            string audience, Guid? cityId, CancellationToken ct) => Task.FromResult(AudienceIds);
        public void Add(NoticeDraft draft) => Drafts.Add(draft);
        Task<NoticeDraft?> INoticeBroadcastStore.FindAsync(Guid id, bool forUpdate, CancellationToken ct) =>
            Task.FromResult(Drafts.SingleOrDefault(d => d.Id == id));
        public void StagePublication(NoticeDraft draft, IReadOnlyCollection<Guid> recipients, DateTimeOffset now) => Publications.Add(draft.Id);
        public List<SupportAttachment> UploadRows { get; } = [];
        public List<Guid> VerificationRequests { get; } = [];
        public bool UnsafeStorage { get; set; }
        public bool ScanClean { get; set; } = true;
        public string? LastReadVersion { get; private set; }
        public Task<SupportAttachment?> FindAsync(Guid id, bool forUpdate, CancellationToken ct) =>
            Task.FromResult(UploadRows.SingleOrDefault(a => a.Id == id));
        public void Add(SupportAttachment attachment) => UploadRows.Add(attachment);
        public void StageVerification(SupportAttachment attachment, DateTimeOffset now) => VerificationRequests.Add(attachment.Id);
        public Task<UploadTicket> SignPutAsync(SupportAttachment a, CancellationToken ct) => Task.FromResult(new UploadTicket(
            a.Id, UnsafeStorage ? "http://storage.invalid/upload" : "https://storage.invalid/upload", a.ExpiresAt, "PUT", a.ContentType, []));
        public Task<AttachmentAccess> SignReadAsync(Guid id, string objectVersion, DateTimeOffset expiresAt, CancellationToken ct)
        {
            LastReadVersion = objectVersion;
            return Task.FromResult(new AttachmentAccess("https://storage.invalid/read", expiresAt));
        }
        public Task DeleteAsync(Guid id, string? objectVersion, CancellationToken ct) => Task.CompletedTask;
        public Task<AttachmentVerificationEvidence> InspectAndScanAsync(Guid id, CancellationToken ct) =>
            Task.FromResult(new AttachmentVerificationEvidence("immutable-v1", 100, "application/pdf", new string('a', 64), ScanClean));
        public List<SupportTicket> Tickets { get; } = [];
        public List<RecipientNotice> Notices { get; } = [];
        public bool ControlScope { get; set; }
        public SupportNoticePreferences? Preferences { get; set; } = new("ar", false);
        public List<bool> PushRequests { get; } = [];
        public Task<SupportNoticePreferences?> GetActivePreferencesAsync(Guid recipientId, CancellationToken ct) => Task.FromResult(Preferences);
        public Task<IReadOnlyList<Guid>> GetTicketStaffAsync(SupportTicket ticket, CancellationToken ct) => Task.FromResult<IReadOnlyList<Guid>>([]);
        public void Stage(RecipientNotice notice, bool requestPush) { Notices.Add(notice); PushRequests.Add(requestPush); }
        public Task<SupportTicket?> GetTicketAsync(Guid id, bool forUpdate, CancellationToken ct) =>
            Task.FromResult(Tickets.SingleOrDefault(t => t.Id == id));
        public void AddTicket(SupportTicket ticket) => Tickets.Add(ticket);
        public Task<IReadOnlyList<SupportTicket>> ListTicketsAsync(Guid actorId, TicketRequesterRole? role, Guid? after, int take, CancellationToken ct, TicketStatus? status = null, Guid? requesterId = null) =>
            Task.FromResult<IReadOnlyList<SupportTicket>>(Tickets.Where(t => role is { } r
                ? t.RequesterId == actorId && t.RequesterRole == r : t.AssignedStaffId == actorId)
                .Where(t => after is null || t.Id.CompareTo(after.Value) > 0).OrderBy(t => t.Id).Take(take).ToArray());
        public Task<RecipientNotice?> GetNoticeAsync(Guid actor, Guid id, CancellationToken ct) =>
            Task.FromResult(Notices.SingleOrDefault(n => n.RecipientId == actor && n.Id == id));
        public Task<IReadOnlyList<RecipientNotice>> ListNoticesAsync(Guid actor, Guid? after,
            int take, CancellationToken ct) => Task.FromResult<IReadOnlyList<RecipientNotice>>(
                Notices.Where(n => n.RecipientId == actor).OrderBy(n => n.Id)
                    .Where(n => after is null || n.Id.CompareTo(after.Value) > 0).Take(take).ToArray());
        public Task<bool> CanAccessTicketAsync(AuthenticatedActor actor, SupportTicket ticket,
            string operation, CancellationToken ct) => Task.FromResult(ControlScope);
        public bool AssignmentScope { get; set; }
        public Task<bool> CanChangeAssignmentAsync(AuthenticatedActor actor, SupportTicket ticket, Guid? targetStaffId, CancellationToken ct) => Task.FromResult(AssignmentScope);
        public Task<bool> CanLinkTripAsync(AuthenticatedActor actor, Guid tripId, CancellationToken ct) =>
            Task.FromResult(false);
        public Task<IReadOnlyList<Attachment>> AuthorizeAttachmentsAsync(AuthenticatedActor actor,
            IReadOnlyList<Guid> ids, CancellationToken ct) => Task.FromResult<IReadOnlyList<Attachment>>([]);
        public Task LinkAttachmentsAsync(AuthenticatedActor actor, Guid ticketId, IReadOnlyList<Guid> ids, CancellationToken ct) => Task.CompletedTask;
        public Task<IReadOnlyList<Attachment>> ReadTicketAttachmentsAsync(AuthenticatedActor actor,
            SupportTicket ticket, IReadOnlyList<Guid> ids, string operation, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<Attachment>>([]);
        public Task<T> ExecuteAsync<T>(Guid actor, string operation, string key, object payload,
            string resourceLock, Func<Task<T>> execute, CancellationToken ct) => execute();
        public Task<IWorkTransaction> BeginAsync(string lockKey, CancellationToken ct) =>
            Task.FromResult<IWorkTransaction>(new Transaction());
        public Task SaveAsync(CancellationToken ct) => Task.CompletedTask;
        private sealed class Transaction : IWorkTransaction
        {
            public Task CommitAsync(CancellationToken ct) => Task.CompletedTask;
            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }
    }
}
