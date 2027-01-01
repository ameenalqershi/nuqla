using System.Collections.ObjectModel;
using Nuqla.Domain.Common;

namespace Nuqla.Domain.Support;

public enum TicketStatus { Open, InProgress, Closed }
public enum TicketRequesterRole { Rider, Captain }

public sealed record TicketMessage(Guid Id, Guid SenderId, string Body,
    DateTimeOffset CreatedAt, IReadOnlyList<Guid> AttachmentIds);

/// <summary>Support ticket invariants. The application must authenticate the actor,
/// verify operation-specific control permissions and resource scope, and authorize
/// any linked trip or attachment before invoking mutations.</summary>
public sealed class SupportTicket
{
    private SupportTicket() { }
    /// <summary>Handled before every other ticket.</summary>
    public const string SafetyCategory = "safety";
    private List<TicketMessage> _messages = [];

    public SupportTicket(Guid requesterId, TicketRequesterRole requesterRole, string subject,
        string category, string message, DateTimeOffset now, Guid? tripId = null,
        IEnumerable<Guid>? attachmentIds = null)
    {
        RequireId(requesterId);
        if (!Enum.IsDefined(requesterRole)) throw new ArgumentOutOfRangeException(nameof(requesterRole));
        if (tripId == Guid.Empty) throw new ArgumentException("Invalid trip identifier.");
        Id = Guid.NewGuid();
        RequesterId = requesterId;
        RequesterRole = requesterRole;
        Subject = RequireText(subject, 200);
        Category = RequireText(category, 100);
        TripId = tripId;
        CreatedAt = now.ToUniversalTime();
        ChangedAt = Stored(now);
        _messages.Add(CreateMessage(requesterId, message, now, attachmentIds));
    }

