using Microsoft.AspNetCore.TestHost;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Nuqla.Api.Composition;
using Nuqla.Api.Fleet;
using System.Net;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using System.Text.Json;
using Nuqla.Contracts.V1;

public class RouteRegistrationTests
{
    [Fact]
    public async Task RegisteredVersionedRoutesMatchDeclaredImplementationStatus()
    {
        await using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();
        using var resource = typeof(Health).Assembly.GetManifestResourceStream("Nuqla.OpenApi.V1")
            ?? throw new InvalidOperationException("Missing OpenAPI contract");
        using var contract = await JsonDocument.ParseAsync(resource);
        var actual = factory.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .OfType<RouteEndpoint>()
            .Where(e => (e.RoutePattern.RawText ?? "").StartsWith("/api/v1/", StringComparison.Ordinal))
            .SelectMany(e => (e.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods ?? [])
                .Select(m => m.ToUpperInvariant() + " " + e.RoutePattern.RawText!.Replace("{id:guid}", "{id}", StringComparison.Ordinal)))
            .ToHashSet(StringComparer.Ordinal);
        var implemented = new HashSet<string>(StringComparer.Ordinal);
        foreach (var path in contract.RootElement.GetProperty("paths").EnumerateObject())
            foreach (var method in path.Value.EnumerateObject())
                if (method.Value.GetProperty("x-implementation-status").GetString() == "implemented")
                    implemented.Add(method.Name.ToUpperInvariant() + " " + path.Name);
        Assert.Equal(implemented.Order().ToArray(), actual.Order().ToArray());
        Assert.Contains("GET /api/v1/health", actual);
    }

    // Routes anyone may call: health, sign-in, and the links a rider shares.
    private static readonly HashSet<string> PublicRoutes=new(StringComparer.Ordinal)
    {
        "GET /api/v1/health","POST /api/v1/auth/otp","POST /api/v1/auth/otp/verify","POST /api/v1/auth/admin",
        "POST /api/v1/auth/admin/activate","POST /api/v1/auth/refresh","GET /api/v1/shared-trip","GET /share","GET /invite/{code}"
    };

    [Fact]
    public async Task Every_route_of_a_fully_configured_host_refuses_a_caller_without_a_valid_session()
    {
        var settings=QualificationSettings();
        settings["CashCycle:EnableReassignment"]="true";
        settings["CashCycle:ReassignmentPolicyId"]=Guid.NewGuid().ToString();
        settings["CashCycle:ReassignmentPolicyVersion"]="1";
        settings["CashCycle:MaximumReassignments"]="2";
        settings["CashCycle:ReassignmentReasons:0"]="captain_unavailable";
        EnableDocuments(settings);
        EnableJoining(settings);
        EnablePayments(settings);
        await using var factory=new ConfiguredFactory(settings);
        using var client=factory.CreateClient();
        var routes=factory.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .SelectMany(e=>(e.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods??[]).Select(m=>(Method:m,Raw:e.RoutePattern.RawText!)))
            .ToArray();
        Assert.True(routes.Length>180);
        var mapped=routes.Select(r=>r.Method+" "+r.Raw).ToHashSet(StringComparer.Ordinal);
        Assert.Equal("",string.Join(", ",PublicRoutes.Where(r=>!mapped.Contains(r))));
        var accepted=new List<string>();
        foreach(var (method,raw) in routes.Where(r=>!PublicRoutes.Contains(r.Method+" "+r.Raw)))
        {
            var path=System.Text.RegularExpressions.Regex.Replace(raw,"\\{[^}]+\\}",Guid.NewGuid().ToString());
            foreach(var token in new string?[]{null,"forged-session-token"})
            {
                // A complete, well-formed request, so only the missing session can refuse it.
                using var request=new HttpRequestMessage(new HttpMethod(method),path);
                if(token!=null)request.Headers.Authorization=new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer",token);
                request.Headers.Add("Idempotency-Key",Guid.NewGuid().ToString());
                request.Headers.Add("If-Match","\"1\"");
                if(method is "POST" or "PUT")request.Content=new StringContent("{}",System.Text.Encoding.UTF8,"application/json");
                using var response=await client.SendAsync(request);
                if(response.StatusCode!=HttpStatusCode.Unauthorized)accepted.Add($"{(int)response.StatusCode} {method} {raw} {(token==null?"without a token":"with a forged token")}");
            }
        }
        Assert.Empty(accepted);
    }

