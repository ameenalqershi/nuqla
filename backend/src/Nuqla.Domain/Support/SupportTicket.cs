using System.Collections.ObjectModel;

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
        _messages.Add(CreateMessage(requesterId, message, now, attachmentIds));
    }

    public Guid Id { get; private set; }
    public Guid RequesterId { get; private set; }
    public TicketRequesterRole RequesterRole { get; private set; }
    public string Subject { get; private set; } = null!;
    public string Category { get; private set; } = null!;
    public Guid? TripId { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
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
        Version++;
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
        Version++;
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
        Version++;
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
        if (now < _messages[^1].CreatedAt) throw new ArgumentException("Timestamp precedes last message.");
    }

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
        if (string.IsNullOrWhiteSpace(value) || value.Trim().Length > maxLength)
            throw new ArgumentException("Invalid ticket text.");
        return value.Trim();
    }

    private static void RequireId(Guid id)
    {
        if (id == Guid.Empty) throw new ArgumentException("Identifier is required.");
    }
}
