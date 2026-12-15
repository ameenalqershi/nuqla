using System.Security.Cryptography;
using System.Text.Json;
using Nuqla.Application.Common;
using Nuqla.Domain.Payments;
using Nuqla.Infrastructure.Payments;

namespace Nuqla.IntegrationTests.Payments;

public sealed class HmacPaymentEventVerifierTests
{
    [Fact]
    public void Hmac_authenticates_exact_bytes_provider_amount_and_freshness()
    {
        var provider=Guid.NewGuid(); var other=Guid.NewGuid(); var op=Guid.NewGuid(); var id=Guid.NewGuid();
        var key=RandomNumberGenerator.GetBytes(32);
        var now=DateTimeOffset.FromUnixTimeSeconds(1800000000);
        var verifier=new HmacPaymentEventVerifier(new Dictionary<Guid,byte[]>{{provider,key},{other,RandomNumberGenerator.GetBytes(32)}},
            TimeSpan.FromMinutes(2));
        byte[] Body(DateTimeOffset issued,Guid p,string currency="YER",long amount=100,string status="succeeded")=>
            JsonSerializer.SerializeToUtf8Bytes(new {providerId=p,eventId=id,operationId=op,amountMinor=amount,
                currency,status,issuedAt=issued.ToUnixTimeSeconds()});
        byte[] Sign(byte[] body)=>HMACSHA256.HashData(key,body);
        var valid=Body(now,provider);var sig=Sign(valid);
        var result=verifier.Verify(provider,valid,sig,now);
        Assert.Equal(id,result.EventId);Assert.Equal(op,result.OperationId);
        Assert.Equal(100,result.AmountMinor);Assert.Equal(PaymentStatus.Succeeded,result.Result);
        Assert.Equal(401,Assert.Throws<AppFault>(()=>verifier.Verify(provider,Body(now,provider,amount:101),sig,now)).Status);
        Assert.Equal(401,Assert.Throws<AppFault>(()=>verifier.Verify(other,valid,sig,now)).Status);
        foreach(var invalid in new[]{Body(now.AddMinutes(-3),provider),Body(now.AddSeconds(1),provider),
            Body(now,other),Body(now,provider,"USD"),Body(now,provider,amount:0),Body(now,provider,status:"pending")})
            Assert.Equal(401,Assert.Throws<AppFault>(()=>verifier.Verify(provider,invalid,Sign(invalid),now)).Status);
        var duplicate=System.Text.Encoding.UTF8.GetBytes(System.Text.Encoding.UTF8.GetString(valid)[..^1]+",\"amountMinor\":100}");
        Assert.Equal(401,Assert.Throws<AppFault>(()=>verifier.Verify(provider,duplicate,Sign(duplicate),now)).Status);
    }
}
