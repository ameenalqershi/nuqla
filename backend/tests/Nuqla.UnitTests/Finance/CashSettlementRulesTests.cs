using Nuqla.Domain.Finance;

namespace Nuqla.UnitTests.Finance;

/// <summary>The weekly cash settlement between a captain and the company: who owes whom, which
/// trips belong to it, and the two different staff members who must agree before it is recorded paid.</summary>
public sealed class CashSettlementRulesTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 18, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset From = Now.AddDays(-7);
    private static readonly Guid Captain = Guid.NewGuid();
    private static readonly string Hash = new('a', 64);

    private static CashSettlementDraft Draft(long gross = 100_000, long commission = 12_500, int trips = 10,
        long discount = 0, long bonus = 0) =>
        new(Captain, Guid.NewGuid(), 1, From, Now, Now, gross, commission, trips, discount, bonus);

    [Theory]
    // commission, discounts the company bears, weekly bonus => what the captain owes (negative: the company owes)
    [InlineData(12_500, 0, 0, 12_500)]
    [InlineData(12_500, 2_500, 0, 10_000)]
    [InlineData(12_500, 12_500, 0, 0)]
    [InlineData(12_500, 20_000, 0, -7_500)]
    [InlineData(12_500, 0, 5_000, 7_500)]
    [InlineData(12_500, 4_000, 10_000, -1_500)]
    [InlineData(0, 3_000, 0, -3_000)]
    public void Who_owes_whom_is_commission_less_discounts_and_bonus(long commission, long discount, long bonus, long due)
    {
        var d = Draft(commission: commission, discount: discount, bonus: bonus);
        Assert.Equal(due, d.DueMinor);
        Assert.Equal(d.GrossMinor - commission, d.NetMinor);
    }

    [Fact]
    public void The_lines_of_a_settlement_add_up_to_its_totals()
    {
        var random = new Random(18);
        var lines = Enumerable.Range(0, 40).Select(_ =>
        {
            var gross = (long)random.Next(1_000, 50_000);
            var commission = gross * 1250 / 10_000;
            var discount = random.Next(4) == 0 ? (long)random.Next(0, (int)gross) : 0;
            return (gross, commission, discount);
        }).ToList();
        var draft = Draft(lines.Sum(l => l.gross), lines.Sum(l => l.commission), lines.Count, lines.Sum(l => l.discount));
        var rows = lines.Select((l, i) => new CashSettlementLine(draft, Guid.NewGuid(), Captain, l.gross, l.commission,
            From.AddHours(i), l.discount)).ToList();
        Assert.Equal(draft.GrossMinor, rows.Sum(r => r.GrossMinor));
        Assert.Equal(draft.CommissionMinor, rows.Sum(r => r.CommissionMinor));
        Assert.Equal(draft.DiscountMinor, rows.Sum(r => r.DiscountMinor));
        Assert.Equal(draft.TripCount, rows.Count);
        Assert.Equal(rows.Sum(r => r.CommissionMinor - r.DiscountMinor), draft.DueMinor);
        Assert.All(rows, r => Assert.Equal(draft.Id, r.SettlementId));
    }

    [Fact]
    public void A_trip_belongs_to_the_period_it_was_paid_in_from_start_up_to_but_not_including_the_end()
    {
        var draft = Draft();
        Assert.Equal(From, new CashSettlementLine(draft, Guid.NewGuid(), Captain, 100, 10, From).ConfirmedAt);
        Assert.Throws<ArgumentException>(() => new CashSettlementLine(draft, Guid.NewGuid(), Captain, 100, 10, From.AddTicks(-1)));
        Assert.Throws<ArgumentException>(() => new CashSettlementLine(draft, Guid.NewGuid(), Captain, 100, 10, Now));
        Assert.NotNull(new CashSettlementLine(draft, Guid.NewGuid(), Captain, 100, 10, Now.AddTicks(-1)));
    }

    [Fact]
    public void A_line_is_the_settled_captain_s_own_real_trip()
    {
        var draft = Draft();
        var at = From.AddDays(1);
        Assert.Throws<ArgumentException>(() => new CashSettlementLine(draft, Guid.NewGuid(), Guid.NewGuid(), 100, 10, at));
        Assert.Throws<ArgumentException>(() => new CashSettlementLine(draft, Guid.Empty, Captain, 100, 10, at));
        Assert.Throws<ArgumentException>(() => new CashSettlementLine(draft, Guid.NewGuid(), Captain, 0, 0, at));
        Assert.Throws<ArgumentException>(() => new CashSettlementLine(draft, Guid.NewGuid(), Captain, 100, 101, at));
        Assert.Throws<ArgumentException>(() => new CashSettlementLine(draft, Guid.NewGuid(), Captain, 100, -1, at));
        Assert.Throws<ArgumentException>(() => new CashSettlementLine(draft, Guid.NewGuid(), Captain, 100, 10, at, 101));
        Assert.Throws<ArgumentException>(() => new CashSettlementLine(draft, Guid.NewGuid(), Captain, 100, 10, at, -1));
    }

    public static TheoryData<string, Func<CashSettlementDraft>> InvalidDrafts() => new()
    {
        { "open period", () => new(Captain, Guid.NewGuid(), 1, From, Now.AddSeconds(1), Now, 100, 10, 1) },
        { "empty period", () => new(Captain, Guid.NewGuid(), 1, Now, Now, Now, 100, 10, 1) },
        { "longer than a month", () => new(Captain, Guid.NewGuid(), 1, Now.AddDays(-31).AddTicks(-1), Now, Now, 100, 10, 1) },
        { "no captain", () => new(Guid.Empty, Guid.NewGuid(), 1, From, Now, Now, 100, 10, 1) },
        { "no policy", () => new(Captain, Guid.Empty, 1, From, Now, Now, 100, 10, 1) },
        { "policy version 0", () => new(Captain, Guid.NewGuid(), 0, From, Now, Now, 100, 10, 1) },
        { "no money", () => new(Captain, Guid.NewGuid(), 1, From, Now, Now, 0, 0, 1) },
        { "commission above fares", () => new(Captain, Guid.NewGuid(), 1, From, Now, Now, 100, 101, 1) },
        { "negative commission", () => new(Captain, Guid.NewGuid(), 1, From, Now, Now, 100, -1, 1) },
        { "discount above fares", () => new(Captain, Guid.NewGuid(), 1, From, Now, Now, 100, 10, 1, 101) },
        { "negative bonus", () => new(Captain, Guid.NewGuid(), 1, From, Now, Now, 100, 10, 1, 0, -1) },
        { "no trips", () => new(Captain, Guid.NewGuid(), 1, From, Now, Now, 100, 10, 0) },
        { "too many trips", () => new(Captain, Guid.NewGuid(), 1, From, Now, Now, 100, 10, 10_001) },
    };

    [Theory]
    [MemberData(nameof(InvalidDrafts))]
    public void Only_a_closed_period_with_real_totals_can_be_settled(string why, Func<CashSettlementDraft> make)
    {
        Assert.False(string.IsNullOrEmpty(why));
        Assert.Throws<ArgumentException>(() => make());
    }

    [Fact]
    public void A_full_month_is_still_allowed()
    {
        Assert.Equal(TimeSpan.FromDays(31), new CashSettlementDraft(Captain, Guid.NewGuid(), 1, Now.AddDays(-31), Now, Now, 100, 10, 1).PeriodTo
            - Now.AddDays(-31));
    }

    [Fact]
    public void Approval_needs_a_proposer_and_a_different_reviewer_who_saw_the_same_numbers()
    {
        var draft = Draft();
        var proposer = Guid.NewGuid();
        Assert.Throws<ArgumentException>(() => new CashSettlementApproval(draft, Captain, Hash, Hash, Now, TimeSpan.FromHours(1)));
        Assert.Throws<ArgumentException>(() => new CashSettlementApproval(draft, Guid.Empty, Hash, Hash, Now, TimeSpan.FromHours(1)));
        Assert.Throws<ArgumentException>(() => new CashSettlementApproval(draft, proposer, "short", Hash, Now, TimeSpan.FromHours(1)));
        Assert.Throws<ArgumentException>(() => new CashSettlementApproval(draft, proposer, Hash, Hash.ToUpperInvariant(), Now, TimeSpan.FromHours(1)));
        Assert.Throws<ArgumentException>(() => new CashSettlementApproval(draft, proposer, Hash, Hash, Now.AddTicks(-1), TimeSpan.FromHours(1)));
        Assert.Throws<ArgumentException>(() => new CashSettlementApproval(draft, proposer, Hash, Hash, Now, TimeSpan.FromSeconds(59)));
        Assert.Throws<ArgumentException>(() => new CashSettlementApproval(draft, proposer, Hash, Hash, Now, TimeSpan.FromDays(7).Add(TimeSpan.FromTicks(1))));
        var proposal = new CashSettlementApproval(draft, proposer, Hash, Hash, Now, TimeSpan.FromDays(1));
        Assert.Equal(draft.CommissionMinor, proposal.CommissionMinor);
        Assert.Equal(draft.PolicyId, proposal.PolicyId);

        var other = new string('b', 64);
        Assert.Throws<InvalidOperationException>(() => new CashSettlementApprovalDecision(proposal, proposer, true, Hash, Hash, Now));
        Assert.Throws<InvalidOperationException>(() => new CashSettlementApprovalDecision(proposal, Guid.NewGuid(), true, Hash, other, Now));
        Assert.Throws<InvalidOperationException>(() => new CashSettlementApprovalDecision(proposal, Guid.NewGuid(), true, "x", Hash, Now));
        Assert.Throws<InvalidOperationException>(() => new CashSettlementApprovalDecision(proposal, Guid.NewGuid(), true, Hash, Hash, proposal.ExpiresAt));
        var refused = new CashSettlementApprovalDecision(proposal, Guid.NewGuid(), false, other, Hash, Now.AddHours(1));
        Assert.False(refused.Approved);
    }

    [Theory]
    [InlineData(12_500, 0, 12_500)]
    [InlineData(12_500, 20_000, -7_500)]
    public void The_recorded_payment_is_exactly_what_is_due_in_either_direction(long commission, long discount, long recorded)
    {
        var draft = Draft(commission: commission, discount: discount);
        var r = new CashRemittance(draft, Guid.NewGuid(), "transfer", "TRX-2026-0042", Now);
        Assert.Equal(recorded, r.AmountMinor);
        Assert.Equal(draft.Id, r.SettlementId);
        Assert.Equal(Captain, r.CaptainId);
    }

    [Theory]
    [InlineData("cash", "REF-001")]
    [InlineData("TRANSFER", "REF-001")]
    [InlineData("transfer", "AB")]
    [InlineData("transfer", " REF-001")]
    [InlineData("transfer", "REF-001 ")]
    [InlineData("transfer", "REF\n001")]
    [InlineData("office", "")]
    public void A_payment_needs_a_known_method_and_a_clean_receipt_reference(string method, string reference)
    {
        Assert.Throws<ArgumentException>(() => new CashRemittance(Draft(), Guid.NewGuid(), method, reference, Now));
    }

    [Fact]
    public void The_captain_cannot_record_their_own_payment_and_nobody_records_it_before_the_settlement()
    {
        var draft = Draft();
        Assert.Throws<ArgumentException>(() => new CashRemittance(draft, Captain, "office", "REF-001", Now));
        Assert.Throws<ArgumentException>(() => new CashRemittance(draft, Guid.Empty, "office", "REF-001", Now));
        Assert.Throws<ArgumentException>(() => new CashRemittance(draft, Guid.NewGuid(), "office", "REF-001", Now.AddTicks(-1)));
        Assert.True(CashRemittance.IsReference(new string('R', 60)));
        Assert.False(CashRemittance.IsReference(new string('R', 61)));
    }

    [Fact]
    public void A_captain_earning_is_the_fare_less_commission_and_never_self_recorded()
    {
        var reviewer = Guid.NewGuid();
        var e = new CaptainEarning(Guid.NewGuid(), Guid.NewGuid(), Captain, Guid.NewGuid(), Guid.NewGuid(), reviewer, 165_000, 20_625, Now);
        Assert.Equal(144_375, e.NetMinor);
        Assert.Throws<ArgumentException>(() => new CaptainEarning(Guid.NewGuid(), Guid.NewGuid(), Captain, Guid.NewGuid(), Guid.NewGuid(), reviewer, 0, 0, Now));
        Assert.Throws<ArgumentException>(() => new CaptainEarning(Guid.NewGuid(), Guid.NewGuid(), Captain, Guid.NewGuid(), Guid.NewGuid(), reviewer, 100, -1, Now));
        Assert.Throws<ArgumentException>(() => new CaptainEarning(Guid.NewGuid(), Guid.Empty, Captain, Guid.NewGuid(), Guid.NewGuid(), reviewer, 100, 1, Now));
        Assert.Equal(0, new CaptainEarning(Guid.NewGuid(), Guid.NewGuid(), Captain, Guid.NewGuid(), Guid.NewGuid(), reviewer, 100, 100, Now).NetMinor);
    }

    [Theory]
    [InlineData(0, "fuel", false)]
    [InlineData(1, "fuel", true)]
    [InlineData(CaptainExpense.MaximumMinor, "maintenance", true)]
    [InlineData(CaptainExpense.MaximumMinor + 1, "maintenance", false)]
    [InlineData(500, "food", false)]
    [InlineData(500, "Fuel", false)]
    public void A_captain_expense_is_a_bounded_amount_in_a_known_category(long amount, string category, bool allowed)
    {
        CaptainExpense Make() => new(Captain, amount, category, Now.AddDays(-1), null, Now);
        if (allowed) Assert.Equal(amount, Make().AmountMinor);
        else Assert.Throws<ArgumentException>(Make);
    }

    [Fact]
    public void A_captain_expense_happened_in_the_last_year_and_its_note_is_short()
    {
        Assert.Throws<ArgumentException>(() => new CaptainExpense(Captain, 1, "fuel", Now.AddTicks(1), null, Now));
        Assert.Throws<ArgumentException>(() => new CaptainExpense(Captain, 1, "fuel", Now.AddYears(-1).AddTicks(-1), null, Now));
        Assert.Throws<ArgumentException>(() => new CaptainExpense(Captain, 1, "fuel", Now, "", Now));
        Assert.Throws<ArgumentException>(() => new CaptainExpense(Captain, 1, "fuel", Now, new string('x', 501), Now));
        Assert.Throws<ArgumentException>(() => new CaptainExpense(Guid.Empty, 1, "fuel", Now, null, Now));
        Assert.Equal(500, new CaptainExpense(Captain, 1, "fuel", Now.AddYears(-1), new string('x', 500), Now).Notes!.Length);
    }
}