    // Minimal Program reads configuration before Build. Deferred test-host
    // application callbacks run too late for composition; supply host config
    // through the deferred factory's startup arguments instead.
    private sealed class ConfiguredFactory(Dictionary<string,string?> settings):WebApplicationFactory<Program>
    {
        protected override IHost CreateHost(IHostBuilder builder)
        {
            builder.ConfigureHostConfiguration(c=>c.AddInMemoryCollection(settings));
            builder.UseEnvironment("Testing");
            return base.CreateHost(builder);
        }
    }

    internal static void EnableDocuments(Dictionary<string,string?> settings)
    {
        settings["CashCycle:EnableDocumentReview"]="true";
        settings["CashCycle:DocumentRejectionReasons:0"]="unclear";
        settings["Storage:Endpoint"]="https://storage.example.invalid";
        settings["Storage:Region"]="auto";
        settings["Storage:Bucket"]="nuqla-private";
        settings["Storage:AccessKeyId"]="qualification";
        settings["Storage:SecretAccessKey"]="qualification-only";
        settings["MalwareScanner:Host"]="scanner.example.invalid";
    }

    internal static readonly Guid TestCity=Guid.Parse("0f7a2c7e-6d0b-4b0a-9a55-1a2b3c4d5e6f");
    internal static void EnableJoining(Dictionary<string,string?> settings)
    {
        settings["CashCycle:EnableCaptainRegistration"]="true";
        settings["CashCycle:CaptainDocumentKinds:1"]="license";
        settings["CashCycle:IdentityDocumentKind"]="id";
        settings["CashCycle:DrivingLicenseDocumentKind"]="license";
        settings["CashCycle:Cities:0:Id"]=TestCity.ToString();
        settings["CashCycle:Cities:0:Name"]="صنعاء";
        settings["Identity:NationalNumberKey"]="qualification-only-national-number-key";
        settings["Support:Enabled"]="true";settings["Support:TimeZone"]="Asia/Aden";settings["Support:WeekStartsOn"]="Saturday";
        settings["Reporting:Enabled"]="true";settings["Reporting:TimeZone"]="Asia/Aden";settings["Reporting:TripsPerCaptainPerHour"]="2";
        settings["Reporting:ExportDirectory"]=AppContext.BaseDirectory;settings["Reporting:PublicOrigin"]="https://api.example.test";
        settings["Support:Phone"]="+9671000000";
        foreach(var (key,value) in new[]{("Enabled","true"),("FailedTopUps","5"),("DuplicateMinutes","3"),("QuickTransferMinutes","30"),("QuickTransferPercent","80"),
            ("MinimumMinor","500000"),("WithdrawalMultiple","3"),("PairTripsPerDay","4")})settings["Risk:"+key]=value;
        settings["Safety:Enabled"]="true";settings["Safety:ShareUrl"]="https://api.example.test/share";
        settings["Safety:ShareLifetimeSeconds"]="14400";settings["Safety:DeviationMarginMeters"]="1000";
        settings["CashCycle:SuspensionReasons:0"]="misconduct";
        settings["Promotions:Enabled"]="true";settings["Promotions:MaximumUsesPerRider"]="1";settings["Promotions:InviteUrl"]="https://api.example.test/invite/";
    }

    internal static void EnablePayments(Dictionary<string,string?> settings)
    {
        settings["Payments:Enabled"]="true";settings["Payments:Provider"]="Sandbox";settings["Payments:SandboxDelaySeconds"]="3";
        settings["Payments:MinimumMinor"]="10000";settings["Payments:MaximumMinor"]="50000000";settings["Payments:QuoteLifetimeSeconds"]="600";
    }

