using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;
using Nuqla.Application.Identity;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Wallets;
using Nuqla.Infrastructure.Persistence;

namespace Nuqla.IntegrationTests.Wallets;

public sealed class WalletReadHttpTests
{
    [Fact]
    public async Task Wallet_reads_are_registered_but_financial_writes_are_not()
    {
        await using var factory=new WebApplicationFactory<Program>();
        using var client=factory.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized,(await client.GetAsync("/api/v1/wallet")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,(await client.GetAsync("/api/v1/wallet/entries")).StatusCode);
        Assert.Equal(HttpStatusCode.MethodNotAllowed,(await client.PostAsync("/api/v1/wallet",null)).StatusCode);
        Assert.Equal(HttpStatusCode.MethodNotAllowed,(await client.PostAsync("/api/v1/wallet/entries",null)).StatusCode);
    }

    [PostgresFact]
    public async Task Owner_wallet_and_history_use_real_journal_with_scoped_stable_pagination()
    {
        var raw=Environment.GetEnvironmentVariable("NUQLA_TEST_POSTGRES");
        Assert.False(string.IsNullOrWhiteSpace(raw));
        var pg=new NpgsqlConnectionStringBuilder(raw);
        Assert.EndsWith("_test",pg.Database??"",StringComparison.Ordinal);
        pg.Database="nuqla_wallet_http_"+Guid.NewGuid().ToString("N")+"_test";
        var options=new DbContextOptionsBuilder<NuqlaDbContext>();
        NuqlaDbContext.Configure(options,pg.ConnectionString);
        await using var setup=new NuqlaDbContext(options.Options);
        var created=false;
        try
        {
            await setup.Database.GetService<IRelationalDatabaseCreator>().CreateAsync();
            created=true;
            await DatabaseMigrator.MigrateAsync(setup);
            await using var factory=new WebApplicationFactory<Program>().WithWebHostBuilder(b=>
                b.ConfigureAppConfiguration((_,c)=>c.AddInMemoryCollection(
                    new Dictionary<string,string?> {["ConnectionStrings:Nuqla"]=pg.ConnectionString})));
            using var rider=factory.CreateClient();
            using var captain=factory.CreateClient();
            using var stranger=factory.CreateClient();
            using var control=factory.CreateClient();
            async Task<Session> Seed(HttpClient client,string role)
            {
                await using var scope=factory.Services.CreateAsyncScope();
                var db=scope.ServiceProvider.GetRequiredService<NuqlaDbContext>();
                var actor=new UserAccount(Guid.NewGuid(),role=="control"?"admin:"+Guid.NewGuid().ToString("N")[..12]:IdentityTestHost.Phone(),role,DateTimeOffset.UtcNow);
                db.Add(actor);
                var session=scope.ServiceProvider.GetRequiredService<SessionService>().Create(actor);
                await db.SaveChangesAsync();
                client.DefaultRequestHeaders.Authorization=new AuthenticationHeaderValue("Bearer",session.AccessToken);
                return session;
            }
            var a=await Seed(rider,"rider");
            var b=await Seed(captain,"captain");
            var c=await Seed(stranger,"rider");
            await Seed(control,"control");
            const string wallet="/api/v1/wallet";
            const string entries="/api/v1/wallet/entries";
            async Task<T> Read<T>(HttpClient client,string path)
            {
                using var response=await client.GetAsync(path);
                response.EnsureSuccessStatusCode();
                Assert.True(response.Headers.CacheControl?.NoStore==true);
                return (await response.Content.ReadFromJsonAsync<T>())!;
            }
            var zero=await Read<Wallet>(rider,wallet);
            Assert.Equal(a.ActorId,zero.Id);Assert.Equal(1,zero.Version);
            Assert.Equal(new Money(0,"YER"),zero.Available);
            Assert.Empty((await Read<LedgerEntryPage>(rider,entries)).Items);
            var now=DateTimeOffset.UtcNow;
            var funding=WalletPosting.Create(WalletPostingKind.Funding,Guid.NewGuid(),Guid.NewGuid(),a.ActorId,null,1000,now);
            var transfer=WalletPosting.Create(WalletPostingKind.Transfer,Guid.NewGuid(),Guid.NewGuid(),a.ActorId,b.ActorId,400,now.AddMilliseconds(1));
            var hold=WalletPosting.Create(WalletPostingKind.Hold,Guid.NewGuid(),Guid.NewGuid(),a.ActorId,null,100,now.AddMilliseconds(2));
            var foreign=WalletPosting.Create(WalletPostingKind.Funding,Guid.NewGuid(),Guid.NewGuid(),c.ActorId,null,999,now.AddMilliseconds(3));
            foreach(var row in new[]{funding,transfer,hold,foreign}){setup.Add(row);await setup.SaveChangesAsync();}
            var r=await Read<Wallet>(rider,wallet);
            Assert.Equal(4,r.Version);Assert.Equal(new Money(500,"YER"),r.Available);
            Assert.Equal(new Money(100,"YER"),r.Held);
            Assert.Equal(hold.OccurredAt,r.UpdatedAt);
            using(var response=await rider.GetAsync(wallet))
                Assert.Equal("\"4\"",response.Headers.ETag?.Tag);
            var other=await Read<Wallet>(captain,wallet);
            Assert.Equal(b.ActorId,other.Id);Assert.Equal(2,other.Version);
            Assert.Equal(new Money(400,"YER"),other.Available);
            var first=await Read<LedgerEntryPage>(rider,entries+"?limit=1");
            var entry=Assert.Single(first.Items);
            Assert.Equal(hold.Id,entry.Id);Assert.Equal("debit",entry.Direction);Assert.Equal("hold",entry.Kind);
            Assert.NotNull(first.NextCursor);
            var second=await Read<LedgerEntryPage>(rider,entries+"?limit=1&cursor="+first.NextCursor);
            Assert.Equal(transfer.Id,Assert.Single(second.Items).Id);
            Assert.Equal("debit",second.Items[0].Direction);
            var third=await Read<LedgerEntryPage>(rider,entries+"?limit=1&cursor="+second.NextCursor);
            Assert.Equal(funding.Id,Assert.Single(third.Items).Id);Assert.Null(third.NextCursor);
            var received=Assert.Single((await Read<LedgerEntryPage>(captain,entries)).Items);
            Assert.Equal(transfer.Id,received.Id);Assert.Equal("credit",received.Direction);
            Assert.Equal(HttpStatusCode.BadRequest,(await captain.GetAsync(entries+"?cursor="+first.NextCursor)).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest,(await rider.GetAsync(entries+"?cursor="+foreign.Id.ToString("N"))).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest,(await rider.GetAsync(entries+"?limit=101")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden,(await control.GetAsync(wallet)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden,(await control.GetAsync(entries)).StatusCode);
            Assert.Equal(4,await setup.Set<WalletPosting>().CountAsync());
            Assert.Empty(await setup.OutboxMessages.ToListAsync());
            var login=await setup.Set<LoginSession>().SingleAsync(x=>x.ActorId==a.ActorId);
            login.Revoke(DateTimeOffset.UtcNow);await setup.SaveChangesAsync();
            Assert.Equal(HttpStatusCode.Unauthorized,(await rider.GetAsync(wallet)).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized,(await rider.GetAsync(entries)).StatusCode);
        }
        finally{if(created)await setup.Database.EnsureDeletedAsync();}
    }
}
