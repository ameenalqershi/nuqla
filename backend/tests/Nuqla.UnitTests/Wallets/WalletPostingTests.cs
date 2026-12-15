using Nuqla.Domain.Wallets;

namespace Nuqla.UnitTests.Wallets;

public sealed class WalletPostingTests
{
    [Fact]
    public void Posting_has_two_equal_legs_with_explicit_bucket_and_owner()
    {
        var owner=Guid.NewGuid(); var recipient=Guid.NewGuid();
        var at=DateTimeOffset.UtcNow;
        var funding=WalletPosting.Create(WalletPostingKind.Funding,Guid.NewGuid(),Guid.NewGuid(),owner,null,123,at);
        Assert.Null(funding.FromOwnerId);
        Assert.Equal(WalletBucket.Clearing,funding.FromBucket);
        Assert.Equal(owner,funding.ToOwnerId);
        Assert.Equal(WalletBucket.Available,funding.ToBucket);
        var transfer=WalletPosting.Create(WalletPostingKind.Transfer,Guid.NewGuid(),Guid.NewGuid(),owner,recipient,123,at);
        Assert.Equal(owner,transfer.FromOwnerId);
        Assert.Equal(recipient,transfer.ToOwnerId);
        Assert.Equal(123,transfer.AmountMinor);
        var hold=WalletPosting.Create(WalletPostingKind.Hold,Guid.NewGuid(),Guid.NewGuid(),owner,null,123,at);
        Assert.Equal(hold.FromOwnerId,hold.ToOwnerId);
        Assert.Equal(WalletBucket.Available,hold.FromBucket);
        Assert.Equal(WalletBucket.Held,hold.ToBucket);
        var release=WalletPosting.Create(WalletPostingKind.Release,hold.ReferenceId,Guid.NewGuid(),owner,null,123,at);
        Assert.Equal(WalletBucket.Held,release.FromBucket);
        Assert.Equal(WalletBucket.Available,release.ToBucket);
    }

    [Fact]
    public void Invalid_postings_cannot_create_money_or_unbalanced_legs()
    {
        var owner=Guid.NewGuid(); var reference=Guid.NewGuid(); var proof=Guid.NewGuid();
        var at=DateTimeOffset.UtcNow;
        Assert.Throws<ArgumentException>(()=>WalletPosting.Create(WalletPostingKind.Funding,reference,proof,owner,null,0,at));
        Assert.Throws<ArgumentException>(()=>WalletPosting.Create(WalletPostingKind.Funding,reference,proof,owner,Guid.NewGuid(),1,at));
        Assert.Throws<ArgumentException>(()=>WalletPosting.Create(WalletPostingKind.Transfer,reference,proof,owner,owner,1,at));
        Assert.Throws<ArgumentException>(()=>WalletPosting.Create(WalletPostingKind.Transfer,reference,proof,owner,null,1,at));
        Assert.Throws<ArgumentException>(()=>WalletPosting.Create(WalletPostingKind.Release,reference,Guid.Empty,owner,null,1,at));
        Assert.Throws<ArgumentException>(()=>WalletPosting.Create((WalletPostingKind)99,reference,proof,owner,null,1,at));
    }
}
