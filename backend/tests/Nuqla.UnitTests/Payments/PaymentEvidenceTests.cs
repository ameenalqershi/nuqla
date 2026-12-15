using Nuqla.Domain.Payments;

namespace Nuqla.UnitTests.Payments;

public sealed class PaymentEvidenceTests
{
    [Fact]
    public void Payment_reservation_never_implies_collection_and_terminal_state_cannot_change()
    {
        var now=DateTimeOffset.UtcNow;
        var p=PaymentOperation.Reserve(Guid.NewGuid(),Guid.NewGuid(),Guid.NewGuid(),Guid.NewGuid(),
            Guid.NewGuid(),PaymentKind.Fare,null,100,now);
        Assert.Equal(PaymentStatus.Pending,p.Status);
        Assert.Equal(1,p.Version);
        Assert.Throws<InvalidOperationException>(()=>p.Confirm(PaymentStatus.Pending,now));
        Assert.Throws<InvalidOperationException>(()=>p.Confirm(PaymentStatus.Succeeded,now.AddSeconds(-1)));
        p.Confirm(PaymentStatus.Succeeded,now);
        Assert.Equal(PaymentStatus.Succeeded,p.Status);
        Assert.Equal(2,p.Version);
        Assert.Throws<InvalidOperationException>(()=>p.Confirm(PaymentStatus.Failed,now));
        Assert.Throws<ArgumentException>(()=>PaymentOperation.Reserve(Guid.NewGuid(),Guid.NewGuid(),
            Guid.NewGuid(),Guid.NewGuid(),Guid.NewGuid(),PaymentKind.Refund,null,1,now));
    }
}
