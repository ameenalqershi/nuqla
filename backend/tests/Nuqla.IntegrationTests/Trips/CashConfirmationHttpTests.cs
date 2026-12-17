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
using Nuqla.Application.Trips;
using Nuqla.Application.Payments;
using Nuqla.Application.Common;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Authorization;
using Nuqla.Domain.Payments;
using Nuqla.Domain.Pricing;
using Nuqla.Domain.Trips;
using Nuqla.Domain.Wallets;
using Nuqla.Domain.Finance;
using Nuqla.Domain.Fleet;
using Nuqla.Infrastructure.Fleet;
using Nuqla.Application.Finance;
using Nuqla.Infrastructure.Finance;
using Nuqla.Infrastructure.Persistence;
using Nuqla.Infrastructure.Payments;

namespace Nuqla.IntegrationTests.Trips;

public sealed class CashConfirmationHttpTests
{
    private sealed class ReportingClock(DateTimeOffset now):TimeProvider
    { public override DateTimeOffset GetUtcNow()=>now; }
    private sealed class Approval(ApprovedPayment proof):IPaymentAuthority
    {
        public Task<ApprovedPayment?> ReadApprovedAsync(AuthenticatedActor actor,PaymentKind kind,Guid referenceId,CancellationToken ct)
            =>Task.FromResult<ApprovedPayment?>(proof);
    }
    private sealed class NoVerifier:IPaymentEventVerifier
    {
        public VerifiedPaymentEvent Verify(Guid p,ReadOnlyMemory<byte> b,ReadOnlyMemory<byte> s,DateTimeOffset now)
            =>throw new InvalidOperationException();
    }

