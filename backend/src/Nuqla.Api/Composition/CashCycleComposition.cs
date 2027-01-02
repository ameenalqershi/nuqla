using Nuqla.Api.Administration;
using Nuqla.Application.Geography;
using System.Security.Cryptography;
using Nuqla.Infrastructure.Finance;
using Nuqla.Api.Promotions;
using Nuqla.Api.CaptainOnboarding;
using Nuqla.Api.Dispatch;
using Nuqla.Api.Finance;
using Nuqla.Api.Fleet;
using Nuqla.Api.Geography;
using Nuqla.Api.Identity;
using Nuqla.Api.Messaging;
using Nuqla.Api.Payments;
using Nuqla.Api.Pricing;
using Nuqla.Api.Reporting;
using Nuqla.Api.Profiles;
using Nuqla.Api.Safety;
using Nuqla.Api.Support;
using Nuqla.Api.Trips;
using Nuqla.Application.CaptainOnboarding;
using Nuqla.Application.Common;
using Nuqla.Application.Dispatch;
using Nuqla.Application.Finance;
using Nuqla.Application.Fleet;
using Nuqla.Application.Identity;
using Nuqla.Application.Pricing;
using Nuqla.Application.Trips;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Geography;
using Nuqla.Infrastructure.CaptainOnboarding;
using Nuqla.Infrastructure.Persistence;

namespace Nuqla.Api.Composition;

/// <summary>One real, explicitly configured host composition for the bounded
/// cash lifecycle. Default Program still exposes only its qualified manifest.
/// No seed data, permissive evidence, default commercial values or fake map
/// provider. Outside Development and Testing the host starts only with real
/// providers, stable keys and the owner's explicit approval.</summary>
public sealed record CashCycleComposition(bool Trips,bool Finance)
{
    public static CashCycleComposition Configure(WebApplicationBuilder builder)
    {
        var configuration=builder.Configuration;
        var cycle=configuration.GetSection("CashCycle");
        var finance=configuration.GetSection("CashFinance");
        var trips=cycle.GetValue<bool?>("Enabled")??false;
        var financial=finance.GetValue<bool?>("Enabled")??false;
        if(!trips&&!financial)return new(false,false);
        if(!builder.Environment.IsDevelopment()&&!builder.Environment.IsEnvironment("Testing"))
            RequireProduction(builder,cycle);
        if(string.IsNullOrWhiteSpace(configuration.GetConnectionString("Nuqla")))
            throw new InvalidOperationException("Explicit Nuqla database configuration required.");
        if(builder.Environment.IsDevelopment()&&
            (configuration["Sms:Provider"]!="Development"||string.IsNullOrWhiteSpace(configuration["Sms:OutboxDirectory"])))
            throw new InvalidOperationException("Private development SMS outbox required.");
        if(trips)RegisterTrips(builder,cycle);
        if(financial)
        {
            if(trips&&Seconds(finance,"PresenceSeconds")!=Seconds(cycle,"PresenceSeconds"))
                throw new InvalidOperationException("Cash reporting presence policy must match the trip lifecycle.");
            builder.Services.AddScoped<CaptainExpenseService>();
            builder.Services.AddSingleton(Nuqla.Application.Administration.CaptainLevels.Initial);
            builder.Services.AddScoped<CaptainPerformanceService>();
            builder.Services.AddCashEarnings(new CashEarningsPolicy(
                Required<Guid>(finance,"EarningsPolicyId"),Required<long>(finance,"EarningsPolicyVersion"),
                Required<int>(finance,"DefaultDays"),Seconds(finance,"PresenceSeconds")));
            builder.Services.AddCashSettlementApprovals(new CashSettlementPolicy(
                Required<Guid>(finance,"SettlementPolicyId"),Required<long>(finance,"SettlementPolicyVersion"),
                Required<int>(finance,"MaximumSettlementTrips")),Seconds(finance,"ApprovalLifetimeSeconds"),
                CashCollectionChannels.Read(key=>finance["Collection:"+key]));
            if(finance["SettlementTimeZone"] is {Length:>0} settlementZone)
            {
                if(!TimeZoneInfo.TryFindSystemTimeZoneById(settlementZone,out var zone))
                    throw new InvalidOperationException("CashFinance:SettlementTimeZone must name a known time zone.");
                var week=new CashSettlementWeek(zone,Required<DayOfWeek>(finance,"SettlementWeekStartsOn"));
                if(CashWeeklyGoal.Read(finance["WeeklyGoal:Trips"],finance["WeeklyGoal:RewardMinor"],week) is {} goal)
                    builder.Services.AddSingleton(goal);
                builder.Services.AddCashSettlementCycle(week,
                    trips&&Required<bool>(cycle,"EnableWorkers"));
            }
        }
        if(configuration.GetValue<bool?>("Payments:Enabled")==true)
        {
            if(!trips||!financial)throw new InvalidOperationException("Electronic payments require CashCycle and CashFinance.");
            builder.Services.AddElectronicPayments(configuration.GetSection("Payments"),Required<bool>(cycle,"EnableWorkers"));
        }
        builder.Services.AddLiveValues();
        return new(trips,financial);
    }

