namespace Nuqla.Domain.Pricing;

public sealed record VerifiedFareAddress(Guid Id,string Label,string FormattedAddress,double Latitude,double Longitude);
public sealed record VerifiedFarePresentation(VerifiedFareAddress Pickup,VerifiedFareAddress Destination,
    string CategoryName,int PickupEtaMinSeconds,int PickupEtaMaxSeconds);

/// <summary>Immutable display evidence from canonical provider addresses and
/// the verified fleet/ETA resolver. Historical quotes without this evidence
/// cannot be projected as complete public Trip DTOs.</summary>
public sealed class FareQuotePresentation
{
    private FareQuotePresentation() { }
    public Guid QuoteId { get; private set; }
    public string PickupLabel { get; private set; } = "";
    public string PickupAddress { get; private set; } = "";
    public string DestinationLabel { get; private set; } = "";
    public string DestinationAddress { get; private set; } = "";
    public string CategoryName { get; private set; } = "";
    public int PickupEtaMinSeconds { get; private set; }
    public int PickupEtaMaxSeconds { get; private set; }

    public FareQuotePresentation(FareQuote quote,VerifiedFarePresentation facts)
    {
        ArgumentNullException.ThrowIfNull(quote);
        ArgumentNullException.ThrowIfNull(facts);
        if(quote.RouteEvidence is not {} route || quote.ConsumedBookingId is not null ||
            !Matches(facts.Pickup,quote.PickupId,route.PickupLatitude,route.PickupLongitude) ||
            !Matches(facts.Destination,quote.DestinationId,route.DestinationLatitude,route.DestinationLongitude) ||
            !Valid(facts.CategoryName,160) || facts.PickupEtaMinSeconds<=0 ||
            facts.PickupEtaMaxSeconds<facts.PickupEtaMinSeconds)
            throw new ArgumentException("Canonical verified quote presentation required.");
        QuoteId=quote.Id;
        PickupLabel=facts.Pickup.Label;PickupAddress=facts.Pickup.FormattedAddress;
        DestinationLabel=facts.Destination.Label;DestinationAddress=facts.Destination.FormattedAddress;
        CategoryName=facts.CategoryName;PickupEtaMinSeconds=facts.PickupEtaMinSeconds;
        PickupEtaMaxSeconds=facts.PickupEtaMaxSeconds;
    }
    private static bool Valid(string? text,int max)=>!string.IsNullOrWhiteSpace(text) &&
        text.Length<=max && !text.Any(char.IsControl);
    private static bool Matches(VerifiedFareAddress? address,Guid id,double lat,double lng)=>
        address is not null && address.Id==id && address.Latitude==lat && address.Longitude==lng &&
        Valid(address.Label,500) && Valid(address.FormattedAddress,500);
}
