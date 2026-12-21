using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Places;
using Nuqla.Infrastructure.Persistence;

namespace Nuqla.IntegrationTests.AdversarialState;

public sealed class HttpStateTests
{
    private const string Path = "/api/v1/me/places";
    private static readonly WireValidator Wire = WireValidator.FromEmbeddedContract();
    private static async Task<T> Read<T>(HttpResponseMessage response)
    {
        using var r = response;
        var json=await r.Content.ReadAsStringAsync();
        Assert.True(r.IsSuccessStatusCode,$"Expected success, got {(int)r.StatusCode}: {json}");
        return Wire.Decode<T>(json);
    }
    private static async Task<Session> SignIn(IdentityTestHost host,HttpClient client)
    {
        var ch=await Read<OtpChallenge>(await client.PostAsJsonAsync("/api/v1/auth/otp",new {phone=IdentityTestHost.Phone(),role="rider",purpose="signIn"}));
        var session=await Read<Session>(await client.PostAsJsonAsync("/api/v1/auth/otp/verify",new {challengeId=ch.ChallengeId,code=host.Sms.Codes[ch.ChallengeId]}));
        client.DefaultRequestHeaders.Authorization=new AuthenticationHeaderValue("Bearer",session.AccessToken);
        return session;
    }
    private static SavePlace Input() => new("test home","home",new Address(Guid.NewGuid(),"test city","test street",new GeoPoint(15.33,44.2)));
    private static async Task<HttpResponseMessage> Send(HttpClient client,HttpMethod method,string path,object? body=null,string? key=null,string? version=null)
    {
        using var req=new HttpRequestMessage(method,path);
        if(body is not null)req.Content=JsonContent.Create(body);
        if(key is not null)req.Headers.TryAddWithoutValidation("Idempotency-Key",key);
        if(version is not null)req.Headers.TryAddWithoutValidation("If-Match",version);
        return await client.SendAsync(req);
    }
    private static async Task<int> Count(IdentityTestHost host,Guid actor)
    {
        await using var scope=host.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<NuqlaDbContext>().Set<SavedLocation>().AsNoTracking().CountAsync(p=>p.ActorId==actor);
    }
    private static async Task<SavedLocation> Stored(IdentityTestHost host,Guid id)
    {
        await using var scope=host.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<NuqlaDbContext>().Set<SavedLocation>().AsNoTracking().SingleAsync(p=>p.Id==id);
    }

    [PostgresFact]
    public async Task EmbeddedNulInSavedPlaceMustBeRejectedWithoutPersistingOrPoisoningKey()
    {
        await using var host=new IdentityTestHost();await host.InitializeAsync();
        using var client=host.CreateClient();var session=await SignIn(host,client);
        var valid=Input();
        var cases=new[]{valid with {Label="home\0x"},valid with {Address=valid.Address with {Label="city\0x"}},valid with {Address=valid.Address with {FormattedAddress="street\0x"}}};
        var failures=new List<string>();
        foreach(var invalid in cases)
        {
            var key=Guid.NewGuid().ToString("N");
            var before=await Count(host,session.ActorId);
            using var response=await Send(client,HttpMethod.Post,Path,invalid,key);
            var count=await Count(host,session.ActorId);
            if(response.StatusCode!=HttpStatusCode.BadRequest || count!=before)
                failures.Add($"invalid create: status={(int)response.StatusCode}, rows before={before}, after={count}");
            using var retry=await Send(client,HttpMethod.Post,Path,valid,key);
            if(!retry.IsSuccessStatusCode || await Count(host,session.ActorId)!=before+1)
                failures.Add($"valid retry: status={(int)retry.StatusCode}, expected rows={before+1}");
        }
        Assert.True(failures.Count==0,string.Join("; ",failures));
    }

    [PostgresFact]
    public async Task EmbeddedNulUpdateMustNotChangeStoredPlaceAndValidRetryMustSucceed()
    {
        await using var host=new IdentityTestHost();await host.InitializeAsync();
        using var client=host.CreateClient();await SignIn(host,client);
        var input=Input();var place=await Read<SavedPlace>(await Send(client,HttpMethod.Post,Path,input,Guid.NewGuid().ToString("N")));
        var path=Path+"/"+place.Id;
        using var rejected=await Send(client,HttpMethod.Put,path,input with {Label="new\0label"},version:"\"1\"");
        var unchanged=await Stored(host,place.Id);
        var updated=await Read<SavedPlace>(await Send(client,HttpMethod.Put,path,input with {Label="valid second"},version:"\"1\""));
        Assert.Equal("test home",unchanged.Label);Assert.Equal(1L,unchanged.Version);
        Assert.Equal("valid second",updated.Label);Assert.Equal(2L,updated.Version);
        Assert.Equal(HttpStatusCode.BadRequest,rejected.StatusCode);
    }

