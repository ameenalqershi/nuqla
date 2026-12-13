using Nuqla.Domain.Fleet;

namespace Nuqla.UnitTests.Fleet;

public sealed class RegisteredVehicleTests
{
    private readonly FleetCategory category = new(Guid.NewGuid(), "Economy", 4, true, null);

    private RegisteredVehicle Register() =>
        new(Guid.NewGuid(), Guid.NewGuid(), category, "Make", "Model", "1234", "White", 4, 2020);

    [Fact]
    public void ApprovalRequiresCurrentDocumentsAndEnabledCategory()
    {
        var vehicle = Register();
        Assert.Equal(VehicleApproval.Pending, vehicle.Approval);
        Assert.Throws<InvalidOperationException>(() => vehicle.Review(1, true, category, false));
        Assert.Throws<InvalidOperationException>(() => vehicle.Review(1, true, new FleetCategory(Guid.NewGuid(), "Other", 4, true, null), true));
        Assert.Equal(1L, vehicle.Version);
        vehicle.Review(1, true, category, true);
        Assert.Equal(VehicleApproval.Approved, vehicle.Eligibility(category, true).Approval);
        Assert.Equal(VehicleApproval.Disabled, vehicle.Eligibility(category, false).Approval);
        Assert.Equal(VehicleApproval.Disabled, vehicle.Eligibility(null, true).Approval);
        category.Update(1, "Economy", 4, false, null);
        Assert.Equal(VehicleApproval.Disabled, vehicle.Eligibility(category, true).Approval);
    }

    [Fact]
    public void EditRevokesApprovalAndOldReviewCannotBeReplayed()
    {
        var vehicle = Register();
        vehicle.Review(1, true, category, true);
        vehicle.Update(2, category, "Make", "New Model", "9876", "Black", 4, 2021);
        Assert.Equal(VehicleApproval.Pending, vehicle.Approval);
        Assert.Equal("9876", vehicle.Plate);
        Assert.Equal(3L, vehicle.Version);
        Assert.Throws<InvalidOperationException>(() => vehicle.Review(1, true, category, true));
        Assert.False(vehicle.Eligibility(category, true).IsEligible(vehicle.CaptainId, category.Id, 4));
    }

    [Fact]
    public void InvalidEditDoesNotPartiallyChangeAnApprovedVehicle()
    {
        var vehicle = Register();
        vehicle.Review(1, true, category, true);
        Assert.Throws<ArgumentException>(() => vehicle.Update(2, category, "New Make", "New Model", "", "Black", 4, 2021));
        Assert.Equal("Make", vehicle.Make);
        Assert.Equal("1234", vehicle.Plate);
        Assert.Equal(VehicleApproval.Approved, vehicle.Approval);
        Assert.Equal(2L, vehicle.Version);
    }

    [Fact]
    public void CategoryCapacityChangeRevokesEffectiveEligibility()
    {
        var vehicle = Register();
        vehicle.Review(1, true, category, true);
        category.Update(1, "Economy", 5, true, "More seats");
        Assert.Equal(VehicleApproval.Disabled, vehicle.Eligibility(category, true).Approval);
        Assert.Throws<InvalidOperationException>(() => category.Update(1, "Stale", 4, true, null));
        Assert.Throws<ArgumentOutOfRangeException>(() => category.Update(2, "Invalid", 0, true, null));
        Assert.Equal(5, category.Seats);
        Assert.Equal(2L, category.Version);
    }

    [Fact]
    public void RejectCanBeResubmittedButCannotBeDirectlyApproved()
    {
        var vehicle = Register();
        vehicle.Review(1, false, category, false);
        Assert.Equal(VehicleApproval.Rejected, vehicle.Approval);
        Assert.Throws<InvalidOperationException>(() => vehicle.Review(2, true, category, true));
        vehicle.Update(2, category, "Make", "Model", "1234", "White", 4, 2020);
        vehicle.Review(3, true, category, true);
        Assert.Equal(VehicleApproval.Approved, vehicle.Approval);
    }

    [Theory]
    [InlineData(3, 2020)]
    [InlineData(4, 1899)]
    [InlineData(4, 2101)]
    public void InvalidRegistrationCannotEnterFleet(int seats, int year)
    {
        Assert.ThrowsAny<ArgumentException>(() => new RegisteredVehicle(Guid.NewGuid(), Guid.NewGuid(),
            category, "Make", "Model", "1234", "White", seats, year));
    }
}
