using Nuqla.Domain.Reporting;
using Nuqla.Domain.Authorization;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Finance;

namespace Nuqla.UnitTests.Regression.Round06;

public sealed class ReportInvariantTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 31, 0, 0, 0, TimeSpan.Zero);
    private static Guid Id() => Guid.NewGuid();

    // Observed rating is a mean of real participant scores (1 through 5), never zero.
    [Theory]
    [InlineData(0, 1)]
    [InlineData(1, 2)]
    [InlineData(2, 3)]
    public void CaptainRatingsCannotAverageBelowOne(int sum, int observed)
    {
        Assert.Throws<InvalidOperationException>(() =>
            OperationalMetrics.Captains(new(observed, 0, 0, 0, 0, sum, observed, 0, 0)));
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(5, 1)]
    [InlineData(6, 2)]
    public void ValidRatingFactsAreAccepted(int sum, int observed)
    {
        var result = OperationalMetrics.Captains(new(observed, 0, 0, 0, 0, sum, observed, 0, 0));
        Assert.Equal((double)sum / observed, result.Rating);
    }

    // A new registration need not be active; no assumption about cohort membership.
    [Fact]
    public void RetentionUsesPriorCohortAndNotNewRegistrations()
    {
        Assert.Equal(2500, OperationalMetrics.Riders(new(10, 6, 20, 5, 15, 1)).Retention);
    }

    [Theory]
    [InlineData('g')]
    [InlineData('!')]
    [InlineData(' ')]
    public void ProposalRejectsNonHexCommandDigest(char character)
    {
        var proposal = new ChangeProposal("test", Id());
        Assert.Throws<ArgumentException>(() => proposal.Propose(Id(), 1, new string(character, 64), "{}", Now, Now.AddMinutes(5)));
        Assert.Equal(Guid.Empty, proposal.ProposalId);
    }

    [Fact]
    public void ValidProposalCannotBeApprovedBeforeCreationOrAtExpiry()
    {
        var requester = Id();
        var other = Id();
        var proposal = new ChangeProposal("test", Id());
        var digest = new string('a', 64);
        proposal.Propose(requester, 1, digest, "{}", Now, Now.AddMinutes(5));
        Assert.False(proposal.ApprovableBy(requester, 1, digest, Now));
        Assert.False(proposal.ApprovableBy(other, 1, digest, Now.AddTicks(-1)));
        Assert.True(proposal.ApprovableBy(other, 1, digest, Now));
        Assert.False(proposal.ApprovableBy(other, 1, digest, Now.AddMinutes(5)));
    }

    [Fact]
    public void DeletionBeforeDeadlineRetainsPersonalNotesAndState()
    {
        var deletion = new AccountDeletion(Id(), Id(), null, "test", Now);
        Assert.Throws<InvalidOperationException>(() => deletion.Erased(deletion.DueAt.AddTicks(-1)));
        Assert.Null(deletion.ErasedAt);
        Assert.Equal("test", deletion.Notes);
        deletion.Erased(deletion.DueAt);
        Assert.Null(deletion.Notes);
    }

    [Fact]
    public void RejectedWithdrawalTransitionPreservesFinancialState()
    {
        var withdrawal = new CaptainWithdrawal(Id(), Id(), Id(), 1000, 20, Now);
        Assert.Throws<InvalidOperationException>(() => withdrawal.Transition(1, WithdrawalStatus.Succeeded, Now));
        Assert.Equal(WithdrawalStatus.Pending, withdrawal.Status);
        Assert.Equal(1L, withdrawal.Version);
        Assert.Equal(1000L, withdrawal.AmountMinor);
    }
}