    private static void RequireProduction(WebApplicationBuilder builder,IConfigurationSection cycle)
    {
        var c=builder.Configuration;
        if(c.GetValue<bool?>("Payments:Enabled")==true&&c["Payments:Provider"]=="Sandbox")
            throw new InvalidOperationException("The sandbox payment provider moves no real money and runs only in Development and Testing. Set Payments:Enabled=false until a provider is contracted.");
        var missing=new List<string>();
        if(cycle.GetValue<bool?>("ProductionApproved")!=true)missing.Add("CashCycle:ProductionApproved");
        if(string.IsNullOrWhiteSpace(c["Sms:Provider"])||c["Sms:Provider"]=="Development")missing.Add("Sms:Provider");
        if(System.Text.Encoding.UTF8.GetByteCount(c["Identity:OtpHashKey"]??"")<32)missing.Add("Identity:OtpHashKey");
        // Lost protection keys would silently lock every administrator out.
        if(c["Identity:KeyDirectory"] is not {Length:>0} keys||!Path.IsPathFullyQualified(keys))missing.Add("Identity:KeyDirectory");
        if(string.IsNullOrWhiteSpace(c["AllowedHosts"])||c["AllowedHosts"]!.Contains('*'))missing.Add("AllowedHosts");
        if(missing.Count>0)throw new InvalidOperationException("Production is not ready. Set: "+string.Join(", ",missing));
    }

