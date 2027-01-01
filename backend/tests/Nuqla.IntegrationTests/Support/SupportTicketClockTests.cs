using Nuqla.Application.Support;
using Nuqla.Contracts.V1;

namespace Nuqla.IntegrationTests.Support;

/// <summary>A ticket keeps its order also when servers do not agree on the time (#202).</summary>
public sealed partial class SupportApplicationTests
{
    [Fact]
    public async Task AServerWhoseClockIsBehindDatesAChangeAtTheLastOneInsteadOfRefusingIt()
    {
        var ticket = await Create();
        _ports.ControlScope = true;
        var staff = Actor(Guid.NewGuid(), "control", "eng-02.closeTicket", "eng-02.addTicketMessage");
        var behind = new SupportTicketService(_ports, _ports, _ports, new FixedClock(Now.AddSeconds(-3)), new SupportNoticePublisher(_ports), _ports);
        await behind.AddMessageAsync(staff, ticket.Id, new MessageInput("Reply"), "behind-message-key-01", default);
        await behind.CloseAsync(staff, ticket.Id, new Reason("resolved"), 2, "behind-close-key-0001", default);
        var stored = Assert.Single(_ports.Tickets);
        Assert.Equal((Now, Now, Now), (stored.Messages[1].CreatedAt, stored.ClosedAt, stored.ChangedAt));
    }
}
