namespace Nuqla.Domain.Trips;

/// <summary>Immutable actor-, trip-, reason-, revision- and policy-bound
/// authorization quote for explicitly approved free pre-start cancellation.</summary>
public sealed class TripCancellationQuote
{
    private TripCancellationQuote() { }
    public Guid Id { get; private set; }
    public Guid TripId { get; private set; }
    public long TripVersion { get; private set; }
    public Guid ActorId { get; private set; }
    public string ActorRole { get; private set; } = "";
    public string ReasonCode { get; private set; } = "";
    public Guid PolicyId { get; private set; }
    public long PolicyVersion { get; private set; }
    public DateTimeOffset IssuedAt { get; private set; }
    public DateTimeOffset ExpiresAt { get; private set; }

    public TripCancellationQuote(Guid id,TripLifecycle trip,Guid actor,string role,string reason,
        Guid policy,long policyVersion,DateTimeOffset at,TimeSpan lifetime)
    {
        ArgumentNullException.ThrowIfNull(trip);
        if(id==Guid.Empty || actor==Guid.Empty || policy==Guid.Empty || policyVersion<1 ||
            role is not ("rider" or "captain" or "control") ||
            (role=="rider" && actor!=trip.RiderId) || (role=="captain" && actor!=trip.CaptainId) ||
            string.IsNullOrWhiteSpace(reason)||reason.Length>128||reason.Any(char.IsControl)||
            !trip.CanCancelBeforeStart || lifetime<TimeSpan.FromSeconds(1))
            throw new ArgumentException("Invalid pre-start cancellation quote.");
        Id=id;TripId=trip.Id;TripVersion=trip.Version;ActorId=actor;ActorRole=role;ReasonCode=reason;
        PolicyId=policy;PolicyVersion=policyVersion;
        IssuedAt=Persist(at);ExpiresAt=Persist(at.Add(lifetime));
        if(IssuedAt<trip.UpdatedAt)throw new ArgumentException("Cancellation predates trip state.");
    }
    public bool Allows(TripLifecycle trip,Guid actor,string role,string reason,Guid policy,long policyVersion,DateTimeOffset now)=>
        TripId==trip.Id && TripVersion==trip.Version && trip.CanCancelBeforeStart &&
        ActorId==actor && ActorRole==role && ReasonCode==reason && PolicyId==policy &&
        PolicyVersion==policyVersion && now>=IssuedAt && now<ExpiresAt;
    private static DateTimeOffset Persist(DateTimeOffset at)=>new(at.UtcTicks-at.UtcTicks%10,TimeSpan.Zero);
}
