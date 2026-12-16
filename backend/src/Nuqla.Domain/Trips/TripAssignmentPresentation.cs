using Nuqla.Domain.Dispatch;
using Nuqla.Domain.Fleet;
using Nuqla.Domain.Pricing;

namespace Nuqla.Domain.Trips;

/// <summary>Immutable public vehicle facts at the accepted assignment.
/// Never rebuild historical plates/models from a captain's current vehicle.</summary>
public sealed class TripAssignmentPresentation
{
    private TripAssignmentPresentation() { }
    public Guid TripId {get;private set;}
    public Guid OfferId {get;private set;}
    public Guid CaptainId {get;private set;}
    public Guid VehicleId {get;private set;}
    public long VehicleVersion {get;private set;}
    public long VehicleDetailsVersion {get;private set;}
    public Guid CategoryId {get;private set;}
    public string Make {get;private set;}="";
    public string Model {get;private set;}="";
    public string Color {get;private set;}="";
    public string Plate {get;private set;}="";
    public string CategoryName {get;private set;}="";
    public int Seats {get;private set;}
    public DateTimeOffset AssignedAt {get;private set;}

    public TripAssignmentPresentation(TripLifecycle trip,DispatchOffer offer,
        RegisteredVehicle vehicle,FareQuotePresentation presentation)
    {
        if(trip.Status!=TripLifecycleStatus.Assigned||trip.CaptainId!=offer.CaptainId||
            trip.OfferId!=offer.Id||offer.TripId!=trip.Id||offer.State!=DispatchOfferState.Accepted||
            offer.AssignedTripVersion!=trip.Version||vehicle.Id!=offer.VehicleId||
            vehicle.CaptainId!=offer.CaptainId||vehicle.CategoryId!=trip.CategoryId||
            vehicle.Approval!=VehicleApproval.Approved||vehicle.ApprovedCategoryVersion!=trip.CategoryVersion||
            vehicle.Seats<trip.Passengers||presentation.QuoteId!=trip.QuoteId||trip.AssignedAt is null)
            throw new InvalidOperationException("Verified assignment presentation required.");
        TripId=trip.Id;OfferId=offer.Id;CaptainId=offer.CaptainId;VehicleId=vehicle.Id;
        VehicleVersion=vehicle.Version;VehicleDetailsVersion=vehicle.DetailsVersion;CategoryId=vehicle.CategoryId;
        Make=vehicle.Make;Model=vehicle.Model;Color=vehicle.Color;Plate=vehicle.Plate;
        CategoryName=presentation.CategoryName;Seats=vehicle.Seats;AssignedAt=trip.AssignedAt.Value;
    }
}
