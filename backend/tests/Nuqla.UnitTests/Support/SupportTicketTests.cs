using Nuqla.Domain.Support;

namespace Nuqla.UnitTests.Support;

public sealed class SupportTicketTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 13, 3, 0, 0, TimeSpan.Zero);
    private readonly Guid _owner = Guid.NewGuid();
    private readonly Guid _staff = Guid.NewGuid();
    private SupportTicket NewTicket() => new(_owner, TicketRequesterRole.Rider, " Lost item ",
        "trip", "Please help", Now);

    [Fact]
    public void CreatesOpenTicketWithOriginalMessageAndOwner()
    {
        var ticket = NewTicket();
        Assert.Equal(TicketStatus.Open, ticket.Status);
        Assert.Equal(1, ticket.Version);
        Assert.Equal("Lost item", ticket.Subject);
        Assert.Equal(_owner, Assert.Single(ticket.Messages).SenderId);
        Assert.True(ticket.CanRead(_owner, false));
        Assert.False(ticket.CanRead(Guid.NewGuid(), false));
        Assert.False(ticket.CanRead(Guid.Empty, true));
    }

    [Fact]
    public void UnauthorizedActorCannotAddMessageAssignOrClose()
    {
        var ticket = NewTicket();
        Assert.Throws<UnauthorizedAccessException>(() =>
            ticket.AddMessage(Guid.NewGuid(), false, "intrusion", Now, 1));
        Assert.Throws<UnauthorizedAccessException>(() =>
            ticket.Assign(_owner, false, _staff, 1, Now));
        Assert.Throws<UnauthorizedAccessException>(() =>
            ticket.Close(_owner, false, "closed", 1, Now));
        Assert.Single(ticket.Messages);
        Assert.Equal(1, ticket.Version);
        Assert.Equal(TicketStatus.Open, ticket.Status);
    }

    [Fact]
    public void AssignmentMessageAndClosureAreVersionedAndTerminal()
    {
        var ticket = NewTicket();
        ticket.Assign(_staff, true, _staff, 1, Now);
        Assert.Equal(TicketStatus.InProgress, ticket.Status);
        Assert.Equal(_staff, ticket.AssignedStaffId);
        ticket.AddMessage(_owner, false, "More information", Now.AddMinutes(1), 2);
        ticket.AddMessage(_staff, true, "Resolved", Now.AddMinutes(2), 3);
        ticket.Close(_staff, true, "Resolved", 4, Now.AddMinutes(3));
        Assert.Equal(5, ticket.Version);
        Assert.Equal(TicketStatus.Closed, ticket.Status);
        Assert.Equal(3, ticket.Messages.Count);
        Assert.Equal(Now.AddMinutes(3), ticket.ClosedAt);
        Assert.Throws<InvalidOperationException>(() =>
            ticket.AddMessage(_owner, false, "Again", Now.AddMinutes(4), 5));
        Assert.Throws<InvalidOperationException>(() =>
            ticket.Assign(_staff, true, _staff, 5, Now.AddMinutes(4)));
        Assert.Throws<InvalidOperationException>(() =>
            ticket.Close(_staff, true, "Again", 5, Now.AddMinutes(4)));
    }

    [Fact]
    public void StaleVersionCannotMutateTicket()
    {
        var ticket = NewTicket();
        ticket.Assign(_staff, true, _staff, 1, Now);
        var error = Assert.Throws<InvalidOperationException>(() =>
            ticket.AddMessage(_owner, false, "stale", Now, 1));
        Assert.Equal("version_conflict", error.Message);
        Assert.Single(ticket.Messages);
        Assert.Equal(2, ticket.Version);
    }

    [Fact]
    public void InvalidMessageOrClosureDoesNotChangeState()
    {
        var ticket = NewTicket();
        Assert.Throws<ArgumentException>(() => ticket.AddMessage(_owner, false, " ", Now, 1));
        Assert.Throws<ArgumentException>(() => ticket.Close(_staff, true, "", 1, Now));
        Assert.Throws<ArgumentException>(() => ticket.AddMessage(_owner, false, "valid",
            Now.AddSeconds(-1), 1));
        Assert.Equal(1, ticket.Version);
        Assert.Null(ticket.ClosedAt);
        Assert.Equal(TicketStatus.Open, ticket.Status);
    }

    [Fact]
    public void AttachmentsAreDefensivelyCopiedAndRejectDuplicateIds()
    {
        var ticket = NewTicket();
        var id = Guid.NewGuid();
        var ids = new[] { id };
        ticket.AddMessage(_owner, false, "Attachment", Now, 1, ids);
        ids[0] = Guid.NewGuid();
        Assert.Equal(id, Assert.Single(ticket.Messages[1].AttachmentIds));
        Assert.Throws<ArgumentException>(() =>
            ticket.AddMessage(_owner, false, "Duplicate", Now, 2, new[] { id, id }));
        Assert.Throws<ArgumentException>(() =>
            ticket.AddMessage(_owner, false, "Empty", Now, 2, new[] { Guid.Empty }));
        Assert.Equal(2, ticket.Version);
    }
    [Fact]
    public void AdministrativeUpdateValidatesBeforeMutationAndIncrementsOnce()
    {
        var ticket = NewTicket();
        Assert.Throws<ArgumentException>(() => ticket.Update(_staff, true, TicketStatus.InProgress,
            _staff, " ", Now, 1));
        Assert.Throws<ArgumentException>(() => ticket.Update(_staff, true, TicketStatus.InProgress,
            _staff, null, Now, 1, [Guid.NewGuid()]));
        Assert.Equal(TicketStatus.Open, ticket.Status);
        Assert.Equal(1, ticket.Version);
        ticket.Update(_staff, true, TicketStatus.InProgress, _staff, "Accepted", Now, 1);
        Assert.Equal(2, ticket.Version);
        Assert.Equal(_staff, ticket.AssignedStaffId);
        Assert.Equal(2, ticket.Messages.Count);
        Assert.Throws<InvalidOperationException>(() => ticket.Update(_staff, true, TicketStatus.Open,
            null, null, Now, 1));
        ticket.Update(_staff, true, TicketStatus.Closed, _staff, "Resolved", Now, 2);
        Assert.Equal(3, ticket.Version);
        Assert.Equal("Resolved", ticket.ClosureReason);
        Assert.Throws<InvalidOperationException>(() => ticket.Update(_staff, true, TicketStatus.Open,
            null, null, Now, 3));
    }

    [Fact]
    public void NothingIsDatedBeforeTheLastChangeOfTheTicket()
    {
        var ticket = NewTicket();
        ticket.Assign(_staff, true, _staff, 1, Now.AddMinutes(10));
        var early = Now.AddMinutes(10).AddTicks(-10);
        Assert.Throws<ArgumentException>(() => ticket.Close(_staff, true, "done", 2, early));
        Assert.Throws<ArgumentException>(() => ticket.AddMessage(_owner, false, "late", early, 2));
        Assert.Throws<ArgumentException>(() => ticket.Assign(_staff, true, Guid.NewGuid(), 2, early));
        Assert.Throws<ArgumentException>(() => ticket.Update(_staff, true, TicketStatus.Open, null, null, early, 2));
        Assert.Equal((2, TicketStatus.InProgress, null, 1), (ticket.Version, ticket.Status, ticket.ClosedAt, ticket.Messages.Count));
        // The same moment is in order, also when the stored time has lost its last digit.
        ticket.Update(_staff, true, TicketStatus.Open, null, null, Now.AddMinutes(10).AddTicks(7), 2);
        Assert.Equal(Now.AddMinutes(10), ticket.ChangedAt);
        ticket.Close(_staff, true, "done", 3, Now.AddMinutes(10));
        Assert.Equal((Now.AddMinutes(10), Now.AddMinutes(10)), (ticket.ClosedAt!.Value, ticket.ChangedAt));
    }
}
