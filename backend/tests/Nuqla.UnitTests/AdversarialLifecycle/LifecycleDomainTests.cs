using Nuqla.Domain.Support;
using Nuqla.Domain.Finance;
using Nuqla.Domain.Reporting;

namespace Nuqla.UnitTests.AdversarialLifecycle;

public sealed class LifecycleDomainTests
{
    private static readonly DateTimeOffset Now = new(2026,12,22,0,0,0,TimeSpan.Zero);
    private const string Invalid = "left\0right";
    private static Guid G() => Guid.NewGuid();
    private static SupportTicket Ticket(Guid owner) => new(owner, TicketRequesterRole.Rider, "subject", "general", "body", Now);
    private static SupportAttachment Attachment(Guid owner) => new(owner, "test.pdf", "application/pdf", 100, new string('a',64), Now);
    [Theory]
    [InlineData("subject")]
    [InlineData("category")]
    [InlineData("message")]
    public void Ticket_constructor_rejects_text_PostgreSQL_cannot_store(string field)
    {
        Assert.ThrowsAny<ArgumentException>(() => new SupportTicket(G(), TicketRequesterRole.Rider,
            field == "subject" ? Invalid : "subject", field == "category" ? Invalid : "general",
            field == "message" ? Invalid : "body", Now));
    }
    [Fact]
    public void Ticket_reply_rejects_unstorable_text_without_mutating()
    {
        var owner=G(); var t=Ticket(owner);
        var error=Record.Exception(() => t.AddMessage(owner,false,Invalid,Now.AddSeconds(1),1));
        Assert.True(error is ArgumentException && t.Version==1 && t.Messages.Count==1,
            $"Expected rejection without change: exception={error?.GetType().Name ?? "none"}, version={t.Version}, messages={t.Messages.Count}");
    }
    [Fact]
    public void Ticket_close_rejects_unstorable_reason_without_mutating()
    {
        var t=Ticket(G());
        var error=Record.Exception(() => t.Close(G(),true,Invalid,1,Now.AddSeconds(1)));
        Assert.True(error is ArgumentException && t.Version==1 && t.Status==TicketStatus.Open && t.ClosedAt is null,
            $"Expected rejection without change: exception={error?.GetType().Name ?? "none"}, version={t.Version}, status={t.Status}");
    }
    [Fact]
    public void Ticket_control_update_rejects_unstorable_reply_atomically()
    {
        var t=Ticket(G()); var staff=G();
        var error=Record.Exception(() => t.Update(staff,true,TicketStatus.InProgress,staff,Invalid,Now.AddSeconds(1),1));
        Assert.True(error is ArgumentException && t.Version==1 && t.Status==TicketStatus.Open && t.AssignedStaffId is null && t.Messages.Count==1,
            $"Expected rejection without change: exception={error?.GetType().Name ?? "none"}, version={t.Version}, status={t.Status}, messages={t.Messages.Count}");
    }
    [Fact]
    public void Ticket_cannot_close_before_its_assignment()
    {
        var t=Ticket(G()); var staff=G();
        t.Assign(staff,true,staff,1,Now.AddMinutes(10));
        var error=Record.Exception(() => t.Close(staff,true,"resolved",2,Now.AddMinutes(5)));
        Assert.True(error is ArgumentException && t.Version==2 && t.Status==TicketStatus.InProgress,
            $"Assignment at +10m, close at +5m: exception={error?.GetType().Name ?? "none"}, version={t.Version}, status={t.Status}, closed={t.ClosedAt:O}");
    }
    [Fact]
    public void Ticket_rejects_duplicate_attachments_atomically()
    {
        var owner=G(); var t=Ticket(owner); var a=G();
        Assert.ThrowsAny<ArgumentException>(() => t.AddMessage(owner,false,"reply",Now,1,[a,a]));
        Assert.Equal(1,t.Version); Assert.Single(t.Messages);
    }
    [Fact]
    public void Ticket_closed_state_rejects_further_replies()
    {
        var owner=G(); var t=Ticket(owner); t.Close(G(),true,"done",1,Now);
        Assert.Throws<InvalidOperationException>(() => t.AddMessage(owner,false,"reply",Now,2));
        Assert.Equal(2,t.Version); Assert.Single(t.Messages);
    }
    [Fact]
    public void Ticket_wrong_owner_cannot_read_or_write()
    {
        var t=Ticket(G()); var other=G();
        Assert.False(t.CanRead(other,false));
        Assert.Throws<UnauthorizedAccessException>(() => t.AddMessage(other,false,"reply",Now,1));
        Assert.Single(t.Messages);
    }
    [Theory]
    [InlineData("title")]
    [InlineData("body")]
    [InlineData("kind")]
    [InlineData("resourceKind")]
    public void Recipient_notice_rejects_unstorable_fields(string field)
    {
        Assert.ThrowsAny<ArgumentException>(() => new RecipientNotice(G(),
            field=="title"?Invalid:"title", field=="body"?Invalid:"body",
            field=="kind"?Invalid:"general",Now,G(),field=="resourceKind"?Invalid:"trip"));
    }
    [Theory]
    [InlineData("title")]
    [InlineData("body")]
    public void Notice_draft_rejects_unstorable_fields(string field)
    {
        Assert.ThrowsAny<ArgumentException>(() => new NoticeDraft(G(),field=="title"?Invalid:"title",field=="body"?Invalid:"body","riders",[G()],Now));
    }
    [Fact]
    public void Notice_confirmation_cannot_substitute_equal_count()
    {
        var owner=G(); var a=G(); var d=new NoticeDraft(owner,"title","body","riders",[a],Now);
        Assert.Throws<InvalidOperationException>(() => d.Confirm(owner,[G()],Now));
        Assert.Null(d.ConfirmedAt);
        d.Confirm(owner,[a],Now);
        Assert.Equal(Now,d.ConfirmedAt);
    }
    [Fact]
    public void Recipient_notice_read_is_owner_bound_and_immutable()
    {
        var owner=G(); var n=new RecipientNotice(owner,"title","body","general",Now);
        Assert.Throws<UnauthorizedAccessException>(()=>n.MarkRead(G(),Now));
        Assert.Null(n.ReadAt);
        n.MarkRead(owner,Now.AddSeconds(1)); n.MarkRead(owner,Now.AddSeconds(2));
        Assert.Equal(Now.AddSeconds(1),n.ReadAt);
    }
    [Fact]
    public void Attachment_adapter_evidence_rejects_unstorable_immutable_version()
    {
        var owner=G(); var a=Attachment(owner); a.BeginVerification(owner,Now);
        var error=Record.Exception(()=>a.ApplyVerifiedEvidence(Invalid,100,"application/pdf",new string('a',64),true));
        Assert.True(error is ArgumentException && a.Status==AttachmentUploadStatus.Verifying && a.Version==2 && a.ObjectVersion is null,
            $"Expected rejection before readiness: exception={error?.GetType().Name ?? "none"}, status={a.Status}, version={a.Version}");
    }
    [Theory]
    [InlineData("size")]
    [InlineData("type")]
    [InlineData("hash")]
    [InlineData("scan")]
    public void Attachment_rejects_mismatch_and_cannot_be_linked(string mismatch)
    {
        var owner=G(); var a=Attachment(owner); a.BeginVerification(owner,Now);
        a.ApplyVerifiedEvidence("immutable",mismatch=="size"?99:100,mismatch=="type"?"image/png":"application/pdf",
            new string(mismatch=="hash"?'b':'a',64),mismatch!="scan");
        Assert.Equal(AttachmentUploadStatus.Rejected,a.Status);
        Assert.Null(a.ObjectVersion);
        Assert.Throws<InvalidOperationException>(()=>a.Link(owner,G()));
    }
    [Fact]
    public void Attachment_cannot_move_between_tickets()
    {
        var owner=G(); var a=Attachment(owner); a.BeginVerification(owner,Now);
        a.ApplyVerifiedEvidence("immutable",100,"application/pdf",new string('a',64),true);
        var ticket=G(); a.Link(owner,ticket); var version=a.Version;
        a.Link(owner,ticket);
        Assert.Throws<InvalidOperationException>(()=>a.Link(owner,G()));
        Assert.Equal(ticket,a.TicketId); Assert.Equal(version,a.Version);
    }
    [Fact]
    public void Captain_expense_cannot_accept_unstorable_notes()
    {
        Assert.ThrowsAny<ArgumentException>(()=>new CaptainExpense(G(),1,"fuel",Now,Invalid,Now));
    }
    [Theory]
    [InlineData(0L)]
    [InlineData(-1L)]
    [InlineData(1000000001L)]
    public void Captain_expense_rejects_out_of_range_values(long amount)
    {
        Assert.ThrowsAny<ArgumentException>(()=>new CaptainExpense(G(),amount,"fuel",Now,null,Now));
    }
    [Fact]
    public void Cash_settlement_must_not_accept_period_that_collapses_at_database_precision()
    {
        Assert.ThrowsAny<ArgumentException>(()=>new CashSettlementDraft(G(),G(),1,Now.AddTicks(-9),Now.AddTicks(-1),Now,100,10,1));
    }
    [Fact]
    public void Cash_settlement_excludes_exact_end_and_preserves_signed_due()
    {
        var captain=G(); var from=Now.AddHours(-1);
        var d=new CashSettlementDraft(captain,G(),1,from,Now,Now,100,10,1,20,5);
        Assert.Equal(-15L,d.DueMinor);
        _=new CashSettlementLine(d,G(),captain,100,10,from,20);
        Assert.ThrowsAny<ArgumentException>(()=>new CashSettlementLine(d,G(),captain,100,10,Now,20));
    }
    [Fact]
    public void Report_ready_rejects_nonowner_and_exact_expiry()
    {
        var owner=G(); var r=new ReportExport(owner,new ReportSelection("trips",Now.AddDays(-1),Now),"csv");
        r.Start(); r.Complete(Now,Now.AddHours(1));
        Assert.False(r.CanDownload(G(),Now)); Assert.False(r.CanDownload(owner,Now.AddTicks(-1)));
        Assert.True(r.CanDownload(owner,Now)); Assert.False(r.CanDownload(owner,Now.AddHours(1)));
    }
}
