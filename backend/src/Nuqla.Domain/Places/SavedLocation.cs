using Nuqla.Domain.Common;

namespace Nuqla.Domain.Places;

public sealed class SavedLocation
{
    private SavedLocation() { }
    public SavedLocation(Guid actorId, string label, string kind, Guid addressId, string addressLabel,
        string formattedAddress, double latitude, double longitude)
    {
        if (actorId == Guid.Empty) throw new ArgumentException("Invalid owner", nameof(actorId));
        Id = Guid.NewGuid(); ActorId = actorId;
        Set(label, kind, addressId, addressLabel, formattedAddress, latitude, longitude);
    }
    public Guid Id { get; private set; }
    public Guid ActorId { get; private set; }
    public string Label { get; private set; } = "";
    public string Kind { get; private set; } = "";
    public Guid AddressId { get; private set; }
    public string AddressLabel { get; private set; } = "";
    public string FormattedAddress { get; private set; } = "";
    public double Latitude { get; private set; }
    public double Longitude { get; private set; }
    public long Version { get; private set; } = 1;

    public void Update(string label, string kind, Guid addressId, string addressLabel,
        string formattedAddress, double latitude, double longitude)
    {
        Set(label, kind, addressId, addressLabel, formattedAddress, latitude, longitude);
        Version++;
    }
    private void Set(string label, string kind, Guid addressId, string addressLabel,
        string formattedAddress, double latitude, double longitude)
    {
        if (addressId == Guid.Empty || label is null || addressLabel is null || formattedAddress is null ||
            label.Trim().Length is < 1 or > 100 || addressLabel.Trim().Length is < 1 or > 200 ||
            formattedAddress.Trim().Length is < 1 or > 500 || kind is not ("home" or "work" or "other") ||
            !double.IsFinite(latitude) || !double.IsFinite(longitude) || latitude is < -90 or > 90 || longitude is < -180 or > 180 ||
            !StoredText.Fits(label) || !StoredText.Fits(addressLabel) || !StoredText.Fits(formattedAddress))
            throw new ArgumentException("Invalid saved location");
        Label = label.Trim(); Kind = kind; AddressId = addressId; AddressLabel = addressLabel.Trim();
        FormattedAddress = formattedAddress.Trim(); Latitude = latitude; Longitude = longitude;
    }
}
