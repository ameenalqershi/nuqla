using System.Text.Json;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Finance;
using Nuqla.Domain.Payments;

namespace Nuqla.UnitTests.AdversarialState;

/// <summary>The root causes behind #112, checked where they were fixed. The cases of #114 run unchanged beside these.</summary>
public sealed class StateFixTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 21, 12, 0, 0, TimeSpan.Zero);
    private static readonly WireValidator Wire = WireValidator.FromEmbeddedContract();

    private static IReadOnlyList<string> Otp(string phone) =>
        Wire.Validate("OtpRequest", JsonDocument.Parse(JsonSerializer.Serialize(new { phone, purpose = "signIn", role = "rider" })).RootElement);

    [Theory]
    [InlineData("+967770000001\n")]
    [InlineData("+967770000001\r\n")]
    [InlineData("\n+967770000001")]
    public void Contract_patterns_end_at_the_end_of_the_text_as_in_json_schema(string phone) =>
        Assert.Contains("$.phone: pattern", Otp(phone));

    [Fact]
    public void A_clean_phone_still_passes_the_contract() => Assert.DoesNotContain("$.phone: pattern", Otp("+967770000001"));

    // Built in code: xUnit turns a lone surrogate in [InlineData] into U+FFFD before the test sees it.
    [Fact]
    public void Only_text_the_database_can_store_is_accepted()
    {
        foreach (var refused in new[] { "a\0b", new string('\ud800', 1), "x" + new string('\udc00', 1), new string('\ud83d', 1) + "end" })
            Assert.False(WireValidator.Storable(refused), string.Join(" ", refused.Select(c => ((int)c).ToString("x4"))));
        foreach (var kept in new[] { "\ud83d\ude00 ok", "سطر\nآخر", "" })
            Assert.True(WireValidator.Storable(kept));
    }

    [Fact]
    public void Contract_strings_with_nul_are_invalid_wherever_they_appear()
    {
        var body = JsonSerializer.Serialize(new { phone = "+967770000001", purpose = "signIn", role = "rid\0er" });
        Assert.Contains("$.role: text", Wire.Validate("OtpRequest", JsonDocument.Parse(body).RootElement));
    }

    [Fact]
    public void A_refund_decision_dated_before_the_request_changes_nothing()
    {
        var payment = PaymentOperation.Reserve(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), PaymentKind.Fare, null, 100, Now);
        payment.Confirm(PaymentStatus.Succeeded, Now.AddSeconds(1));
        var refund = new Nuqla.Domain.Payments.RefundRequest(payment, 50, "duplicate", false, Guid.NewGuid(), Now.AddMinutes(1));
        var before = (refund.Status, refund.DecidedBy, refund.UpdatedAt, refund.Version);
        Assert.Throws<InvalidOperationException>(() => refund.Decide(Guid.NewGuid(), true, Now));
        Assert.Equal(before, (refund.Status, refund.DecidedBy, refund.UpdatedAt, refund.Version));
        refund.Decide(Guid.NewGuid(), true, Now.AddMinutes(2));
        Assert.Throws<InvalidOperationException>(() => refund.Finish(true, Now.AddMinutes(1)));
        Assert.Equal(RefundStatus.Approved, refund.Status);
    }

    [Fact]
    public void A_transfer_quote_lasts_at_least_one_stored_instant()
    {
        Assert.ThrowsAny<ArgumentException>(() => new WalletTransfer(Guid.NewGuid(), Guid.NewGuid(), 100, null, Now, TimeSpan.FromTicks(9)));
        Assert.True(new WalletTransfer(Guid.NewGuid(), Guid.NewGuid(), 100, null, Now, TimeSpan.FromTicks(10)).ExpiresAt > Now);
    }

    [Fact]
    public void Settlement_due_is_exact_at_the_edges_of_its_range()
    {
        var draft = new CashSettlementDraft(Guid.NewGuid(), Guid.NewGuid(), 1, Now.AddDays(-7), Now, Now, long.MaxValue, long.MaxValue, 1, 0, 0);
        Assert.Equal(long.MaxValue, draft.DueMinor);
        Assert.ThrowsAny<ArgumentException>(() => new CashSettlementDraft(Guid.NewGuid(), Guid.NewGuid(), 1, Now.AddDays(-7), Now, Now,
            long.MaxValue, 0, 1, long.MaxValue, 2));
    }
}
