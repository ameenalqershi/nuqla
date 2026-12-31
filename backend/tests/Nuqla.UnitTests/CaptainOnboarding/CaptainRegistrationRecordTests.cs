using Nuqla.Domain.CaptainOnboarding;

namespace Nuqla.UnitTests.CaptainOnboarding;

public sealed class CaptainRegistrationRecordTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 31, 20, 0, 0, TimeSpan.Zero);
    private static readonly string First = new('a', 64), Second = string.Concat(Enumerable.Repeat("09bf", 16));

    private static CaptainRegistrationRecord Declared()
    {
        var record = new CaptainRegistrationRecord(Guid.NewGuid(), Guid.NewGuid(), Now);
        record.DeclareIdentity("protected", First, Now.AddMinutes(1));
        return record;
    }

    private static void Unchanged(CaptainRegistrationRecord record) => Assert.Equal(("protected", First, Now.AddMinutes(1)),
        (record.ProtectedNationalNumber!, record.NationalNumberFingerprint!, record.IdentitySubmittedAt!.Value));

    [Theory]
    [InlineData("g")]
    [InlineData("A")]
    [InlineData("é")]
    public void AFingerprintHasOneSpelling(string character)
    {
        var record = Declared();
        foreach (var wrong in new[] { string.Concat(Enumerable.Repeat(character, 64)), new string('a', 63) + character, new('a', 63), new('a', 65), "", null! })
            Assert.Throws<ArgumentException>(() => record.DeclareIdentity("other", wrong, Now.AddMinutes(2)));
        Unchanged(record);
    }

    [Fact]
    public void AnIdentityThatCannotBeStoredKeepsTheEarlierOne()
    {
        var record = Declared();
        foreach (var wrong in new[] { "protected\0number", "\ud800", " ", new string('x', 1025) })
            Assert.Throws<ArgumentException>(() => record.DeclareIdentity(wrong, Second, Now.AddMinutes(2)));
        Unchanged(record);
        record.DeclareIdentity(new string('x', 1024), Second, Now.AddMinutes(1));
        Assert.Equal(Second, record.NationalNumberFingerprint);
    }

    [Fact]
    public void AnIdentityIsNeverOlderThanTheRegistrationOrTheOneBefore()
    {
        var record = new CaptainRegistrationRecord(Guid.NewGuid(), Guid.NewGuid(), Now);
        Assert.Throws<ArgumentException>(() => record.DeclareIdentity("protected", First, Now.AddTicks(-10)));
        Assert.Null(record.IdentitySubmittedAt);
        record = Declared();
        Assert.Throws<InvalidOperationException>(() => record.DeclareIdentity("other", Second, Now.AddSeconds(59)));
        Unchanged(record);
    }

    [Theory]
    [InlineData(0, 0, 1)]
    [InlineData(2, 0, 1)]
    [InlineData(2, 3, 1)]
    [InlineData(2, 1, 0)]
    public void AVehicleDecisionNamesRevisionsThatExist(long vehicle, long details, long category) => Assert.Throws<ArgumentException>(() =>
        new VehicleDecisionRecord(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), vehicle, details, category, true, null, Now));

    [Fact]
    public void AVehicleIsRefusedForAReasonThatCanBeRead()
    {
        VehicleDecisionRecord Decide(bool approved, string? reason) =>
            new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 1, 1, 1, approved, reason, Now);
        foreach (var wrong in new[] { null, "", " ", "blurred\0", new string('x', 501) }) Assert.Throws<ArgumentException>(() => Decide(false, wrong));
        Assert.Throws<ArgumentException>(() => Decide(true, "blurred"));
        Assert.Equal("blurred", Decide(false, "blurred").Reason);
        Assert.True(Decide(true, null).Approved);
    }
}