    internal static Dictionary<string,string?> QualificationSettings()=>new()
    {
        ["ConnectionStrings:Nuqla"]="Host=localhost;Database=nuqla_route_registration_test;Username=qualification;Password=unused",
        ["Maps:GoogleApiKey"]="qualification-only-no-provider-call",
        ["CashCycle:Enabled"]="true",
        ["CashCycle:DocumentPolicyId"]=Guid.NewGuid().ToString(),
        ["CashCycle:DocumentPolicyVersion"]="1",
        ["CashCycle:CaptainDocumentKinds:0"]="id",
        ["CashCycle:VehicleDocumentKinds:0"]="vehicle",
        ["CashCycle:PresenceSeconds"]="60",
        ["CashCycle:DemandLowBelowBasisPoints"]="5000",["CashCycle:DemandHighAtBasisPoints"]="10000",
        ["CashCycle:LocationMaximumAgeSeconds"]="30",
        ["CashCycle:LocationMaximumAccuracyMeters"]="50",
        ["CashCycle:PeakApplies"]="false",
        ["CashCycle:Passengers"]="2",
        ["CashCycle:QuoteLifetimeSeconds"]="300",
        ["CashCycle:MaximumRouteAgeSeconds"]="60",
        ["CashCycle:CandidateScanLimit"]="20",
        ["CashCycle:MaximumCategories"]="10",
        ["CashCycle:CancellationPolicyId"]=Guid.NewGuid().ToString(),
        ["CashCycle:CancellationPolicyVersion"]="1",
        ["CashCycle:CancellationQuoteLifetimeSeconds"]="60",
        ["CashCycle:CancellationReasons:0"]="changed",
        ["CashCycle:OfferLifetimeSeconds"]="60",
        ["CashCycle:MaximumOffersPerRevision"]="2",
        ["CashCycle:MaximumRenewalsPerCaptain"]="1",
        ["CashCycle:MeterPolicyId"]=Guid.NewGuid().ToString(),
        ["CashCycle:MeterPolicyVersion"]="1",
        ["CashCycle:MeterMaximumGapSeconds"]="30",
        ["CashCycle:MeterMaximumAccuracyMeters"]="10",
        ["CashCycle:MeterMaximumSpeedMetersPerSecond"]="50",
        ["CashCycle:MeterMaximumDurationSeconds"]="3600",
        ["CashCycle:MeterMaximumSamples"]="1000",
        ["CashCycle:MeterEndpointRadiusMeters"]="100",
        ["CashCycle:StartCodeSecret"]=Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)),
        ["CashCycle:ArrivalPolicyId"]=Guid.NewGuid().ToString(),
        ["CashCycle:ArrivalPolicyVersion"]="1",
        ["CashCycle:ArrivalRadiusMeters"]="100",
        ["CashCycle:StartCodeLifetimeSeconds"]="120",
        ["CashCycle:StartCodeAttemptLimit"]="3",
        ["CashCycle:EnableWorkers"]="false",
        ["CashFinance:Enabled"]="true",
        ["CashFinance:EarningsPolicyId"]=Guid.NewGuid().ToString(),
        ["CashFinance:EarningsPolicyVersion"]="1",
        ["CashFinance:DefaultDays"]="7",
        ["CashFinance:PresenceSeconds"]="60",
        ["CashFinance:SettlementPolicyId"]=Guid.NewGuid().ToString(),
        ["CashFinance:SettlementPolicyVersion"]="1",
        ["CashFinance:MaximumSettlementTrips"]="100",
        ["CashFinance:SettlementTimeZone"]="Asia/Aden",["CashFinance:SettlementWeekStartsOn"]="Saturday",
        ["CashFinance:ApprovalLifetimeSeconds"]="120"
    };

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Explicit_configured_host_maps_only_bounded_cash_operations_and_enforces_authentication(bool reassign)
    {
        var settings=QualificationSettings();
        if(reassign)
        {
            settings["CashCycle:EnableReassignment"]="true";
            settings["CashCycle:ReassignmentPolicyId"]=Guid.NewGuid().ToString();
            settings["CashCycle:ReassignmentPolicyVersion"]="1";
            settings["CashCycle:MaximumReassignments"]="2";
            settings["CashCycle:ReassignmentReasons:0"]="captain_unavailable";
            EnableDocuments(settings);
            EnableJoining(settings);
            EnablePayments(settings);
        }
        await using var factory=new ConfiguredFactory(settings);
        using var client=factory.CreateClient();
        using var stream=typeof(Health).Assembly.GetManifestResourceStream("Nuqla.OpenApi.V1")!;
        using var contract=await JsonDocument.ParseAsync(stream);
        var actual=factory.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Where(e=>(e.RoutePattern.RawText??"").StartsWith("/api/v1/",StringComparison.Ordinal))
            .SelectMany(e=>(e.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods??[])
                .Select(m=>m.ToUpperInvariant()+" "+e.RoutePattern.RawText!.Replace("{id:guid}","{id}",StringComparison.Ordinal)))
            .ToArray();
        var allowed=new HashSet<string>(StringComparer.Ordinal)
        {
            "getCaptain","setHomewardMode","listCaptains","getFleetManagementSummary","getVehicleFleetSummary","listCaptainDocuments","getCaptainById","setAvailability","quoteFare","quoteFareOptions","bookTrip","quoteCancellation",
            "transitionTrip","listTrips","listOffers","acceptOffer","rejectOffer","getTripStartCode","updateLocation","getTripLocation","getTripRoute","rateTrip","listReceivedRatings",
            "getReceipt","getEarnings","listExpenses","addExpense","deleteExpense","getExpenseSummary","getCaptainPerformance","getLastShift","getTripFinancialSummary","getSettlement","listSettlements","decideSettlement","requestSettlementApproval",
            "getApproval","listApprovals","decideApproval"
        };
        if(reassign)allowed.UnionWith(["shareTrip","revokeShare","resolveSharedTrip","createIncident","listIncidents","getIncident","resolveIncident","assignIncident","getSafetySummary","reassignTrip","listDispatchCandidates","createDocumentUpload",
            "completeDocumentUpload","getDocumentUploadState","submitDocument","listDocuments","getAttachmentAccess","reviewDocument","reviewCaptain",
            "reviewVehicle","listCities","registerCaptain","submitCaptainIdentity","updateVehicle",
            "listStaff","createStaff","updateStaff","listStaffRoles","updateStaffRole","activateStaff","listAudit","getAuditDetail",
            "createTicket","listTickets","getTicket","updateTicket","addTicketMessage","closeTicket","getSupportSummary","getSupportContact",
            "createAttachmentUpload","completeAttachmentUpload","getAttachmentUploadState","previewNotification","sendNotification","getDemandForecast","changeCaptainAccount","systemStatus","getSecurityPolicy","updateSecurityPolicy","listDispatchRules","updateDispatch","requestDeletion","requestDeletionChallenge","requestPhoneChange","confirmPhoneChange","listRiders","getRiderWallet","getRider","changeRiderAccount","updatePricing","requestPricingApproval","updateCategory","requestCategoryApproval","listZones","createZone","updateZone","requestZoneApproval","listZoneRequests","getFleetSnapshot","getDemandMap",
            "getDashboard","getAnalyticsSummary","getTripReport","getRevenueReport","getPaymentReport","getCaptainReport","getRiderReport","createExport","getExport","queryReport","getFinancialDashboard",
            "listPromotions","createPromotion","updatePromotion","checkCoupon","getReferral","redeemReferral","listIncentives",
            "listAvailablePaymentProviders","quoteTopUp","createTopUp","quoteTransfer","transferFunds","createPayment","createTip","listPayments","getPayment","getPaymentReceipt",
            "getTripEvents","createTripContact","listPayoutMethods","createPayoutMethod","updatePayoutMethod","requestWithdrawal","listWithdrawals","getWithdrawal","decideWithdrawal",
            "createRefund","listRefunds","decideRefund","getPaymentOperationsSummary","listPaymentProviders","getPaymentProvider","updatePaymentProvider",
            "listReconciliations","getReconciliation","decideReconciliation",
            "listSettings","updateSetting","listFraudReviews","getFraudReview","decideFraudReview"]);
        var expected=new List<string>();
        foreach(var path in contract.RootElement.GetProperty("paths").EnumerateObject())
            foreach(var method in path.Value.EnumerateObject())
                if(method.Value.GetProperty("x-implementation-status").GetString()=="implemented"||
                    allowed.Contains(method.Value.GetProperty("operationId").GetString()!))
                    expected.Add(method.Name.ToUpperInvariant()+" "+path.Name);
        Assert.Equal(expected.Order().ToArray(),actual.Order().ToArray());
        Assert.Equal(reassign?187:64,actual.Length);
        Assert.Equal(reassign?HttpStatusCode.Unauthorized:HttpStatusCode.NotFound,
            (await client.PostAsync($"/api/v1/trips/{Guid.NewGuid()}/reassign",null)).StatusCode);
        Assert.Equal(reassign?HttpStatusCode.Unauthorized:HttpStatusCode.NotFound,
            (await client.GetAsync($"/api/v1/trips/{Guid.NewGuid()}/candidates")).StatusCode);
        foreach(var path in new[]{"/api/v1/captains/me","/api/v1/offers","/api/v1/earnings","/api/v1/trips",
            "/api/v1/settlements","/api/v1/approvals",$"/api/v1/trips/{Guid.NewGuid()}/receipt",
            $"/api/v1/trips/{Guid.NewGuid()}/location",$"/api/v1/trips/{Guid.NewGuid()}/route"})
            Assert.Equal(HttpStatusCode.Unauthorized,(await client.GetAsync(path)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,(await client.PostAsync($"/api/v1/settlements/{Guid.NewGuid()}/decision",null)).StatusCode);
        Assert.Equal(reassign?HttpStatusCode.Unauthorized:HttpStatusCode.NotFound,(await client.PostAsync("/api/v1/withdrawals",null)).StatusCode);
        Assert.Equal(reassign?HttpStatusCode.Unauthorized:HttpStatusCode.NotFound,(await client.PostAsync("/api/v1/payments",null)).StatusCode);
        // This host has no database, so no value has been changed from the control app.
        await using var resolved=factory.WithWebHostBuilder(b=>b.ConfigureTestServices(services=>
            services.AddSingleton(new Nuqla.Infrastructure.Administration.LiveSettings(()=>[]))));
        await using var scope=resolved.Services.CreateAsyncScope();
        // Verify the real dependency graph, not only route registration.
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<Nuqla.Infrastructure.Trips.TripTransitionService>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<Nuqla.Application.Geography.TripTrackingService>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<Nuqla.Infrastructure.Dispatch.DispatchSweepService>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<Nuqla.Infrastructure.Fleet.VerifiedCaptainDutyService>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<Nuqla.Infrastructure.Finance.CashSettlementApprovalService>());
        Assert.Equal(reassign,scope.ServiceProvider.GetService<Nuqla.Infrastructure.Trips.TripReassignmentService>() is not null);
        Assert.Equal(reassign,scope.ServiceProvider.GetService<Nuqla.Infrastructure.Trips.TripCandidateService>() is not null);
    }

    [Fact]
    public void Explicit_worker_configuration_registers_all_four_bounded_workers()
    {
        var settings=QualificationSettings();
        settings["CashCycle:EnableWorkers"]="true";
        settings["CashCycle:DispatchIntervalSeconds"]="2";
        settings["CashCycle:DispatchTickBudgetSeconds"]="1";
        settings["CashCycle:DispatchMaximumSteps"]="10";
        settings["CashCycle:FleetMaintenanceIntervalSeconds"]="30";
        settings["CashCycle:FleetMaintenancePageTimeoutSeconds"]="5";
        settings["CashCycle:FleetMaintenanceBatchSize"]="20";
        var builder=WebApplication.CreateBuilder(new WebApplicationOptions{EnvironmentName="Testing"});
        builder.Configuration.AddInMemoryCollection(settings);
        builder.AddNuqla();builder.Services.AddFleetCatalog();
        builder.Services.AddScoped<Nuqla.Infrastructure.Trips.TripReadService>();
        builder.Services.AddScoped<Nuqla.Infrastructure.Trips.CashConfirmationService>();
        var configured=CashCycleComposition.Configure(builder);
        Assert.True(configured.Trips&&configured.Finance);
        var workers=builder.Services.Where(d=>d.ServiceType==typeof(IHostedService)).Select(d=>d.ImplementationType).ToArray();
        Assert.Contains(typeof(Nuqla.Api.Dispatch.DispatchCycleWorker),workers);
        Assert.Contains(typeof(Nuqla.Api.Fleet.FleetAutoResumeScheduler),workers);
        Assert.Contains(typeof(Nuqla.Api.Fleet.FleetHomewardExpiryScheduler),workers);
        Assert.Contains(typeof(Nuqla.Api.Fleet.FleetEligibilityReconciliationScheduler),workers);
    }

    [Fact]
    public void Cash_host_rejects_missing_policy_and_unqualified_production_configuration()
    {
        var settings=QualificationSettings();
        var incomplete=WebApplication.CreateBuilder(new WebApplicationOptions{EnvironmentName="Testing"});
        settings.Remove("CashCycle:StartCodeSecret");
        incomplete.Configuration.AddInMemoryCollection(settings);
        incomplete.AddNuqla();incomplete.Services.AddFleetCatalog();
        Assert.Throws<InvalidOperationException>(()=>CashCycleComposition.Configure(incomplete));
        var production=WebApplication.CreateBuilder(new WebApplicationOptions{EnvironmentName="Production"});
        production.Configuration.AddInMemoryCollection(QualificationSettings());
        production.AddNuqla();production.Services.AddFleetCatalog();
        Assert.Throws<InvalidOperationException>(()=>CashCycleComposition.Configure(production));
    }

    /// <summary>The published key template and policy file must really start the host.</summary>
    [Fact]
    public void PublishedDeploymentFilesConfigureTheProductionHost()
    {
        var root=new DirectoryInfo(AppContext.BaseDirectory);
        while(root is not null&&!File.Exists(Path.Combine(root.FullName,"infra/docker/policy.env")))root=root.Parent;
        Assert.NotNull(root);
        Dictionary<string,string?> Read(string name)=>File.ReadAllLines(Path.Combine(root.FullName,"infra/docker",name))
            .Where(l=>l.Length>0&&l[0]!='#').Select(l=>l.Split('=',2)).ToDictionary(l=>l[0].Replace("__",":",StringComparison.Ordinal),l=>(string?)l[1]);
        var settings=Read("policy.env");
        var template=Read(".env.example");
        // Nothing secret may ever be filled in inside the committed template.
        Assert.Equal(["CashCycle:ProductionApproved","Push:Enabled","Sms:Provider","Storage:Region"],
            template.Where(x=>x.Value!="").Select(x=>x.Key).Order().ToArray());
        var entered=new Dictionary<string,string?>
        {
            ["Identity:OtpHashKey"]=Convert.ToHexString(RandomNumberGenerator.GetBytes(32)),
            ["CashCycle:StartCodeSecret"]=Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)),
            ["Identity:NationalNumberKey"]=Convert.ToHexString(RandomNumberGenerator.GetBytes(32)),
            ["Sms:Twilio:AccountSid"]="AC"+new string('0',32),["Sms:Twilio:AuthToken"]=new string('0',32),
            ["Sms:Twilio:Sender"]="NUQLA",["Maps:GoogleApiKey"]="unused",
            ["Storage:Endpoint"]="https://storage.example.invalid",["Storage:Bucket"]="nuqla-private",
            ["Storage:AccessKeyId"]="unused",["Storage:SecretAccessKey"]="unused",
            ["Support:Phone"]="+9671000000",["NUQLA_API_DOMAIN"]="api.example.invalid",["NUQLA_POSTGRES_PASSWORD"]="unused",["NUQLA_FIREBASE_SERVICE_ACCOUNT"]="",
            ["CashFinance:Collection:Transfer:Name"]="شركة حوالات",["CashFinance:Collection:Transfer:Beneficiary"]="نقلة",["CashFinance:Collection:Transfer:Account"]="0000",["CashFinance:Collection:Wallet:Name"]="محفظة",["CashFinance:Collection:Wallet:Beneficiary"]="نقلة",["CashFinance:Collection:Wallet:Account"]="0000",["CashFinance:Collection:Office:Address"]="صنعاء",["CashFinance:Collection:Office:Hours"]="8 - 4",
            ["CashFinance:WeeklyGoal:Trips"]="80",["CashFinance:WeeklyGoal:RewardMinor"]="500000",
            ["Promotions:AndroidAppUrl"]="https://play.google.com/store/apps/details?id=example",["Promotions:AppleAppUrl"]="https://apps.apple.com/app/id1",
            ["CashCycle:ProductionApproved"]="true"
        };
        Assert.All(entered.Keys,k=>Assert.Contains(k,template.Keys));
        Assert.All(template.Where(x=>x.Value==""),x=>Assert.Contains(x.Key,entered.Keys));
        foreach(var (key,value) in template.Concat(entered))settings[key]=value;
        // Supplied by compose.production.yaml.
        settings["ConnectionStrings:Nuqla"]="Host=postgres;Database=nuqla;Username=nuqla;Password=unused";
        settings["Identity:KeyDirectory"]="/var/lib/nuqla/keys";
        settings["AllowedHosts"]="api.example.invalid";settings["MalwareScanner:Host"]="clamav";
        settings["Safety:ShareUrl"]="https://api.example.invalid/share";
        settings["Reporting:PublicOrigin"]="https://api.example.invalid";
        settings["Promotions:InviteUrl"]="https://api.example.invalid/invite/";
        // The image provides this directory on a volume; this machine does not have it.
        Assert.Equal("/var/lib/nuqla/reports",settings["Reporting:ExportDirectory"]);
        settings["Reporting:ExportDirectory"]=AppContext.BaseDirectory;
        var builder=WebApplication.CreateBuilder(new WebApplicationOptions{EnvironmentName="Production"});
        builder.Configuration.AddInMemoryCollection(settings);
        builder.AddNuqla();builder.Services.AddFleetCatalog();
        Nuqla.Api.Support.SupportServiceRegistration.AddSupportRepository(builder.Services);
        builder.Services.AddScoped<Nuqla.Infrastructure.Trips.TripReadService>();
        builder.Services.AddScoped<Nuqla.Infrastructure.Trips.CashConfirmationService>();
        var composition=CashCycleComposition.Configure(builder);
        Assert.True(composition.Trips&&composition.Finance);
        Assert.Contains(builder.Services,s=>s.ServiceType==typeof(Nuqla.Infrastructure.CaptainOnboarding.CaptainDocumentService));
        Assert.Contains(builder.Services,s=>s.ServiceType==typeof(Nuqla.Application.Reporting.ReportExportService));
        Assert.Contains(builder.Services,s=>s.ServiceType==typeof(Nuqla.Application.Pricing.CoordinatedCouponFareParticipant));
        Assert.Contains(builder.Services,s=>s.ServiceType==typeof(Nuqla.Application.Finance.CashWeeklyGoal));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("CashCycle:ProductionApproved")]
    [InlineData("Sms:Provider")]
    [InlineData("Identity:OtpHashKey")]
    [InlineData("Identity:KeyDirectory")]
    [InlineData("AllowedHosts")]
    public void ProductionStartsOnlyWithRealProvidersStableKeysAndExplicitApproval(string? missing)
    {
        var settings=QualificationSettings();
        settings["CashCycle:ProductionApproved"]="true";
        settings["Sms:Provider"]="Twilio";
        settings["Sms:Twilio:AccountSid"]="AC"+new string('0',32);
        settings["Sms:Twilio:AuthToken"]=new string('0',32);
        settings["Sms:Twilio:Sender"]="NUQLA";
        settings["Identity:OtpHashKey"]=new string('k',32);
        settings["Identity:KeyDirectory"]=Path.Combine(Path.GetTempPath(),"nuqla-unused-keys");
        settings["AllowedHosts"]="api.example.invalid";
        if(missing is not null)settings[missing]=missing=="AllowedHosts"?"*":"";
        var builder=WebApplication.CreateBuilder(new WebApplicationOptions{EnvironmentName="Production"});
        builder.Configuration.AddInMemoryCollection(settings);
        builder.AddNuqla();builder.Services.AddFleetCatalog();
        builder.Services.AddScoped<Nuqla.Infrastructure.Trips.TripReadService>();
        if(missing is null)Assert.True(CashCycleComposition.Configure(builder).Trips);
        else Assert.Contains(missing,Assert.Throws<InvalidOperationException>(()=>CashCycleComposition.Configure(builder)).Message);
    }
}