    private static void RegisterTrips(WebApplicationBuilder builder,IConfigurationSection c)
    {
        if(string.IsNullOrWhiteSpace(builder.Configuration["Maps:GoogleApiKey"]))
            throw new InvalidOperationException("Configured Google Maps provider key required.");
        var services=builder.Services;
        var documents=new DocumentRequirements(Required<Guid>(c,"DocumentPolicyId"),
            Required<long>(c,"DocumentPolicyVersion"),RequiredArray(c,"CaptainDocumentKinds"),
            RequiredArray(c,"VehicleDocumentKinds"));
        services.AddSingleton(documents);
        services.AddScoped<IFleetReviewEvidenceSource>(s=>new CaptainReviewStore(
            s.GetRequiredService<NuqlaDbContext>(),documents,s.GetRequiredService<TimeProvider>()));
        services.AddVerifiedFleetEligibility();
        var presence=Seconds(c,"PresenceSeconds");
        var locationAge=Seconds(c,"LocationMaximumAgeSeconds");
        var accuracy=Required<double>(c,"LocationMaximumAccuracyMeters");
        if(presence<=TimeSpan.Zero||presence>TimeSpan.FromHours(1)||locationAge<=TimeSpan.Zero||
            locationAge>presence||!double.IsFinite(accuracy)||accuracy is <=0 or >1000)
            throw new InvalidOperationException("Bounded location/presence policy required.");
        services.AddGeographyTracking(new LocationAcceptancePolicy(locationAge,TimeSpan.Zero,accuracy));
        services.AddTripTracking<Nuqla.Infrastructure.Trips.TripReadService>();
        var peak=Required<bool>(c,"PeakApplies");
        var passengers=Required<int>(c,"Passengers");
        if(passengers is <1 or >20)throw new InvalidOperationException("Explicit supported passenger policy required.");
        // FareRequest contains no passenger count or peak field. The current
        // bounded product policy must therefore be deliberately configured;
        // do not infer a count from the chosen category or device.
        services.AddSingleton<IFareRequestPolicyAuthority>(new ExplicitFarePolicy(passengers,peak));
        var limits=new FareRequestLimits(Seconds(c,"QuoteLifetimeSeconds"),
            Seconds(c,"MaximumRouteAgeSeconds"),presence,Required<int>(c,"CandidateScanLimit"),
            Required<int>(c,"MaximumCategories"));
        limits.Validate();
        if(limits.Lifetime>TimeSpan.FromMinutes(15)||limits.MaximumRouteAge>TimeSpan.FromMinutes(5))
            throw new InvalidOperationException("Bounded fare lifetime and route age required.");
        services.AddVerifiedFareRequests(limits);
        if(builder.Configuration.GetValue<bool?>("Promotions:Enabled")==true)services.AddPromotions(builder.Configuration.GetSection("Promotions"),Required<bool>(c,"EnableWorkers"));
        services.AddCashTripBooking();
        services.AddCashTripRatings();
        services.AddPreStartCancellation(new PreStartCancellationPolicy(
            Required<Guid>(c,"CancellationPolicyId"),Required<long>(c,"CancellationPolicyVersion"),
            Seconds(c,"CancellationQuoteLifetimeSeconds"),presence,RequiredArray(c,"CancellationReasons")));
        services.AddVerifiedDispatch(new DispatchBatchPolicy(
            new DispatchIssuancePolicy(Seconds(c,"OfferLifetimeSeconds"),presence,limits.ScanLimit),
            Required<int>(c,"MaximumOffersPerRevision"),Required<int>(c,"MaximumRenewalsPerCaptain")));
        services.AddVerifiedCaptainDuty();
        services.AddScoped<CaptainDirectoryService>();
        var meter=new MeteredTripPolicy(Required<Guid>(c,"MeterPolicyId"),Required<long>(c,"MeterPolicyVersion"),
            Required<int>(c,"MeterMaximumGapSeconds"),Required<double>(c,"MeterMaximumAccuracyMeters"),
            Required<double>(c,"MeterMaximumSpeedMetersPerSecond"),Required<int>(c,"MeterMaximumDurationSeconds"),
            Required<int>(c,"MeterMaximumSamples"),Required<double>(c,"MeterEndpointRadiusMeters"),peak,
            c.GetValue<int?>("MeterStaffCompletionAfterSeconds")??300);
        meter.Validate();
        if(meter.MaximumAccuracyMeters>accuracy||TimeSpan.FromSeconds(meter.MaximumGapSeconds)>presence)
            throw new InvalidOperationException("Metering must stay inside location/presence limits.");
        services.AddVerifiedTripMetering(meter);
        var secretText=c["StartCodeSecret"];
        if(string.IsNullOrWhiteSpace(secretText))throw new InvalidOperationException("Explicit stable start-code secret required.");
        byte[] secret;
        try{secret=Convert.FromBase64String(secretText);}
        catch(FormatException){throw new InvalidOperationException("Invalid start-code secret encoding.");}
        try
        {
            if(secret.Length<32||secret.Length>128||secret.Distinct().Count()<16)
                throw new InvalidOperationException("Start-code secret must be securely provisioned.");
            services.AddVerifiedTripLifecycle(new VerifiedTripArrivalPolicy(Required<Guid>(c,"ArrivalPolicyId"),
                Required<long>(c,"ArrivalPolicyVersion"),Required<double>(c,"ArrivalRadiusMeters")),secret,
                Seconds(c,"StartCodeLifetimeSeconds"),Required<int>(c,"StartCodeAttemptLimit"),presence);
        }
        finally{CryptographicOperations.ZeroMemory(secret);}
        if(c.GetValue<bool?>("EnableReassignment")==true)
        {
            if(Required<int>(c,"MaximumOffersPerRevision")<2)
                throw new InvalidOperationException("Reassignment requires capacity for a fallback offer after the target deadline.");
            var reassignment=new TripReassignmentPolicy(Required<Guid>(c,"ReassignmentPolicyId"),
                Required<long>(c,"ReassignmentPolicyVersion"),Required<int>(c,"MaximumReassignments"),
                RequiredArray(c,"ReassignmentReasons"));
            reassignment.Validate();
            services.AddSingleton(reassignment);
            services.AddScoped<Nuqla.Infrastructure.Trips.TripReassignmentService>();
            services.AddScoped<Nuqla.Infrastructure.Trips.TripCandidateService>();
        }
        if(c.GetValue<bool?>("EnableDocumentReview")==true)
            services.AddCaptainDocuments(builder.Configuration,RequiredArray(c,"DocumentRejectionReasons"));
        if(c.GetValue<bool?>("EnableCaptainRegistration")==true)
        {
            if(c.GetValue<bool?>("EnableDocumentReview")!=true)
                throw new InvalidOperationException("Captain registration requires document review.");
            services.AddCaptainJoining(builder.Configuration,documents);
            services.AddStaff(RequiredArray(c,"SuspensionReasons"));services.AddRiderAdministration();services.AddAccountPrivacy(Required<bool>(c,"EnableWorkers"));
            Nuqla.Api.Monitoring.SystemMonitoring.AddSystemMonitoring(builder,Required<bool>(c,"EnableWorkers"));
            services.AddPricingApproval();
            services.AddFleetCategoryApproval();
            services.AddServiceSettings(builder.Configuration);
            services.AddScoped<Nuqla.Infrastructure.Trips.TripContactService>();
            if(builder.Configuration.GetValue<bool?>("Risk:Enabled")==true)
                services.AddRiskReviews(builder.Configuration.GetSection("Risk"),Required<bool>(c,"EnableWorkers"));
            services.AddZoneApprovalAndDemand(new FleetDemandReadPolicy(presence,Required<int>(c,"DemandLowBelowBasisPoints"),
                Required<int>(c,"DemandHighAtBasisPoints"),1000),presence);
            if(builder.Configuration.GetValue<bool?>("TripNotices:Enabled")==true)services.AddTripNotices();
            var support=builder.Configuration.GetSection("Support");
            if(support.GetValue<bool?>("Enabled")==true)
            {
                services.AddLiveSupport(support);
                services.AddScoped<Nuqla.Infrastructure.Support.LiveNoticeAudience>();
                services.AddScoped<Nuqla.Application.Support.INoticeAudienceAuthority>(s=>s.GetRequiredService<Nuqla.Infrastructure.Support.LiveNoticeAudience>());
                services.AddScoped<Nuqla.Application.Support.INoticePublicationAuthority>(s=>s.GetRequiredService<Nuqla.Infrastructure.Support.LiveNoticeAudience>());
                services.AddSupportBroadcast().AddSupportPublicationDispatch();
                if(Required<bool>(c,"EnableWorkers"))
                    services.AddSupportPublicationWorker(new(20,TimeSpan.FromSeconds(5),TimeSpan.FromSeconds(60)));
            }
            if(builder.Configuration.GetValue<bool?>("Reporting:Enabled")==true)
            {
                services.AddLiveReports(builder.Configuration["Reporting:TimeZone"],presence,new(4,
                    Required<int>(builder.Configuration.GetSection("Reporting"),"TripsPerCaptainPerHour"),
                    Required<int>(c,"DemandLowBelowBasisPoints"),Required<int>(c,"DemandHighAtBasisPoints"),TimeSpan.FromMinutes(1)));
                if(builder.Configuration["Reporting:ExportDirectory"] is {Length:>0} exports)
                    services.AddLiveReportExports(exports,builder.Configuration["Reporting:PublicOrigin"],Required<bool>(c,"EnableWorkers"));
            }
            if(builder.Configuration.GetValue<bool?>("Safety:Enabled")==true)
                services.AddSafety(builder.Configuration.GetSection("Safety"),Required<bool>(c,"EnableWorkers"),
                    builder.Environment.IsDevelopment());
        }
        if(c.GetValue<bool?>("EnableReportedNoShow")==true)
        {
            var report=new ReportedNoShowPolicy(Required<Guid>(c,"NoShowPolicyId"),
                Required<long>(c,"NoShowPolicyVersion"),Required<int>(c,"NoShowMinimumWaitSeconds"));
            report.Validate();
            services.AddSingleton(report);
            services.AddScoped<Nuqla.Infrastructure.Trips.TripNoShowService>();
        }
        services.AddScoped<IdempotencyRetention>();
        if(Required<bool>(c,"EnableWorkers"))
        {
            services.AddHostedService<IdempotencyRetentionWorker>();
            services.AddVerifiedDispatchWorker(new DispatchCyclePolicy(Seconds(c,"DispatchIntervalSeconds"),
                Seconds(c,"DispatchTickBudgetSeconds"),Required<int>(c,"DispatchMaximumSteps")));
            var interval=Seconds(c,"FleetMaintenanceIntervalSeconds");
            var timeout=Seconds(c,"FleetMaintenancePageTimeoutSeconds");
            var size=Required<int>(c,"FleetMaintenanceBatchSize");
            services.AddFleetAutoResumeMaintenance(new FleetAutoResumeSchedule(interval,timeout,size,presence));
            services.AddFleetHomewardExpiryMaintenance(new FleetHomewardExpirySchedule(interval,timeout,size));
            services.AddFleetEligibilityMaintenance(new FleetEligibilityReconciliationSchedule(interval,timeout,size));
        }
    }