    public Guid Id { get; private set; }
    public Guid RequesterId { get; private set; }
    public TicketRequesterRole RequesterRole { get; private set; }
    public string Subject { get; private set; } = null!;
    public string Category { get; private set; } = null!;
    public Guid? TripId { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    /// <summary>When the ticket last changed: a message, an assignment or its closing. Nothing after it may be dated before it.</summary>
    public DateTimeOffset ChangedAt { get; private set; }
    public TicketStatus Status { get; private set; } = TicketStatus.Open;
    public Guid? AssignedStaffId { get; private set; }
    public DateTimeOffset? ClosedAt { get; private set; }
    public string? ClosureReason { get; private set; }
    public long Version { get; private set; } = 1;
    public ReadOnlyCollection<TicketMessage> Messages => _messages.AsReadOnly();

    // Staff scope and operation-specific permission are supplied by trusted application policy,
    // never by a transport DTO or caller-controlled role field.
    public bool CanRead(Guid actorId, bool authorizedControlScope) =>
        actorId != Guid.Empty && (actorId == RequesterId || authorizedControlScope);

    public void AddMessage(Guid actorId, bool authorizedControlScope, string body,
        DateTimeOffset now, long expectedVersion, IEnumerable<Guid>? attachmentIds = null)
    {
        if (!CanRead(actorId, authorizedControlScope))
            throw new UnauthorizedAccessException("Ticket resource scope denied.");
        EnsureMutable(expectedVersion, now);
        var message = CreateMessage(actorId, body, now, attachmentIds);
        _messages.Add(message);
        Changed(now);
    }

    public void Assign(Guid staffActorId, bool authorizedControlScope, Guid assignedStaffId,
        long expectedVersion, DateTimeOffset now)
    {
        EnsureControl(staffActorId, authorizedControlScope);
        EnsureMutable(expectedVersion, now);
        RequireId(assignedStaffId);
        if (AssignedStaffId == assignedStaffId && Status == TicketStatus.InProgress) return;
        AssignedStaffId = assignedStaffId;
        Status = TicketStatus.InProgress;
        Changed(now);
    }

    public void Close(Guid staffActorId, bool authorizedControlScope, string reason,
        long expectedVersion, DateTimeOffset now)
    {
        EnsureControl(staffActorId, authorizedControlScope);
        EnsureMutable(expectedVersion, now);
        var validatedReason = RequireText(reason, 2000);
        ClosureReason = validatedReason;
        ClosedAt = now.ToUniversalTime();
        Status = TicketStatus.Closed;
        Changed(now);
    }

    /// <summary>One versioned administrative change. Authority for the transition,
    /// assignment and closure must be checked before calling this method.</summary>
    public void Update(Guid staffActorId, bool authorizedControlScope, TicketStatus status,
        Guid? assignedStaffId, string? message, DateTimeOffset now, long expectedVersion,
        IEnumerable<Guid>? attachmentIds = null)
    {
        EnsureControl(staffActorId, authorizedControlScope);
        EnsureMutable(expectedVersion, now);
        if (!Enum.IsDefined(status) || assignedStaffId == Guid.Empty ||
            (status == TicketStatus.Open && assignedStaffId is not null) ||
            (status == TicketStatus.InProgress && assignedStaffId is null) ||
            (status == TicketStatus.Closed && assignedStaffId != AssignedStaffId))
            throw new ArgumentException("Invalid ticket transition.");
        var ids = attachmentIds?.Take(21).ToArray() ?? [];
        if (message is null && ids.Length != 0) throw new ArgumentException("Attachments require a message.");
        var reply = message is null ? null : CreateMessage(staffActorId, message, now, ids);
        // PUT has no dedicated reason property; closure requires an explicit message
        // as the reason. The separate close operation remains available.
        var reason = status == TicketStatus.Closed ? RequireText(message ?? "", 2000) : null;
        if (Status == status && AssignedStaffId == assignedStaffId && reply is null) return;
        Status = status;
        AssignedStaffId = assignedStaffId;
        if (reply is not null) _messages.Add(reply);
        if (status == TicketStatus.Closed)
        {
            ClosedAt = now.ToUniversalTime();
            ClosureReason = reason;
        }
        Changed(now);
    }

    private void EnsureControl(Guid actorId, bool authorizedControlScope)
    {
        if (actorId == Guid.Empty || !authorizedControlScope)
            throw new UnauthorizedAccessException("Control permission and resource scope required.");
    }

    private void EnsureMutable(long expectedVersion, DateTimeOffset now)
    {
        if (Version != expectedVersion) throw new InvalidOperationException("version_conflict");
        if (Status == TicketStatus.Closed) throw new InvalidOperationException("state_conflict");
        if (Stored(now) < ChangedAt) throw new ArgumentException("Timestamp precedes the last change.");
    }

    private void Changed(DateTimeOffset now)
    {
        ChangedAt = Stored(now);
        Version++;
    }

    // PostgreSQL keeps microseconds; the same time must still compare as the same after a reload.
    private static DateTimeOffset Stored(DateTimeOffset at) => new(at.UtcTicks - at.UtcTicks % 10, TimeSpan.Zero);

    private static TicketMessage CreateMessage(Guid actorId, string body, DateTimeOffset now,
        IEnumerable<Guid>? attachmentIds)
    {
        RequireId(actorId);
        var text = RequireText(body, 10000);
        var ids = attachmentIds?.Take(21).ToArray() ?? [];
        if (ids.Length > 20 || ids.Any(id => id == Guid.Empty) || ids.Distinct().Count() != ids.Length)
            throw new ArgumentException("Invalid attachment identifiers.");
        return new TicketMessage(Guid.NewGuid(), actorId, text, now.ToUniversalTime(),
            Array.AsReadOnly(ids));
    }

    private static string RequireText(string value, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Trim().Length > maxLength || !StoredText.Fits(value))
            throw new ArgumentException("Invalid ticket text.");
        return value.Trim();
    }

    private static void RequireId(Guid id)
    {
        if (id == Guid.Empty) throw new ArgumentException("Identifier is required.");
    }
}