    [Fact]
    public async Task Routes_require_authentication_and_do_not_enable_other_payment_writes()
    {
        await using var factory=new WebApplicationFactory<Program>();
        using var client=factory.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized,(await client.GetAsync("/api/v1/payment-methods")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,(await client.PostAsync($"/api/v1/trips/{Guid.NewGuid()}/cash-confirmation",null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,(await client.PostAsync("/api/v1/payments",null)).StatusCode);
    }

    [PostgresFact]
    public async Task Cash_confirmation_is_owned_versioned_final_fare_only_and_durable_under_concurrency()
    {
        var raw=Environment.GetEnvironmentVariable("NUQLA_TEST_POSTGRES");
        Assert.False(string.IsNullOrWhiteSpace(raw));
        var pg=new NpgsqlConnectionStringBuilder(raw);
        Assert.EndsWith("_test",pg.Database??"",StringComparison.Ordinal);
        pg.Database="nuqla_cash_http_"+Guid.NewGuid().ToString("N")+"_test";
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
                    new Dictionary<string,string?>{["ConnectionStrings:Nuqla"]=pg.ConnectionString})));
            using var rider=factory.CreateClient();
            using var captain=factory.CreateClient();
            using var stranger=factory.CreateClient();
            using var admin=factory.CreateClient();
            async Task<Session> Seed(HttpClient client,string role)
            {
                await using var scope=factory.Services.CreateAsyncScope();
                var db=scope.ServiceProvider.GetRequiredService<NuqlaDbContext>();
                var account=new UserAccount(Guid.NewGuid(),role=="control"?"admin:"+Guid.NewGuid().ToString("N")[..12]:IdentityTestHost.Phone(),role,DateTimeOffset.UtcNow.AddMinutes(-5));
                account.UpdateProfile(role=="rider"?"Actual rider":role=="captain"?"Actual captain":"Actual operator",null,null);
                if(role=="control") account.SetPermissions(["trp-01.getTrip"]);
                db.Add(account);
                var session=scope.ServiceProvider.GetRequiredService<SessionService>().Create(account);
                await db.SaveChangesAsync();
                client.DefaultRequestHeaders.Authorization=new AuthenticationHeaderValue("Bearer",session.AccessToken);
                return session;
            }
            var r=await Seed(rider,"rider");
            var c=await Seed(captain,"captain");
            await Seed(stranger,"captain");
            var operatorSession=await Seed(admin,"control");
            var methods=await rider.GetFromJsonAsync<PaymentMethodPage>("/api/v1/payment-methods");
            var method=Assert.Single(methods!.Items);
            Assert.Equal(InitialCashPolicy.MethodId,method.Id);
            Assert.Equal("cash",method.Kind);Assert.True(method.Enabled);Assert.Null(method.ProviderId);
            Assert.Null(methods.NextCursor);
            Assert.Equal(HttpStatusCode.Forbidden,(await captain.GetAsync("/api/v1/payment-methods")).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest,(await rider.GetAsync("/api/v1/payment-methods?cursor=invalid")).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest,(await rider.GetAsync("/api/v1/payment-methods?limit=101")).StatusCode);
            var riderSession=await setup.Set<LoginSession>().AsNoTracking().SingleAsync(x=>x.ActorId==r.ActorId);
            var actor=new AuthenticatedActor(r.ActorId,riderSession.Id,"rider",[]);
            await using(var scope=factory.Services.CreateAsyncScope())
            {
                var db=scope.ServiceProvider.GetRequiredService<NuqlaDbContext>();
                var policy=scope.ServiceProvider.GetRequiredService<ITripBookingPaymentAuthority>();
                await using var tx=await new EfUnitOfWork(db).BeginAsync(TripBookingTransaction.LockKey(actor.Id),default);
                Assert.True(await policy.IsCashMethodAllowedAsync(actor,method.Id,default));
                Assert.False(await policy.IsCashMethodAllowedAsync(actor,Guid.NewGuid(),default));
            }
            var now=DateTimeOffset.UtcNow.AddMinutes(-3);
            var zone=Guid.NewGuid();var category=Guid.NewGuid();
            var tariff=new FareTariff(Guid.NewGuid(),zone,category,1,100,200,60,0,30,10000,1250,now,true);
            setup.Add(tariff);
            TripLifecycle Trip(Guid paymentMethod,bool complete)
            {
                var id=Guid.NewGuid();
                var quote=FareCalculator.Issue(r.ActorId,Guid.NewGuid(),Guid.NewGuid(),zone,category,4,1500,90,false,tariff,now,TimeSpan.FromMinutes(5));
                quote.BindRouteEvidence(new(zone,1,10000,zone,1,10000,1,15.35,44.2,15.4,44.3,now));
                var presentation=new FareQuotePresentation(quote,new(
                    new(quote.PickupId,"Pickup","Verified pickup",15.35,44.2),
                    new(quote.DestinationId,"Destination","Verified destination",15.4,44.3),
                    "Verified category",35,60));
                if(paymentMethod==method.Id)setup.Add(presentation);
                quote.MarkConsumed(id,now.AddSeconds(1));
                var trip=TripLifecycle.CreateSearching(id,r.ActorId,paymentMethod,quote);
                trip.Assign(1,c.ActorId,Guid.NewGuid(),now.AddSeconds(2));trip.MarkArrived(2,c.ActorId,now.AddSeconds(3));
                trip.MarkStarted(3,c.ActorId,now.AddSeconds(4));
                if(complete)trip.MarkCompleted(4,c.ActorId,new(id,4,Guid.NewGuid(),Guid.NewGuid(),2500,60,false,now.AddSeconds(94)),tariff,now.AddSeconds(94));
                setup.AddRange(quote,trip);
                return trip;
            }
            var cash=Trip(method.Id,true);
            var other=Trip(method.Id,true);
            var nonCash=Trip(Guid.NewGuid(),true);
            var ongoing=Trip(method.Id,false);
            await setup.SaveChangesAsync();
            var path=$"/api/v1/trips/{cash.Id}";
            Assert.Equal(HttpStatusCode.NotFound,(await stranger.GetAsync(path)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden,(await admin.GetAsync(path)).StatusCode);
            Assert.Equal(HttpStatusCode.Conflict,(await rider.GetAsync($"/api/v1/trips/{nonCash.Id}")).StatusCode);
            // Independent control issuer, not the rider or the recipient.
            var issuer=new UserAccount(Guid.NewGuid(),"admin:trip-granter","control",DateTimeOffset.UtcNow.AddMinutes(-5));
            var grant=new ResourceGrant(operatorSession.ActorId,"trp-01.getTrip","trip",cash.Id,issuer.Id,DateTimeOffset.UtcNow);
            setup.AddRange(issuer,grant);await setup.SaveChangesAsync();
            var before=await rider.GetFromJsonAsync<Trip>(path);
            Assert.NotNull(before);
            Assert.Equal("Actual rider",before.Rider.DisplayName);
            Assert.Equal("Actual captain",before.Captain!.DisplayName);
            Assert.Equal("Verified pickup",before.Pickup.FormattedAddress);
            Assert.Equal("Verified destination",before.Destination.FormattedAddress);
            Assert.Equal("Verified category",before.Quote.CategoryName);
            Assert.Equal(35,before.Quote.PickupEtaMinSeconds);
            Assert.Equal(60,before.Quote.PickupEtaMaxSeconds);
            Assert.Equal("completed",before.Status);
            Assert.Equal("pending",before.PaymentStatus);
            Assert.Equal(5,before.Timeline.Count);
            Assert.Equal(new Money(660,"YER"),before.FinalFare);
            Assert.Equal(HttpStatusCode.OK,(await captain.GetAsync(path)).StatusCode);
            Assert.Equal(HttpStatusCode.OK,(await admin.GetAsync(path)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden,(await admin.GetAsync($"/api/v1/trips/{other.Id}")).StatusCode);
            grant.Revoke(issuer.Id,1,DateTimeOffset.UtcNow);await setup.SaveChangesAsync();
            Assert.Equal(HttpStatusCode.Forbidden,(await admin.GetAsync(path)).StatusCode);
            async Task<HttpResponseMessage> Confirm(HttpClient client,Guid id,long version,string key)
            {
                using var request=new HttpRequestMessage(HttpMethod.Post,$"/api/v1/trips/{id}/cash-confirmation");
                request.Headers.TryAddWithoutValidation("If-Match",$"\"{version}\"");
                request.Headers.TryAddWithoutValidation("Idempotency-Key",key);
                return await client.SendAsync(request);
            }
            const string key="cash-confirmation-test-123";
            Assert.Equal(HttpStatusCode.Forbidden,(await Confirm(rider,cash.Id,5,key)).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound,(await Confirm(stranger,cash.Id,5,key)).StatusCode);
            Assert.Equal(HttpStatusCode.PreconditionFailed,(await Confirm(captain,cash.Id,4,key)).StatusCode);
            Assert.Equal(HttpStatusCode.Conflict,(await Confirm(captain,ongoing.Id,4,key)).StatusCode);
            Assert.Equal(HttpStatusCode.Conflict,(await Confirm(captain,nonCash.Id,5,key)).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest,(await Confirm(captain,cash.Id,5,"short")).StatusCode);
            // No external fare charge may be reserved for a direct cash trip.
            var proof=new ApprovedPayment(Guid.NewGuid(),Guid.NewGuid(),Guid.NewGuid(),cash.Id,r.ActorId,
                PaymentKind.Fare,null,660,0,"YER");
            await using(var db=new NuqlaDbContext(options.Options))
            {
                var payment=new PaymentService(db,TimeProvider.System,new Approval(proof),new NoVerifier());
                Assert.Equal(409,(await Assert.ThrowsAsync<AppFault>(()=>payment.ReserveAsync(actor,PaymentKind.Fare,proof.ReferenceId,default))).Status);
            }
            // Actual first persisted duty observation, not a fabricated
            // backdated shift. The reporting period begins at its known time.
            var duty=new CaptainDuty(c.ActorId);
            duty.GoOnline(1,true,new FleetVehicle(Guid.NewGuid(),c.ActorId,category,4,VehicleApproval.Approved),
                DateTimeOffset.UtcNow);
            setup.Add(new FleetDutyRecord(duty));await setup.SaveChangesAsync();
            var baseline=await setup.Set<DutyObservation>().AsNoTracking().SingleAsync(x=>x.CaptainId==c.ActorId);
            var responses=await Task.WhenAll(Confirm(captain,cash.Id,5,key),Confirm(captain,cash.Id,5,key));
            Assert.All(responses,x=>Assert.Equal(HttpStatusCode.OK,x.StatusCode));
            var first=await responses[0].Content.ReadFromJsonAsync<TripCashConfirmation>();
            var second=await responses[1].Content.ReadFromJsonAsync<TripCashConfirmation>();
            Assert.Equal(first,second);Assert.Equal(cash.Id,first!.TripId);
            Assert.Equal(new Money(660,"YER"),first.Amount);
            using(var response=await rider.GetAsync(path))
            {
                Assert.Equal(HttpStatusCode.OK,response.StatusCode);
                Assert.Equal("\"6\"",response.Headers.ETag?.Tag);
                var after=await response.Content.ReadFromJsonAsync<Trip>();
                Assert.Equal("succeeded",after!.PaymentStatus);
                Assert.Equal(6,after.Version);
                Assert.Equal(before.ReferenceNumber,after.ReferenceNumber);
                Assert.Equal(before.Timeline.Select(e=>e.Status),after.Timeline.Select(e=>e.Status));
            }
            Assert.Equal(HttpStatusCode.Conflict,(await Confirm(captain,other.Id,5,key)).StatusCode);
            Assert.Equal(HttpStatusCode.Conflict,(await Confirm(captain,cash.Id,6,key)).StatusCode);
            Assert.Equal(HttpStatusCode.Conflict,(await Confirm(captain,cash.Id,6,"different-cash-key-123")).StatusCode);
            setup.ChangeTracker.Clear();
            var saved=await setup.Set<TripLifecycle>().AsNoTracking().SingleAsync(x=>x.Id==cash.Id);
            Assert.Equal(6,saved.Version);Assert.Equal(first.ConfirmedAt,saved.CashConfirmedAt);
            Assert.Equal(5,saved.CashConfirmationRequestVersion);Assert.Equal(64,saved.CashConfirmationKeyHash!.Length);
            Assert.NotEqual(saved.QuotedFareMinor,saved.FinalFareMinor);
            Assert.Empty(await setup.Set<PaymentOperation>().ToListAsync());
            Assert.Empty(await setup.Set<WalletPosting>().ToListAsync());
            Assert.Empty(await setup.Set<CaptainEarning>().ToListAsync());
            // Receipt authority is independent of the trip-read permission.
            var operatorLogin=await setup.Set<LoginSession>().AsNoTracking().SingleAsync(x=>x.ActorId==operatorSession.ActorId);
            var receiptOperator=new AuthenticatedActor(operatorSession.ActorId,operatorLogin.Id,"control",["trp-02.getReceipt"]);
            var operatorAccount=await setup.Set<UserAccount>().SingleAsync(x=>x.Id==operatorSession.ActorId);
            operatorAccount.SetPermissions(["trp-01.getTrip","trp-02.getReceipt"]);
            await setup.SaveChangesAsync();
            var captainLogin=await setup.Set<LoginSession>().AsNoTracking().SingleAsync(x=>x.ActorId==c.ActorId);
            var captainActor=new AuthenticatedActor(c.ActorId,captainLogin.Id,"captain",[]);
            await using(var check=new NuqlaDbContext(options.Options))
            {
                var reader=new Nuqla.Infrastructure.Trips.TripReadService(check,TimeProvider.System);
                var receipt=await reader.GetCashReceiptAsync(actor,cash.Id,default);
                Assert.Equal("NU-R-"+cash.Id.ToString("N"),receipt.ReceiptNumber);
                Assert.Equal(first.Amount,receipt.Paid);
                Assert.Equal(first.ConfirmedAt,receipt.IssuedAt);
                Assert.Equal(receipt,await reader.GetCashReceiptAsync(captainActor,cash.Id,default));
                Assert.Equal(403,(await Assert.ThrowsAsync<AppFault>(()=>reader.GetCashReceiptAsync(receiptOperator,cash.Id,default))).Status);
                var receiptGrant=new ResourceGrant(receiptOperator.Id,"trp-02.getReceipt","trip",cash.Id,issuer.Id,DateTimeOffset.UtcNow);
                setup.Add(receiptGrant);await setup.SaveChangesAsync();
                Assert.Equal(receipt,await reader.GetCashReceiptAsync(receiptOperator,cash.Id,default));
                Assert.Equal(403,(await Assert.ThrowsAsync<AppFault>(()=>reader.GetCashReceiptAsync(receiptOperator,other.Id,default))).Status);
                receiptGrant.Revoke(issuer.Id,1,DateTimeOffset.UtcNow);await setup.SaveChangesAsync();
                Assert.Equal(403,(await Assert.ThrowsAsync<AppFault>(()=>reader.GetCashReceiptAsync(receiptOperator,cash.Id,default))).Status);
                Assert.Equal(409,(await Assert.ThrowsAsync<AppFault>(()=>reader.GetCashReceiptAsync(actor,other.Id,default))).Status);
                Assert.Equal(409,(await Assert.ThrowsAsync<AppFault>(()=>reader.GetCashReceiptAsync(actor,nonCash.Id,default))).Status);
                var summary=await new Nuqla.Infrastructure.Finance.CashReconciliationService(check,TimeProvider.System)
                    .ReadAsync(now.AddMinutes(-1),DateTimeOffset.UtcNow,default);
                Assert.True(summary.Balanced);
                Assert.Equal(1,summary.ConfirmedTrips);
                Assert.Equal(1,summary.UnconfirmedTrips);
                Assert.Equal(660m,summary.AttestedGrossMinor);
                Assert.Equal(83m,summary.RecordedCommissionMinor);
                Assert.Equal(577m,summary.NetAfterCommissionMinor);
                var reportClock=new ReportingClock(DateTimeOffset.UtcNow.AddMinutes(4));
                var earnings=new CashEarningsService(check,reportClock,
                    new CashEarningsPolicy(Guid.NewGuid(),1,7,TimeSpan.FromMinutes(3)));
                var history=await earnings.ReadAsync(captainActor,baseline.ObservedAt,reportClock.GetUtcNow(),default);
                Assert.Equal(new Money(660,"YER"),history.Gross);
                Assert.Equal(new Money(83,"YER"),history.Commission);
                Assert.Equal(new Money(577,"YER"),history.Net);
                Assert.Equal(1,history.Trips);
                Assert.Equal(577,history.Daily.Sum(x=>x.Amount.MinorUnits));
                Assert.Equal(1,history.Daily.Sum(x=>x.Trips));
                var expectedSeconds=(baseline.LastHeartbeat!.Value.AddMinutes(3)-baseline.ObservedAt).TotalSeconds;
                Assert.Equal((int)Math.Floor(Math.Max(0,expectedSeconds)/60),history.OnlineMinutes);
                Assert.Equal(baseline.ObservedAt,history.From);
                Assert.Null(history.NetChangeBasisPoints);
                Assert.Equal(403,(await Assert.ThrowsAsync<AppFault>(()=>earnings.ReadAsync(actor,null,null,default))).Status);
                Assert.Equal(409,(await Assert.ThrowsAsync<AppFault>(()=>earnings.ReadAsync(captainActor,baseline.ObservedAt.AddMinutes(-1),
                    reportClock.GetUtcNow(),default))).Status);
                Assert.Equal(400,(await Assert.ThrowsAsync<AppFault>(()=>earnings.ReadAsync(captainActor,baseline.ObservedAt,null,default))).Status);
                var defaultPeriod=await earnings.ReadAsync(captainActor,null,null,default);
                Assert.Equal(history.From,defaultPeriod.From);
                Assert.Equal(history.Net,defaultPeriod.Net);
                Assert.Equal(history.OnlineMinutes,defaultPeriod.OnlineMinutes);
                var settlementPolicy=new CashSettlementPolicy(Guid.NewGuid(),1,100);
                async Task<Settlement> Prepare()
                {
                    await using var scopeDb=new NuqlaDbContext(options.Options);
                    return await new CashSettlementDraftService(scopeDb,reportClock,settlementPolicy)
                        .PrepareAsync(c.ActorId,history.From,history.To,default);
                }
                var drafts=await Task.WhenAll(Prepare(),Prepare());
                Assert.Equal(drafts[0],drafts[1]);
                var draft=drafts[0];
                Assert.Equal("pending",draft.Status);Assert.Equal(1,draft.Version);
                Assert.Equal(history.Gross,draft.Gross);Assert.Equal(history.Commission,draft.Commission);
                Assert.Equal(history.Net,draft.Net);Assert.Equal(history.Gross,draft.CashCollected);
                var settlements=new CashSettlementDraftService(check,reportClock,settlementPolicy);
                Assert.Equal(draft,await settlements.GetAsync(captainActor,draft.Id,default));
                Assert.Equal(409,(await Assert.ThrowsAsync<AppFault>(()=>settlements.PrepareAsync(c.ActorId,
                    history.From.AddSeconds(-1),history.To,default))).Status);
                Assert.Equal(403,(await Assert.ThrowsAsync<AppFault>(()=>settlements.GetAsync(actor,draft.Id,default))).Status);
                Assert.Equal(403,(await Assert.ThrowsAsync<AppFault>(()=>settlements.GetAsync(receiptOperator,draft.Id,default))).Status);
                Assert.Single(await check.Set<CashSettlementDraft>().AsNoTracking().ToListAsync());
                var line=Assert.Single(await check.Set<CashSettlementLine>().AsNoTracking().ToListAsync());
                Assert.Equal(cash.Id,line.TripId);Assert.Equal(draft.Id,line.SettlementId);
                Assert.Equal(first.ConfirmedAt,line.ConfirmedAt);
                var tamper=await Assert.ThrowsAsync<PostgresException>(()=>check.Database.ExecuteSqlRawAsync(
                    "UPDATE finance.cash_settlement_lines SET \"CommissionMinor\"=0"));
                Assert.Equal(PostgresErrorCodes.CheckViolation,tamper.SqlState);

                using var reviewClient=factory.CreateClient();
                var reviewerSession=await Seed(reviewClient,"control");
                var reviewerLogin=await setup.Set<LoginSession>().AsNoTracking().SingleAsync(x=>x.ActorId==reviewerSession.ActorId);
                var reviewer=new AuthenticatedActor(reviewerSession.ActorId,reviewerLogin.Id,"control",["id-02.decideApproval","id-02.getApproval"]);
                var reviewerAccount=await setup.Set<UserAccount>().SingleAsync(x=>x.Id==reviewer.Id);
                reviewerAccount.SetPermissions(["id-02.decideApproval","id-02.getApproval"]);
                operatorAccount.SetPermissions(["fin-01.requestSettlementApproval","id-02.decideApproval"]);
                var requester=receiptOperator with {Permissions=["fin-01.requestSettlementApproval","id-02.decideApproval"]};
                setup.Add(new ResourceGrant(requester.Id,"fin-01.requestSettlementApproval","settlement",draft.Id,issuer.Id,DateTimeOffset.UtcNow));
                await setup.SaveChangesAsync();
                var approvals=new CashSettlementApprovalService(check,reportClock,settlementPolicy,TimeSpan.FromMinutes(2));
                var requestKey=Guid.NewGuid().ToString("N");
                var requestApproval=new SettlementDecision("approve");
                var proposal=await approvals.RequestAsync(requester,draft.Id,1,requestKey,requestApproval,default);
                Assert.Equal("pending",proposal.Status);Assert.Equal(draft.Commission,proposal.Amount);
                Assert.Equal(proposal,await approvals.RequestAsync(requester,draft.Id,1,requestKey,requestApproval,default));
                Assert.Equal(409,(await Assert.ThrowsAsync<AppFault>(()=>approvals.RequestAsync(requester,draft.Id,1,
                    Guid.NewGuid().ToString("N"),requestApproval,default))).Status);
                setup.AddRange(new ResourceGrant(requester.Id,"id-02.decideApproval","approval",proposal.Id,issuer.Id,DateTimeOffset.UtcNow),
                    new ResourceGrant(reviewer.Id,"id-02.decideApproval","approval",proposal.Id,issuer.Id,DateTimeOffset.UtcNow),
                    new ResourceGrant(reviewer.Id,"id-02.getApproval","approval",proposal.Id,issuer.Id,DateTimeOffset.UtcNow));
                await setup.SaveChangesAsync();
                var decisionKey=Guid.NewGuid().ToString("N");
                var confirmation=new ApprovalConfirmation("approve",proposal.CommandDigest);
                Assert.Equal("self_approval_forbidden",(await Assert.ThrowsAsync<AppFault>(()=>approvals.DecideAsync(requester,
                    proposal.Id,1,decisionKey,confirmation,default))).Code);
                Assert.Equal("command_digest_mismatch",(await Assert.ThrowsAsync<AppFault>(()=>approvals.DecideAsync(reviewer,
                    proposal.Id,1,decisionKey,confirmation with {CommandDigest=new string('0',64)},default))).Code);
                var expired=new CashSettlementApprovalService(check,new ReportingClock(reportClock.GetUtcNow().AddMinutes(2)),settlementPolicy,TimeSpan.FromMinutes(2));
                Assert.Equal("approval_expired",(await Assert.ThrowsAsync<AppFault>(()=>expired.DecideAsync(reviewer,
                    proposal.Id,1,decisionKey,confirmation,default))).Code);
                async Task<Nuqla.Contracts.V1.Approval> Approve()
                {
                    await using var scopeDb=new NuqlaDbContext(options.Options);
                    return await new CashSettlementApprovalService(scopeDb,reportClock,settlementPolicy,TimeSpan.FromMinutes(2))
                        .DecideAsync(reviewer,proposal.Id,1,decisionKey,confirmation,default);
                }
                var approved=await Task.WhenAll(Approve(),Approve());
                Assert.Equal(approved[0],approved[1]);Assert.Equal("approved",approved[0].Status);
                Assert.Equal(2,approved[0].Version);
                Assert.Equal(approved[0],await approvals.GetAsync(reviewer,proposal.Id,default));
                Assert.Equal("approval_already_decided",(await Assert.ThrowsAsync<AppFault>(()=>approvals.DecideAsync(reviewer,
                    proposal.Id,1,Guid.NewGuid().ToString("N"),confirmation,default))).Code);
                Assert.Equal(1,await check.Set<CashSettlementApprovalDecision>().CountAsync());
                var reconciled=await settlements.GetAsync(captainActor,draft.Id,default);
                Assert.Equal("approved",reconciled.Status);Assert.Equal(2,reconciled.Version);
                Assert.Equal(draft.Commission,reconciled.Commission);
                Assert.Equal(reconciled,Assert.Single((await settlements.ListAsync(captainActor,null,1,default)).Items));
                await CashRemittanceChecks.RunAsync(check,setup,()=>new NuqlaDbContext(options.Options),settlementPolicy,reportClock,
                    captainActor,reviewer,issuer.Id,cash.Id,reconciled);
                await CaptainPerformanceChecks.RunAsync(()=>new NuqlaDbContext(options.Options),reportClock,captainActor,reviewer,cash.Id,other.Id,ongoing.Id);
                reconciled=await settlements.GetAsync(captainActor,draft.Id,default);
                // The checks gave the reviewer the collection permission only.
                reviewerAccount=await setup.Set<UserAccount>().SingleAsync(x=>x.Id==reviewer.Id);
                Assert.Equal(400,(await Assert.ThrowsAsync<AppFault>(()=>settlements.ListAsync(captainActor,Guid.NewGuid().ToString("N"),1,default))).Status);
                Assert.Equal(403,(await Assert.ThrowsAsync<AppFault>(()=>approvals.ListAsync(reviewer,null,1,default))).Status);
                reviewerAccount.SetPermissions(["id-02.decideApproval","id-02.getApproval","id-02.listApprovals","fin-01.listSettlements"]);
                await setup.SaveChangesAsync();
                Assert.Empty((await approvals.ListAsync(reviewer,null,1,default)).Items);
                Assert.Empty((await settlements.ListAsync(reviewer,null,1,default)).Items);
                var approvalListGrant=new ResourceGrant(reviewer.Id,"id-02.listApprovals","approval",proposal.Id,issuer.Id,DateTimeOffset.UtcNow);
                var settlementListGrant=new ResourceGrant(reviewer.Id,"fin-01.listSettlements","settlement",draft.Id,issuer.Id,DateTimeOffset.UtcNow);
                setup.AddRange(approvalListGrant,settlementListGrant);await setup.SaveChangesAsync();
                Assert.Equal(approved[0],Assert.Single((await approvals.ListAsync(reviewer,null,1,default)).Items));
                Assert.Equal(reconciled,Assert.Single((await settlements.ListAsync(reviewer,null,1,default)).Items));
                approvalListGrant.Revoke(issuer.Id,1,DateTimeOffset.UtcNow);
                settlementListGrant.Revoke(issuer.Id,1,DateTimeOffset.UtcNow);await setup.SaveChangesAsync();
                Assert.Empty((await approvals.ListAsync(reviewer,null,1,default)).Items);
                Assert.Empty((await settlements.ListAsync(reviewer,null,1,default)).Items);
                Assert.Equal(400,(await Assert.ThrowsAsync<AppFault>(()=>approvals.ListAsync(reviewer,proposal.Id.ToString("N"),1,default))).Status);
                Assert.Empty(await check.Set<CaptainEarning>().AsNoTracking().ToListAsync());
                Assert.Empty(await check.Set<WalletPosting>().AsNoTracking().ToListAsync());
            }
            var login=await setup.Set<LoginSession>().SingleAsync(x=>x.ActorId==c.ActorId);
            login.Revoke(DateTimeOffset.UtcNow);await setup.SaveChangesAsync();
            Assert.Equal(HttpStatusCode.Unauthorized,(await Confirm(captain,cash.Id,5,key)).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized,(await captain.GetAsync(path)).StatusCode);
        }
        finally{if(created)await setup.Database.EnsureDeletedAsync();}
    }
}
