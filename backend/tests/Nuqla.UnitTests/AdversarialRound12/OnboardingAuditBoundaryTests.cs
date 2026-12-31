using Nuqla.Domain.CaptainOnboarding;
using Nuqla.Domain.Identity;

namespace Nuqla.UnitTests.AdversarialRound12;

public sealed class OnboardingAuditBoundaryTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 31, 0, 0, 0, TimeSpan.Zero);
    private static Guid G() => Guid.NewGuid();
    private static string Hash => new('a', 64);

    [Theory]
    [InlineData('g')]
    [InlineData(' ')]
    [InlineData('!')]
    public void IdentityFingerprintMustBeCanonicalHex(char character)
    {
        var row = new CaptainRegistrationRecord(G(), G(), Now);
        Assert.ThrowsAny<ArgumentException>(() => row.DeclareIdentity("protected-test", new string(character, 64), Now));
        Assert.Null(row.NationalNumberFingerprint);
        Assert.Null(row.ProtectedNationalNumber);
        Assert.Null(row.IdentitySubmittedAt);
    }

    [Theory]
    [InlineData("protected\0number")]
    [InlineData("\0")]
    public void InvalidStoredIdentityTextCannotReplacePriorIdentity(string text)
    {
        var row = new CaptainRegistrationRecord(G(), G(), Now);
        row.DeclareIdentity("old-protected", Hash, Now);
        Assert.ThrowsAny<ArgumentException>(() => row.DeclareIdentity(text, new string('b', 64), Now.AddSeconds(1)));
        Assert.Equal("old-protected", row.ProtectedNationalNumber);
        Assert.Equal(Hash, row.NationalNumberFingerprint);
        Assert.Equal(Now, row.IdentitySubmittedAt);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(-60)]
    public void IdentitySubmissionCannotPredateRegistration(int seconds)
    {
        var row = new CaptainRegistrationRecord(G(), G(), Now);
        Assert.ThrowsAny<ArgumentException>(() => row.DeclareIdentity("protected-test", Hash, Now.AddSeconds(seconds)));
        Assert.Null(row.IdentitySubmittedAt);
    }

    [Fact]
    public void IdentityReplacementCannotRegressLastSubmissionTime()
    {
        var row = new CaptainRegistrationRecord(G(), G(), Now);
        row.DeclareIdentity("old-protected", Hash, Now.AddMinutes(1));
        Assert.ThrowsAny<Exception>(() => row.DeclareIdentity("new-protected", new string('b', 64), Now.AddSeconds(1)));
        Assert.Equal(Now.AddMinutes(1), row.IdentitySubmittedAt);
        Assert.Equal(Hash, row.NationalNumberFingerprint);
    }

    [Fact]
    public void ValidIdentityErasureRemovesAllThreeFields()
    {
        var row = new CaptainRegistrationRecord(G(), G(), Now);
        row.DeclareIdentity("protected-test", Hash, Now);
        row.EraseIdentity();
        Assert.Null(row.ProtectedNationalNumber);
        Assert.Null(row.NationalNumberFingerprint);
        Assert.Null(row.IdentitySubmittedAt);
    }

    [Theory]
    [InlineData(0, 1, 1)]
    [InlineData(2, 0, 1)]
    [InlineData(2, 1, 0)]
    [InlineData(-1, 1, 1)]
    [InlineData(2, 3, 1)]
    public void VehicleAuditMustReferToPossibleRevisions(long vehicle, long details, long category)
    {
        Assert.ThrowsAny<ArgumentException>(() => new VehicleDecisionRecord(G(), G(), G(), vehicle, details, category, true, null, Now));
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("reason\0suffix")]
    public void VehicleRejectionRequiresStorableNonblankReason(string reason)
    {
        Assert.ThrowsAny<ArgumentException>(() => new VehicleDecisionRecord(G(), G(), G(), 3, 2, 1, false, reason, Now));
    }

    [Fact]
    public void ValidVehicleAuditPreservesReviewedRevision()
    {
        var v = new VehicleDecisionRecord(G(), G(), G(), 3, 2, 1, true, null, Now);
        Assert.Equal((3L, 2L, 1L), (v.VehicleVersion, v.DetailsVersion, v.CategoryVersion));
        Assert.True(v.Approved);
    }

    [Fact]
    public void SelfReviewCannotCreateVehicleAudit()
    {
        var captain = G();
        Assert.Throws<ArgumentException>(() => new VehicleDecisionRecord(G(), captain, captain, 3, 2, 1, true, null, Now));
    }

    [Fact]
    public void AccountChallengeAttemptCounterCannotExceedDatabaseConstraint()
    {
        var c = new AccountChallenge(G(), G(), AccountChallenge.Deletion, "+967790000000", Hash, Now);
        for (var i = 0; i < 5; i++) c.Attempt();
        Assert.False(c.CanVerify(Now));
        var error = Record.Exception(c.Attempt);
        if (error is not null) Assert.IsAssignableFrom<InvalidOperationException>(error);
        Assert.Equal(5, c.Attempts);
    }

    [Theory]
    [InlineData("reason\0suffix", null)]
    [InlineData("privacy", "notes\0suffix")]
    public void DeletionRequestCannotAcceptUnpersistableText(string reason, string? notes)
    {
        Assert.ThrowsAny<ArgumentException>(() => new AccountDeletion(G(), G(), reason, notes, Now));
    }
}
