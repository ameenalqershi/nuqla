using Nuqla.Domain.Common;

namespace Nuqla.Domain.Identity;

/// <summary>A person's own request to delete their account. Signing in again before it
/// is due withdraws it; afterwards the personal details are erased for good.</summary>
public sealed class AccountDeletion
{
    public static readonly TimeSpan Waiting = TimeSpan.FromDays(30);
    private AccountDeletion() { }
    public AccountDeletion(Guid id, Guid actorId, string? reasonCode, string? notes, DateTimeOffset now)
    {
        if (id == Guid.Empty || actorId == Guid.Empty || reasonCode is { Length: 0 or > 40 } || notes is { Length: > 1000 } ||
            !StoredText.Fits(reasonCode) || !StoredText.Fits(notes)) throw new ArgumentException("Invalid deletion request.");
        Id = id; ActorId = actorId; ReasonCode = reasonCode; Notes = notes; RequestedAt = now.ToUniversalTime(); DueAt = RequestedAt + Waiting;
    }
    public Guid Id { get; private set; }
    public Guid ActorId { get; private set; }
    public string? ReasonCode { get; private set; }
    public string? Notes { get; private set; }
    public DateTimeOffset RequestedAt { get; private set; }
    public DateTimeOffset DueAt { get; private set; }
    public DateTimeOffset? ErasedAt { get; private set; }
    /// <summary>Once, and only after the waiting time: the first erasure time is the one kept.</summary>
    public void Erased(DateTimeOffset now)
    {
        if (ErasedAt is not null) throw new InvalidOperationException("The account was already erased.");
        if (now < DueAt) throw new InvalidOperationException("The waiting time has not ended.");
        ErasedAt = now.ToUniversalTime(); Notes = null;
    }
}
