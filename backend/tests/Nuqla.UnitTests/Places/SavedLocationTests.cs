using Nuqla.Domain.Places;

public sealed class SavedLocationTests
{
    private static SavedLocation Create(Guid? owner = null, Guid? address = null,
        string kind = "home", string label = " المنزل ", double latitude = 15.33,
        double longitude = 44.2) =>
        new(owner ?? Guid.NewGuid(), label, kind, address ?? Guid.NewGuid(),
            " صنعاء ", " شارع حدة ", latitude, longitude);

    [Theory]
    [InlineData("home")]
    [InlineData("work")]
    [InlineData("other")]
    public void ValidKindsPreserveIdentityAndNormalizeLabels(string kind)
    {
        var owner = Guid.NewGuid(); var address = Guid.NewGuid();
        var place = Create(owner, address, kind);
        Assert.NotEqual(Guid.Empty, place.Id);
        Assert.Equal(owner, place.ActorId);
        Assert.Equal(address, place.AddressId);
        Assert.Equal(kind, place.Kind);
        Assert.Equal("المنزل", place.Label);
        Assert.Equal("صنعاء", place.AddressLabel);
        Assert.Equal("شارع حدة", place.FormattedAddress);
        Assert.Equal(1, place.Version);
    }

    [Fact]
    public void EmptyOwnerAndAddressCannotCreatePlace()
    {
        Assert.Throws<ArgumentException>(() => Create(owner: Guid.Empty));
        Assert.Throws<ArgumentException>(() => Create(address: Guid.Empty));
    }

    [Theory]
    [InlineData(double.NaN, 44.2)]
    [InlineData(double.PositiveInfinity, 44.2)]
    [InlineData(90.1, 44.2)]
    [InlineData(-90.1, 44.2)]
    [InlineData(15.33, 180.1)]
    [InlineData(15.33, -180.1)]
    public void InvalidCoordinatesAreRejected(double latitude, double longitude) =>
        Assert.Throws<ArgumentException>(() => Create(latitude: latitude, longitude: longitude));

    [Theory]
    [InlineData("")]
    [InlineData("HOME")]
    [InlineData("office")]
    public void UnsupportedKindsAreRejected(string kind) =>
        Assert.Throws<ArgumentException>(() => Create(kind: kind));

    [Fact]
    public void InvalidUpdateDoesNotMutateAnyFieldOrAdvanceVersion()
    {
        var place = Create();
        var snapshot = (place.Id, place.ActorId, place.Label, place.Kind, place.AddressId,
            place.AddressLabel, place.FormattedAddress, place.Latitude, place.Longitude, place.Version);
        Assert.Throws<ArgumentException>(() => place.Update("new", "work", Guid.Empty, "A", "B", 1, 2));
        Assert.Throws<ArgumentException>(() => place.Update(null!, "work", Guid.NewGuid(), "A", "B", 1, 2));
        Assert.Throws<ArgumentException>(() => place.Update("new", "work", Guid.NewGuid(), null!, "B", 1, 2));
        Assert.Throws<ArgumentException>(() => place.Update("new", "work", Guid.NewGuid(), "A", null!, 1, 2));
        Assert.Equal(snapshot, (place.Id, place.ActorId, place.Label, place.Kind, place.AddressId,
            place.AddressLabel, place.FormattedAddress, place.Latitude, place.Longitude, place.Version));
        var newAddress = Guid.NewGuid();
        place.Update(" العمل ", "work", newAddress, "عدن", "عدن، اليمن", 12.8, 45.0);
        Assert.Equal(snapshot.Id, place.Id);
        Assert.Equal(snapshot.ActorId, place.ActorId);
        Assert.Equal(newAddress, place.AddressId);
        Assert.Equal("العمل", place.Label);
        Assert.Equal(2, place.Version);
    }
}
