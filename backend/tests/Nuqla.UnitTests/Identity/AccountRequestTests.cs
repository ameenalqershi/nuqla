using Nuqla.Domain.Identity;

namespace Nuqla.UnitTests.Identity;

public sealed class AccountRequestTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 31, 20, 0, 0, TimeSpan.Zero);

    [Fact]
    public void ADeletionRequestKeepsOnlyTextThatCanBeStored()
    {
        AccountDeletion Request(string? reason, string? notes) => new(Guid.NewGuid(), Guid.NewGuid(), reason, notes, Now);
        foreach (var (reason, notes) in new (string?, string?)[] { ("privacy\0", null), ("", null), (new('x', 41), null), ("privacy", "a\0b"), (null, "\udc00"), (null, new('x', 1001)) })
            Assert.Throws<ArgumentException>(() => Request(reason, notes));
        Assert.Null(Request(null, null).ReasonCode);
        Assert.Equal(1000, Request("privacy", new('x', 1000)).Notes!.Length);
    }

    [Fact]
    public void ASignInCodeHasFiveAttempts()
    {
        var challenge = new LoginChallenge(Guid.NewGuid(), "+967700000000", "rider", "hash", Now);
        for (var i = 0; i < 5; i++) { Assert.True(challenge.CanVerify(Now)); challenge.Attempt(); }
        Assert.False(challenge.CanVerify(Now));
        Assert.Throws<InvalidOperationException>(challenge.Attempt);
        Assert.Equal(5, challenge.Attempts);
    }

    [Theory]
    [InlineData(AccountChallenge.Deletion)]
    [InlineData(AccountChallenge.PhoneChange)]
    public void AnAccountCodeHasFiveAttempts(string purpose)
    {
        var challenge = new AccountChallenge(Guid.NewGuid(), Guid.NewGuid(), purpose, "+967700000000", "hash", Now);
        for (var i = 0; i < 5; i++) { Assert.True(challenge.CanVerify(Now)); challenge.Attempt(); }
        Assert.False(challenge.CanVerify(Now));
        Assert.Throws<InvalidOperationException>(challenge.Attempt);
        Assert.Equal(5, challenge.Attempts);
    }
}
