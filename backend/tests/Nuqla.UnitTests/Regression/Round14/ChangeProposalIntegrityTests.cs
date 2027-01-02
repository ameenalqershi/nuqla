using System.Text.RegularExpressions;
using Nuqla.Domain.Authorization;

namespace Nuqla.UnitTests.Regression.Round14;

/// <summary>A waiting sensitive change is complete, storable and never older than the one it replaces. What is
/// refused leaves the waiting one exactly as it was.</summary>
public sealed class ChangeProposalIntegrityTests
{
    private static readonly DateTimeOffset Now = new(2027, 1, 1, 10, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan Life = TimeSpan.FromDays(3);
    private static readonly string Digest = new('a', 64), Other = new('b', 64);

    private static ChangeProposal Waiting(out Guid requester)
    {
        var proposal = new ChangeProposal("zone", Guid.NewGuid());
        proposal.Propose(requester = Guid.NewGuid(), 3, Digest, "{}", Now, Now + Life);
        return proposal;
    }

    private static object State(ChangeProposal p) => (p.ProposalId, p.RequesterId, p.ResourceVersion, p.Digest, p.Payload, p.CreatedAt, p.ExpiresAt);

    [Theory]
    [InlineData(0, 1)]
    [InlineData(0, 9)]
    [InlineData(3, 9)]
    public void ALifetimeThatIsEmptyOnceStoredIsRefused(int from, int to)
    {
        var proposal = Waiting(out _); var before = State(proposal);
        Assert.ThrowsAny<ArgumentException>(() => proposal.Propose(Guid.NewGuid(), 4, Other, "{}", Now.AddTicks(from), Now.AddTicks(to)));
        Assert.Equal(before, State(proposal));
    }

    [Theory]
    [InlineData(0, 10)]
    [InlineData(9, 10)]
    public void TheShortestStorableLifetimeIsAccepted(int from, int to)
    {
        var proposal = new ChangeProposal("zone", Guid.NewGuid());
        proposal.Propose(Guid.NewGuid(), 1, Digest, "{}", Now.AddTicks(from), Now.AddTicks(to));
        Assert.Equal((Now, Now.AddTicks(10)), (proposal.CreatedAt, proposal.ExpiresAt));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(9)]
    public void AProposalMayBeApprovedFromItsStoredFirstInstant(int ticks)
    {
        var proposal = new ChangeProposal("zone", Guid.NewGuid());
        proposal.Propose(Guid.NewGuid(), 1, Digest, "{}", Now.AddTicks(ticks), Now + Life);
        Assert.True(proposal.ApprovableBy(Guid.NewGuid(), 1, Digest, Now));
        Assert.False(proposal.ApprovableBy(Guid.NewGuid(), 1, Digest, Now.AddTicks(-1)));
    }

    [Theory]
    [InlineData(10L)]
    [InlineData(TimeSpan.TicksPerHour)]
    public void AnOlderProposalNeverReplacesANewerOne(long behind)
    {
        var proposal = Waiting(out _); var before = State(proposal);
        Assert.Throws<InvalidOperationException>(() => proposal.Propose(Guid.NewGuid(), 4, Other, "{}", Now.AddTicks(-behind), Now + Life));
        Assert.Equal(before, State(proposal));
    }

    [Theory]
    [InlineData(0L)]
    [InlineData(10L)]
    public void AProposalOfTheSameInstantOrLaterReplacesTheWaitingOne(long ahead)
    {
        var proposal = Waiting(out var first); var id = proposal.ProposalId; var second = Guid.NewGuid();
        proposal.Propose(second, 4, Other, "[]", Now.AddTicks(ahead), Now + Life);
        Assert.NotEqual(id, proposal.ProposalId);
        Assert.Equal((second, 4L, Other, "[]"), (proposal.RequesterId, proposal.ResourceVersion, proposal.Digest, proposal.Payload));
        Assert.False(proposal.ApprovableBy(first, 3, Digest, Now.AddTicks(ahead)));
        Assert.True(proposal.ApprovableBy(first, 4, Other, Now.AddTicks(ahead)));
    }

    // An attribute is stored as UTF-8 and loses half a surrogate pair, so such text is written escaped and decoded in the test.
    [Theory]
    [InlineData("before\\0after")]
    [InlineData("\\0")]
    [InlineData("\\ud83d")]
    [InlineData("\\ude97 later")]
    public void APayloadTheDatabaseCannotHoldIsRefusedAndChangesNothing(string payload)
    {
        var proposal = Waiting(out _); var before = State(proposal);
        Assert.ThrowsAny<ArgumentException>(() => proposal.Propose(Guid.NewGuid(), 4, Other, Regex.Unescape(payload), Now, Now + Life));
        Assert.Equal(before, State(proposal));
    }

    [Fact]
    public void APayloadFitsItsColumnToTheLastCharacter()
    {
        var proposal = Waiting(out _);
        proposal.Propose(Guid.NewGuid(), 4, Other, new string('x', 40_000), Now, Now + Life);
        var before = State(proposal);
        Assert.ThrowsAny<ArgumentException>(() => proposal.Propose(Guid.NewGuid(), 4, Other, new string('x', 40_001), Now, Now + Life));
        Assert.Equal(before, State(proposal));
    }

    [Theory]
    [InlineData("zone\\0new")]
    [InlineData("zone\\ud83d")]
    public void AKindTheDatabaseCannotHoldIsRefused(string kind) =>
        Assert.ThrowsAny<ArgumentException>(() => new ChangeProposal(Regex.Unescape(kind), Guid.NewGuid()));

    [Fact]
    public void AKindFitsItsColumnToTheLastCharacter()
    {
        Assert.Equal(64, new ChangeProposal(new string('k', 64), Guid.NewGuid()).Kind.Length);
        Assert.ThrowsAny<ArgumentException>(() => new ChangeProposal(new string('k', 65), Guid.NewGuid()));
    }

    [Theory]
    [InlineData("سيارة عائلية 🚗")]
    [InlineData("-")]
    [InlineData("{\"name\":\"كريتر\"}")]
    public void OrdinaryTextIsKeptAsItIs(string payload)
    {
        var proposal = Waiting(out _);
        proposal.Propose(Guid.NewGuid(), 4, Other, payload, Now, Now + Life);
        Assert.Equal(payload, proposal.Payload);
    }
}
