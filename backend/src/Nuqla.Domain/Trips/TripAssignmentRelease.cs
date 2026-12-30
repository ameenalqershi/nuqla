using Nuqla.Domain.Dispatch;
using Nuqla.Domain.Common;

namespace Nuqla.Domain.Trips;

/// <summary>Append-only provenance of a released assignment and its requested
/// replacement offer. It records an operational decision, not fault or consent.</summary>
public sealed class TripAssignmentRelease
{
    private TripAssignmentRelease() { }
    public Guid PreviousOfferId {get;private set;}
    public Guid TripId {get;private set;}
    public Guid PreviousCaptainId {get;private set;}
    public Guid TargetCaptainId {get;private set;}
    public Guid TargetOfferId {get;private set;}
    public Guid OperatorId {get;private set;}
    public Guid PolicyId {get;private set;}
    public long PolicyVersion {get;private set;}
    public long ReleasedVersion {get;private set;}
    public DateTimeOffset AssignedAt {get;private set;}
    public DateTimeOffset ReleasedAt {get;private set;}
    public DateTimeOffset TargetExpiresAt {get;private set;}
    public string ReasonCode {get;private set;}="";
    public string? Notes {get;private set;}

    public TripAssignmentRelease(TripLifecycle trip,TripAssignmentPresentation previous,
        DispatchOffer next,Guid actor,Guid policy,long policyVersion,string reason,string? notes)
    {
        if(trip.Status!=TripLifecycleStatus.Searching||trip.CaptainId!=null||
            previous.TripId!=trip.Id||next.TripId!=trip.Id||next.TripVersion!=trip.Version||
            next.State!=DispatchOfferState.Pending||next.CaptainId==previous.CaptainId||
            next.CaptainId==trip.RiderId||next.IssuedAt!=trip.UpdatedAt||
            previous.AssignedAt>trip.UpdatedAt||actor==Guid.Empty||policy==Guid.Empty||
            policyVersion<1||string.IsNullOrWhiteSpace(reason)||reason.Length>128||
            notes?.Length>500||!StoredText.Fits(reason)||!StoredText.Fits(notes))throw new ArgumentException("Invalid release evidence.");
        PreviousOfferId=previous.OfferId;TripId=trip.Id;PreviousCaptainId=previous.CaptainId;
        TargetCaptainId=next.CaptainId;TargetOfferId=next.Id;OperatorId=actor;
        PolicyId=policy;PolicyVersion=policyVersion;ReleasedVersion=trip.Version;
        AssignedAt=previous.AssignedAt;ReleasedAt=trip.UpdatedAt;TargetExpiresAt=next.ExpiresAt;
        ReasonCode=reason;Notes=notes;
    }
}
