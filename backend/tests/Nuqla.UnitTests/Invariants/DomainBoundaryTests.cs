using Nuqla.Contracts.V1;
using Nuqla.Domain.Authorization;
using Nuqla.Domain.Common;
using Nuqla.Domain.Finance;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Payments;
using Nuqla.Domain.Reporting;
using Nuqla.Domain.Support;
using Nuqla.Domain.Trips;

namespace Nuqla.UnitTests.Invariants;

/// <summary>What the domain itself refuses or protects, whoever calls it (#169).</summary>
public sealed class DomainBoundaryTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 31, 0, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan Life = TimeSpan.FromMinutes(5);
    private static Guid Id() => Guid.NewGuid();

    // Written here and not in attributes, which cannot carry half of a surrogate pair.
    private static readonly string[] Bad = ["a\0b", "\0", "a\ud83d", "\ud83db", "\ude00"];

    [Fact]
    public void TheDomainAndTheWireAgreeOnWhatCanBeStored()
    {
        foreach (var (text, fits) in Bad.Select(b => (b, false)).Append(("", true)).Append(("بنزين 😀", true)))
            Assert.Equal((fits, fits), (StoredText.Fits(text), WireValidator.Storable(text)));
    }

    [Fact]
    public void TextThatCannotBeStoredIsRefusedBeforeItReachesTheDatabase()
    {
        foreach (var bad in Bad)
        {
            Refused(() => new CaptainExpense(Id(), 100, "fuel", Now, bad, Now));
            Refused(() => new WalletTransfer(Id(), Id(), 100, bad, Now, Life));
            Refused(() => new NoticeDraft(Id(), bad, "Body", "riders", [Id()], Now));
            Refused(() => new NoticeDraft(Id(), "Title", bad, "riders", [Id()], Now));
            Refused(() => new RecipientNotice(Id(), bad, "Body", "trip", Now));
            Refused(() => new RecipientNotice(Id(), "Title", bad, "trip", Now));
            Refused(() => new StaffRoleRecord(Id(), 1, bad, "", false, ["read"]));
        }
        static void Refused(Action create) => Assert.ThrowsAny<ArgumentException>(create);
    }

    [Fact]
    public void PermissionsChangeOnlyThroughTheAccountOrTheRole()
    {
        string[] given = ["a.read"];
        var account = new UserAccount(Id(), "admin:test", "control", Now);
        account.SetPermissions(given);
        var role = new StaffRoleRecord(Id(), 1, "مشرف", "", false, given);
        given[0] = "a.write"; account.Permissions[0] = "a.write"; role.Permissions[0] = "a.write";
        Assert.Equal(["a.read"], account.Permissions);
        Assert.Equal(["a.read"], role.Permissions);
    }

    [Fact]
    public void AnIssuedStartChallengeKeepsItsNonce()
    {
        var given = Enumerable.Repeat((byte)19, 32).ToArray();
        var challenge = new TripStartChallenge(Id(), 3, given, Now, TimeSpan.FromMinutes(2), 3);
        given[0] = 90; challenge.Nonce[0] = 90;
        Assert.All(challenge.Nonce, b => Assert.Equal(19, b));
    }

    [Theory]
    [InlineData('g')]
    [InlineData('A')]
    [InlineData(' ')]
    public void AProposalTakesOnlyADigestInHex(char character)
    {
        var proposal = new ChangeProposal("test", Id());
        Assert.Throws<ArgumentException>(() => proposal.Propose(Id(), 1, new(character, 64), "{}", Now, Now + Life));
        proposal.Propose(Id(), 1, string.Concat(Enumerable.Repeat("0123456789abcdef", 4)), "{}", Now, Now + Life);
    }

    [Theory]
    [InlineData(1.9, 2, false)]
    [InlineData(2, 2, true)]
    [InlineData(10, 2, true)]
    [InlineData(0, 1, false)]
    public void TheMeanOfRatingsIsNeverBelowOneStar(double sum, int rated, bool valid)
    {
        double Rating() => OperationalMetrics.Captains(new(2, 0, 0, 0, 0, (decimal)sum, rated, 0, 0)).Rating;
        if (valid) Assert.Equal(sum / rated, Rating()); else Assert.Throws<InvalidOperationException>(() => Rating());
    }
}