    public void Map(WebApplication app)
    {
        if(Trips)
        {
            app.MapVerifiedCaptainDuty();
            app.MapCaptainDirectory();
            if(app.Services.GetRequiredService<IServiceProviderIsService>().IsService(typeof(CaptainDocumentService)))
            {
                app.MapCaptainDocuments();
                app.MapFleetVehicleReview();
            }
            if(app.Services.GetRequiredService<IServiceProviderIsService>().IsService(typeof(CaptainRegistrationService)))
            {
                app.MapCaptainJoining();
                app.MapStaff();app.MapRiderAdministration();app.MapAccountPrivacy();app.MapDispatchRules();Nuqla.Api.Monitoring.SystemMonitoring.MapSystemMonitoring(app);
                app.MapPricingApproval();
                app.MapFleetCategoryApproval();
                app.MapZoneApprovalAndDemand();
                app.MapServiceSettings();
                app.MapTripFollowUp();
                if(app.Services.GetRequiredService<IServiceProviderIsService>().IsService(typeof(Nuqla.Infrastructure.Administration.RiskReviewService)))app.MapRiskReviews();
            }
            if(app.Services.GetRequiredService<IServiceProviderIsService>().IsService(typeof(Nuqla.Application.Support.SupportTicketService)))
                app.MapSupportOperations("createTicket","listTickets","getTicket","updateTicket","addTicketMessage","closeTicket",
                    "getSupportSummary","getSupportContact","createAttachmentUpload","completeAttachmentUpload","getAttachmentUploadState","previewNotification","sendNotification");
            if(app.Services.GetRequiredService<IServiceProviderIsService>().IsService(typeof(Nuqla.Infrastructure.Reporting.LiveReportSource)))
                app.MapReportingOperations("getDashboard","getDemandForecast","getAnalyticsSummary","getTripReport","getRevenueReport",
                    "getPaymentReport","getCaptainReport","getRiderReport");
            if(app.Services.GetRequiredService<IServiceProviderIsService>().IsService(typeof(Nuqla.Infrastructure.Reporting.LiveReportSource)))
                app.MapFinancialDashboard();
            if(app.Services.GetRequiredService<IServiceProviderIsService>().IsService(typeof(Nuqla.Application.Reporting.ReportExportService)))
            {
                app.MapReportingOperations("queryReport");
                app.MapReportingExports();
                app.MapReportingDownloadGateway();
            }
            if(app.Services.GetRequiredService<IServiceProviderIsService>().IsService(typeof(Nuqla.Infrastructure.Safety.IncidentService)))
                app.MapSafety();
            app.MapVerifiedFareRequests("quoteFare","quoteFareOptions");
            app.MapCashTripBooking();
            if(app.Services.GetRequiredService<IServiceProviderIsService>().IsService(typeof(Nuqla.Application.Pricing.CoordinatedCouponFareParticipant)))
                app.MapPromotions();
            app.MapTripCollection();
            app.MapPreStartCancellation();
            app.MapVerifiedDispatch();
            if(app.Services.GetRequiredService<IServiceProviderIsService>().IsService(typeof(Nuqla.Infrastructure.Trips.TripReassignmentService)))
                app.MapVerifiedReassignment();
            app.MapVerifiedTripStartCode();
            app.MapVerifiedMeteredLocationUpdates();
            app.MapTripTracking();
            app.MapCashTripRatings();
        }
        if(Finance)
        {
            app.MapCashTripReceipt();
            app.MapCashEarnings();
            app.MapCaptainExpenses();
            app.MapCaptainPerformance();
            app.MapCashSettlementApprovals();
            if(app.Services.GetRequiredService<IServiceProviderIsService>().IsService(typeof(Nuqla.Application.Payments.IPaymentGateway)))
                app.MapElectronicPayments();
        }
    }

    private static T Required<T>(IConfiguration c,string key) where T:struct =>
        c.GetValue<T?>(key)??throw new InvalidOperationException("Missing required configuration: "+key);
    private static string[] RequiredArray(IConfiguration c,string key)=>
        c.GetSection(key).Get<string[]>()??throw new InvalidOperationException("Missing required configuration: "+key);
    private static TimeSpan Seconds(IConfiguration c,string key)=>TimeSpan.FromSeconds(Required<int>(c,key));

    private sealed class ExplicitFarePolicy(int passengers,bool peak):IFareRequestPolicyAuthority
    {
        public Task<FareRequestPolicy> ResolveAsync(AuthenticatedActor actor,FareRequest request,CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            if(actor.Role!="rider"||actor.Id==Guid.Empty||actor.SessionId==Guid.Empty)throw AppFault.Forbidden();
            return Task.FromResult(new FareRequestPolicy(passengers,peak));
        }
    }
}