    [PostgresFact]
    public async Task MalformedConditionalHeaderCannotMutatePlace()
    {
        await using var host=new IdentityTestHost();await host.InitializeAsync();using var client=host.CreateClient();await SignIn(host,client);
        var input=Input();
        var failures=new List<string>();
        foreach(var header in new[]{"\"1","1\"","\"\"1\"\""})
        {
            var place=await Read<SavedPlace>(await Send(client,HttpMethod.Post,Path,input,Guid.NewGuid().ToString("N")));
            var path=Path+"/"+place.Id;
            using var result=await Send(client,HttpMethod.Put,path,input with {Label="unexpected new value"},version:header);
            var stored=await Stored(host,place.Id);
            if(result.StatusCode!=HttpStatusCode.BadRequest||stored.Version!=1||stored.Label!=input.Label)
                failures.Add($"header {header}: HTTP {(int)result.StatusCode}; persisted version={stored.Version}, label={stored.Label}");
        }
        Assert.True(failures.Count==0,string.Join("; ",failures));
    }

    [PostgresFact]
    public async Task SimultaneousConditionalUpdatesOnlyOneCanCommit()
    {
        await using var host=new IdentityTestHost();await host.InitializeAsync();using var client=host.CreateClient();await SignIn(host,client);
        var input=Input();
        var place=await Read<SavedPlace>(await Send(client,HttpMethod.Post,Path,input,Guid.NewGuid().ToString("N")));
        var path=Path+"/"+place.Id;
        var replies=await Task.WhenAll(Enumerable.Range(0,12).Select(i=>Send(client,HttpMethod.Put,path,input with {Label="winner-"+i},version:"\"1\"")));
        try
        {
            Assert.Single(replies,r=>r.IsSuccessStatusCode);
            Assert.All(replies.Where(r=>!r.IsSuccessStatusCode),r=>Assert.Equal(HttpStatusCode.PreconditionFailed,r.StatusCode));
            var stored=await Stored(host,place.Id);
            Assert.Equal(2L,stored.Version);Assert.StartsWith("winner-",stored.Label);
        }
        finally {foreach(var r in replies)r.Dispose();}
    }

    [PostgresFact]
    public async Task OtpPhoneWithTrailingNewlineMustNotCreateChallenge()
    {
        await using var host=new IdentityTestHost();await host.InitializeAsync();using var client=host.CreateClient();
        var phone=IdentityTestHost.Phone();
        using var invalid=await client.PostAsJsonAsync("/api/v1/auth/otp",new {phone=phone+"\n",role="rider",purpose="signIn"});
        var sent=host.Sms.Codes.Count;
        await using var scope=host.Services.CreateAsyncScope();
        var db=scope.ServiceProvider.GetRequiredService<NuqlaDbContext>();
        var rows=await db.Set<LoginChallenge>().AsNoTracking().CountAsync(c=>c.Phone==phone+"\n");
        var valid=await Read<OtpChallenge>(await client.PostAsJsonAsync("/api/v1/auth/otp",new {phone,role="rider",purpose="signIn"}));
        Assert.True(host.Sms.Codes.ContainsKey(valid.ChallengeId));
        Assert.True(invalid.StatusCode==HttpStatusCode.BadRequest && sent==0 && rows==0,$"Invalid phone: HTTP {(int)invalid.StatusCode}, SMS count={sent}, DB rows={rows}");
    }

    [PostgresFact]
    public async Task OtpCannotAuthenticateWhenAuthoritativeClockPrecedesIssuance()
    {
        await using var host=new IdentityTestHost();await host.InitializeAsync();using var client=host.CreateClient();
        var issued=host.Clock.Now;
        var ch=await Read<OtpChallenge>(await client.PostAsJsonAsync("/api/v1/auth/otp",new {phone=IdentityTestHost.Phone(),role="rider",purpose="signIn"}));
        host.Clock.Now=issued.AddSeconds(-5);
        using var invalid=await client.PostAsJsonAsync("/api/v1/auth/otp/verify",new {challengeId=ch.ChallengeId,code=host.Sms.Codes[ch.ChallengeId]});
        await using var scope=host.Services.CreateAsyncScope();var db=scope.ServiceProvider.GetRequiredService<NuqlaDbContext>();
        var row=await db.Set<LoginChallenge>().AsNoTracking().SingleAsync(c=>c.Id==ch.ChallengeId);
        Assert.True(invalid.StatusCode==HttpStatusCode.BadRequest&&!row.Consumed,$"Clock rollback: HTTP {(int)invalid.StatusCode}, challenge consumed={row.Consumed}");
    }
}
