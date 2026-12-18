using Nuqla.Domain.Wallets;

namespace Nuqla.UnitTests.Wallets;

/// <summary>The wallet journal as a whole. A balance is the sum of its postings (as WalletBook
/// reads it), so these tests replay many random postings and check after each one that no money
/// appears or disappears, no wallet goes below zero, and every kind moves money only where it may.</summary>
public sealed class WalletLedgerPropertyTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 18, 9, 0, 0, TimeSpan.Zero);

    public enum Recipient { None, Other, Self, Empty }

    /// <summary>Which recipient each kind takes, and where its two legs go.</summary>
    private static readonly Dictionary<WalletPostingKind, (Recipient Recipient, WalletBucket? From, WalletBucket? To)> Legs = new()
    {
        [WalletPostingKind.Funding] = (Recipient.None, null, WalletBucket.Available),
        [WalletPostingKind.Earning] = (Recipient.None, null, WalletBucket.Available),
        [WalletPostingKind.Refund] = (Recipient.None, null, WalletBucket.Available),
        [WalletPostingKind.Transfer] = (Recipient.Other, WalletBucket.Available, WalletBucket.Available),
        [WalletPostingKind.Hold] = (Recipient.None, WalletBucket.Available, WalletBucket.Held),
        [WalletPostingKind.Release] = (Recipient.None, WalletBucket.Held, WalletBucket.Available),
        [WalletPostingKind.Payment] = (Recipient.None, WalletBucket.Available, null),
        [WalletPostingKind.Payout] = (Recipient.None, WalletBucket.Held, null),
    };

    public static TheoryData<WalletPostingKind, Recipient> EveryShape()
    {
        var data = new TheoryData<WalletPostingKind, Recipient>();
        foreach (var kind in Enum.GetValues<WalletPostingKind>())
            foreach (var recipient in Enum.GetValues<Recipient>()) data.Add(kind, recipient);
        return data;
    }

    [Theory]
    [MemberData(nameof(EveryShape))]
    public void Each_kind_accepts_only_its_own_recipient_and_moves_money_where_it_may(WalletPostingKind kind, Recipient recipient)
    {
        var owner = Guid.NewGuid();
        var other = Guid.NewGuid();
        Guid? to = recipient switch { Recipient.Other => other, Recipient.Self => owner, Recipient.Empty => Guid.Empty, _ => null };
        var (expected, from, into) = Legs[kind];
        if (recipient != expected)
        {
            Assert.Throws<ArgumentException>(() => WalletPosting.Create(kind, Guid.NewGuid(), Guid.NewGuid(), owner, to, 100, At));
            return;
        }
        var p = WalletPosting.Create(kind, Guid.NewGuid(), Guid.NewGuid(), owner, to, 100, At);
        Assert.Equal(kind, p.Kind);
        Assert.Equal(100, p.AmountMinor);
        // A leg with no owner is outside money (a provider or cash), never a customer's wallet.
        Assert.Equal(from is null ? null : owner, p.FromOwnerId);
        Assert.Equal(from ?? WalletBucket.Clearing, p.FromBucket);
        Assert.Equal(into is null ? null : kind == WalletPostingKind.Transfer ? other : owner, p.ToOwnerId);
        Assert.Equal(into ?? WalletBucket.Clearing, p.ToBucket);
        Assert.False(p.FromOwnerId == p.ToOwnerId && p.FromBucket == p.ToBucket, "a posting always moves money somewhere else");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(long.MinValue)]
    public void No_posting_carries_zero_or_negative_money(long amount)
    {
        foreach (var kind in Enum.GetValues<WalletPostingKind>())
        {
            var owner = Guid.NewGuid();
            Guid? recipient = kind == WalletPostingKind.Transfer ? Guid.NewGuid() : null;
            Assert.Throws<ArgumentException>(() => WalletPosting.Create(kind, Guid.NewGuid(), Guid.NewGuid(), owner, recipient, amount, At));
        }
    }

    [Fact]
    public void Missing_reference_evidence_or_owner_is_refused()
    {
        var id = Guid.NewGuid();
        Assert.Throws<ArgumentException>(() => WalletPosting.Create(WalletPostingKind.Funding, Guid.Empty, id, id, null, 1, At));
        Assert.Throws<ArgumentException>(() => WalletPosting.Create(WalletPostingKind.Funding, id, Guid.Empty, id, null, 1, At));
        Assert.Throws<ArgumentException>(() => WalletPosting.Create(WalletPostingKind.Funding, id, id, Guid.Empty, null, 1, At));
    }

    [Fact]
    public void Time_is_kept_to_the_microsecond_the_database_stores()
    {
        var odd = new DateTimeOffset(At.UtcTicks + 7, TimeSpan.Zero).ToOffset(TimeSpan.FromHours(3));
        var p = WalletPosting.Create(WalletPostingKind.Funding, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), null, 1, odd);
        Assert.Equal(TimeSpan.Zero, p.OccurredAt.Offset);
        Assert.Equal(At, p.OccurredAt);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(42)]
    [InlineData(2026)]
    public void Random_days_of_activity_never_create_or_lose_money(int seed)
    {
        var random = new Random(seed);
        var people = Enumerable.Range(0, 6).Select(_ => Guid.NewGuid()).ToArray();
        var book = new Book();
        // An independent tally of each person's money, kept from the business meaning of each kind.
        var tally = people.ToDictionary(p => p, _ => 0L);
        var outside = 0L; // money that came in from providers/cash minus money that left
        var posted = 0;
        for (var step = 0; step < 2000; step++)
        {
            var kind = (WalletPostingKind)random.Next(8);
            var owner = people[random.Next(people.Length)];
            var amount = (long)random.Next(1, 50_000);
            var (available, held) = book.Balance(owner);
            // The same refusal WalletBook makes before it posts; a release or payout can only use what is held.
            var source = Legs[kind].From switch { WalletBucket.Available => available, WalletBucket.Held => held, _ => long.MaxValue };
            if (amount > source) continue;
            Guid? recipient = null;
            if (kind == WalletPostingKind.Transfer)
            {
                do recipient = people[random.Next(people.Length)]; while (recipient == owner);
            }
            book.Post(WalletPosting.Create(kind, Guid.NewGuid(), Guid.NewGuid(), owner, recipient, amount, At.AddSeconds(step)));
            posted++;
            switch (kind)
            {
                case WalletPostingKind.Funding or WalletPostingKind.Earning or WalletPostingKind.Refund:
                    tally[owner] += amount; outside += amount; break;
                case WalletPostingKind.Payment or WalletPostingKind.Payout:
                    tally[owner] -= amount; outside -= amount; break;
                case WalletPostingKind.Transfer:
                    tally[owner] -= amount; tally[recipient!.Value] += amount; break;
            }

            Assert.Equal(0, book.Total());
            foreach (var person in people)
            {
                var (a, h) = book.Balance(person);
                Assert.True(a >= 0 && h >= 0, $"step {step}: {person} went below zero ({a}, {h})");
                Assert.Equal(tally[person], a + h);
            }
            Assert.Equal(outside, people.Sum(p => tally[p]));
            Assert.Equal(-outside, book.Clearing);
        }
        Assert.True(posted > 500, "the walk must actually move money");
        book.Resum();
    }

    [Fact]
    public void A_withdrawal_is_held_then_either_paid_out_or_given_back()
    {
        var captain = Guid.NewGuid();
        var book = new Book();
        book.Post(WalletPosting.Create(WalletPostingKind.Earning, Guid.NewGuid(), Guid.NewGuid(), captain, null, 10_000, At));
        var request = Guid.NewGuid();
        book.Post(WalletPosting.Create(WalletPostingKind.Hold, request, Guid.NewGuid(), captain, null, 6_000, At));
        Assert.Equal((4_000L, 6_000L), book.Balance(captain));
        book.Post(WalletPosting.Create(WalletPostingKind.Release, request, Guid.NewGuid(), captain, null, 6_000, At));
        Assert.Equal((10_000L, 0L), book.Balance(captain));
        book.Post(WalletPosting.Create(WalletPostingKind.Hold, Guid.NewGuid(), Guid.NewGuid(), captain, null, 6_000, At));
        book.Post(WalletPosting.Create(WalletPostingKind.Payout, request, Guid.NewGuid(), captain, null, 6_000, At));
        Assert.Equal((4_000L, 0L), book.Balance(captain));
        Assert.Equal(0, book.Total());
        book.Resum();
    }

    /// <summary>The journal, with running balances kept as each posting arrives. <see cref="Resum"/>
    /// recomputes every balance from the rows exactly as WalletBook sums them in SQL.</summary>
    private sealed class Book
    {
        private readonly List<WalletPosting> _rows = [];
        private readonly Dictionary<(Guid?, WalletBucket), long> _running = [];
        public void Post(WalletPosting p)
        {
            _rows.Add(p);
            _running[(p.FromOwnerId, p.FromBucket)] = _running.GetValueOrDefault((p.FromOwnerId, p.FromBucket)) - p.AmountMinor;
            _running[(p.ToOwnerId, p.ToBucket)] = _running.GetValueOrDefault((p.ToOwnerId, p.ToBucket)) + p.AmountMinor;
        }
        private long Get(Guid? owner, WalletBucket bucket) => _running.GetValueOrDefault((owner, bucket));
        public (long Available, long Held) Balance(Guid owner) => (Get(owner, WalletBucket.Available), Get(owner, WalletBucket.Held));
        public long Clearing => Get(null, WalletBucket.Clearing);
        /// <summary>Every wallet and bucket together, outside money included. Always zero in a balanced journal.</summary>
        public long Total() => _running.Values.Sum();
        public void Resum()
        {
            foreach (var ((owner, bucket), value) in _running)
            {
                var summed = _rows.Where(x => x.ToOwnerId == owner && x.ToBucket == bucket).Sum(x => x.AmountMinor) -
                    _rows.Where(x => x.FromOwnerId == owner && x.FromBucket == bucket).Sum(x => x.AmountMinor);
                Assert.Equal(value, summed);
            }
        }
    }
}
