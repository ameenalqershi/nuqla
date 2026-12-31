using Nuqla.Domain.Common;

namespace Nuqla.Domain.Trips;

/// <summary>Immutable participant feedback, not a financial transaction.</summary>
public sealed class TripParticipantRating
{
    private TripParticipantRating() { }
    public Guid Id { get; private set; }
    public Guid TripId { get; private set; }
    public Guid ActorId { get; private set; }
    public Guid RecipientId { get; private set; }
    public string ActorRole { get; private set; } = null!;
    public int Score { get; private set; }
    public string? Comment { get; private set; }
    public string KeyHash { get; private set; } = null!;
    public DateTimeOffset CreatedAt { get; private set; }

    public TripParticipantRating(TripLifecycle trip,Guid actor,string role,int score,string? comment,
        string keyHash,DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(trip);
        if(trip.Status!=TripLifecycleStatus.Completed || trip.CompletedAt is not {} completed ||
           trip.CaptainId is not {} captain || actor==Guid.Empty || captain==trip.RiderId ||
           (role=="rider"? actor!=trip.RiderId : role!="captain" || actor!=captain) ||
           now<completed || score is <1 or >5 || comment?.Length>1000 ||
           (comment is not null && (string.IsNullOrWhiteSpace(comment)||!StoredText.Fits(comment))) ||
           !System.Text.RegularExpressions.Regex.IsMatch(keyHash,@"\A[0-9a-f]{64}\z"))
            throw new ArgumentException("Invalid participant rating.");
        Id=Guid.NewGuid();TripId=trip.Id;ActorId=actor;ActorRole=role;
        RecipientId=role=="rider"?captain:trip.RiderId;
        Score=score;Comment=comment;KeyHash=keyHash;CreatedAt=now;
    }
}
