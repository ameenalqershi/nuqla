using Microsoft.Extensions.Hosting;
using Nuqla.Application.Common;
using Nuqla.Application.Geography;
using Nuqla.Application.Support;
using Nuqla.Application.Reporting;
using Nuqla.Infrastructure.Persistence;
using Nuqla.Infrastructure.Reporting;

namespace Nuqla.Api.Reporting;

/// <summary>Explicit composition for serial qualification. AddNuqla and Program
/// deliberately do not call this. External scope, projections and storage must
/// be configured before registration; no permissive fallback or synthetic facts.</summary>
public static class ReportingServiceRegistration
{
    public static IServiceCollection AddReportingAccess(this IServiceCollection services)
    {
        Require(services, typeof(NuqlaDbContext), typeof(TimeProvider), typeof(IReportDataScope));
        Absent(services, typeof(ReportIdentityAuthority), typeof(IReportSessionAuthority),
            typeof(IReportExportAuthority), typeof(IReportScope));
        services.AddScoped<ReportIdentityAuthority>(s =>
            new(s.GetRequiredService<NuqlaDbContext>(), s.GetRequiredService<TimeProvider>()));
        services.AddScoped<IReportSessionAuthority>(s => s.GetRequiredService<ReportIdentityAuthority>());
        services.AddScoped<IReportExportAuthority>(s => s.GetRequiredService<ReportIdentityAuthority>());
        services.AddScoped<IReportScope, ReportSessionScope>();
        return services;
    }

    /// <summary>The operating host's reports: one live source, scoped to the staff member's city.</summary>
    public static IServiceCollection AddLiveReports(this IServiceCollection services, string? timeZone, TimeSpan presence, ForecastPolicy forecast)
    {
        if (string.IsNullOrWhiteSpace(timeZone) || !TimeZoneInfo.TryFindSystemTimeZoneById(timeZone, out var zone))
            throw new InvalidOperationException("Reporting:TimeZone must name a known time zone.");
        services.AddSingleton(new LiveReportPolicy(zone, presence));
        services.AddScoped<LiveReportSource>();
        services.AddScoped<IReportDataScope>(s => s.GetRequiredService<LiveReportSource>());
        services.AddScoped<IDashboardReportSource>(s => s.GetRequiredService<LiveReportSource>());
        services.AddScoped<ITripReportSource>(s => s.GetRequiredService<LiveReportSource>());
        services.AddScoped<IOperationalReportSource>(s => s.GetRequiredService<LiveReportSource>());
        services.AddReportingAccess();
        services.AddReportingTripSummary();
        services.AddReportingOperationalSummaries();
        return services.AddReportingDashboardReads(forecast);
    }

    /// <summary>Report files: written by the worker to a private directory and read back
    /// only through the authenticated download route. Available for one hour.</summary>
    public static IServiceCollection AddLiveReportExports(this IServiceCollection services, string directory, string? publicOrigin, bool worker)
    {
        if (!Uri.TryCreate(publicOrigin, UriKind.Absolute, out var origin))
            throw new InvalidOperationException("Reporting:PublicOrigin must be the HTTPS address of this server.");
        services.AddScoped<IReportRows>(s => s.GetRequiredService<LiveReportSource>());
        services.AddSingleton<IPdfReportRenderer, PdfReportRenderer>();
        services.AddReportingPrivateFiles(directory).AddReportingDownloadLinks(origin).AddReportingExports().AddReportingQuery();
        if (worker)
            services.AddReportingWorkers(new(TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(30), TimeSpan.FromMinutes(5)),
                new(TimeSpan.FromMinutes(10), TimeSpan.FromMinutes(5), 100));
        return services;
    }

    public static IServiceCollection AddReportingPrivateFiles(this IServiceCollection services, string trustedPrivateRoot)
    {
        Absent(services, typeof(PrivateFileReportArtifacts), typeof(IPrivateReportArtifacts),
            typeof(IPrivateReportArtifactReader), typeof(IPrivateReportArtifactDeletion));
        // Construction validates the provisioned root immediately. Deployment is
        // responsible for excluding static-file roots and untrusted local writers.
        var storage = new PrivateFileReportArtifacts(trustedPrivateRoot);
        services.AddSingleton(storage);
        services.AddSingleton<IPrivateReportArtifacts>(storage);
        services.AddSingleton<IPrivateReportArtifactReader>(storage);
        services.AddSingleton<IPrivateReportArtifactDeletion>(storage);
        return services;
    }

    // The configured origin is trusted configuration, never the request Host.
    // MapReportingDownloadGateway must also be explicitly qualified and enabled.
    public static IServiceCollection AddReportingDownloadLinks(this IServiceCollection services, Uri publicOrigin)
    {
        Absent(services, typeof(IReportArtifactLinks), typeof(AuthenticatedReportLinks));
        services.AddSingleton<IReportArtifactLinks>(new AuthenticatedReportLinks(publicOrigin));
        return services;
    }

    public static IServiceCollection AddReportingExports(this IServiceCollection services)
    {
        if (services.Count(x => x.ServiceType == typeof(IPdfReportRenderer) && !x.IsKeyedService) > 1)
            throw new InvalidOperationException("Only one qualified PDF renderer may be registered.");
        Require(services, typeof(NuqlaDbContext), typeof(TimeProvider), typeof(IReportScope),
            typeof(IReportExportAuthority), typeof(IIdempotentCommand), typeof(IReportRows),
            typeof(IReportArtifactLinks), typeof(IPrivateReportArtifacts),
            typeof(IPrivateReportArtifactReader), typeof(IPrivateReportArtifactDeletion));
        Absent(services, typeof(IReportExportRepository), typeof(IReportExportQueue),
            typeof(IExpiredReportArtifacts), typeof(ReportExportService), typeof(ReportExportWorker),
            typeof(ReportDownloadService), typeof(ReportArtifactRetention));
        // Use the same scoped NuqlaDbContext as IIdempotentCommand/IUnitOfWork.
        services.AddScoped<IReportExportRepository>(s => new ReportExportRepository(s.GetRequiredService<NuqlaDbContext>()));
        services.AddScoped<IReportExportQueue>(s => new ReportExportQueue(s.GetRequiredService<NuqlaDbContext>()));
        services.AddScoped<IExpiredReportArtifacts>(s => new ExpiredReportArtifacts(s.GetRequiredService<NuqlaDbContext>()));
        services.AddScoped<ReportExportService>();
        services.AddScoped<ReportExportWorker>();
        services.AddScoped<ReportDownloadService>();
        services.AddScoped<ReportArtifactRetention>();
        return services;
    }

    // Explicit internal bridges to the qualified MAP/ENG-02 contracts. These do
    // not constitute complete dashboard or operational sources.
    public static IServiceCollection AddReportingModuleReads(this IServiceCollection services)
    {
        Require(services, typeof(FleetReportingAggregateService), typeof(ISupportReportingReader),
            typeof(IReportScope), typeof(TimeProvider));
        Absent(services, typeof(ReportingFleetReader), typeof(ReportingComplaintReader));
        services.AddScoped<ReportingFleetReader>();
        services.AddScoped<ReportingComplaintReader>();
        return services;
    }

    // Register only the independently qualified read family. No implicit
    // projection or authority is supplied for the other report families.
    public static IServiceCollection AddReportingQuery(this IServiceCollection services)
    {
        Require(services, typeof(IReportScope), typeof(IReportRows));
        Absent(services, typeof(ReportQueryService));
        services.AddScoped<ReportQueryService>();
        return services;
    }

    public static IServiceCollection AddReportingTripSummary(this IServiceCollection services)
    {
        Require(services, typeof(IReportScope), typeof(ITripReportSource));
        Absent(services, typeof(TripReportService));
        services.AddScoped<TripReportService>();
        return services;
    }

    public static IServiceCollection AddReportingOperationalSummaries(this IServiceCollection services)
    {
        Require(services, typeof(IReportScope), typeof(IOperationalReportSource));
        Absent(services, typeof(OperationalReportService));
        services.AddScoped<OperationalReportService>();
        return services;
    }

    public static IServiceCollection AddReportingDashboardReads(this IServiceCollection services, ForecastPolicy? policy = null)
    {
        if (policy is not null && !policy.IsValid) throw new ArgumentException("Invalid reporting forecast policy.", nameof(policy));
        Require(services, typeof(TimeProvider), typeof(IReportScope), typeof(IDashboardReportSource));
        Absent(services, typeof(ForecastPolicy), typeof(DashboardReportService));
        if (policy is not null) services.AddSingleton(policy);
        services.AddScoped<DashboardReportService>();
        return services;
    }

    public static IServiceCollection AddReportingReads(this IServiceCollection services, ForecastPolicy policy)
    {
        ArgumentNullException.ThrowIfNull(policy);
        if (!policy.IsValid) throw new ArgumentException("Invalid reporting forecast policy.", nameof(policy));
        Require(services, typeof(TimeProvider), typeof(IReportScope), typeof(IReportRows),
            typeof(ITripReportSource), typeof(IOperationalReportSource), typeof(IDashboardReportSource));
        Absent(services, typeof(ForecastPolicy), typeof(ReportQueryService), typeof(TripReportService),
            typeof(OperationalReportService), typeof(DashboardReportService));
        services.AddSingleton(policy);
        services.AddScoped<ReportQueryService>();
        services.AddScoped<TripReportService>();
        services.AddScoped<OperationalReportService>();
        services.AddScoped<DashboardReportService>();
        return services;
    }

    // Worker registration is a separate explicit deployment decision.
    public static IServiceCollection AddReportingWorkers(this IServiceCollection services,
        ReportExportSchedule export, ReportRetentionSchedule retention)
    {
        ArgumentNullException.ThrowIfNull(export);
        ArgumentNullException.ThrowIfNull(retention);
        export.Validate();
        retention.Validate();
        Require(services, typeof(ReportExportWorker), typeof(ReportArtifactRetention), typeof(TimeProvider));
        Absent(services, typeof(ReportExportSchedule), typeof(ReportRetentionSchedule));
        services.AddSingleton(export);
        services.AddSingleton(retention);
        services.AddHostedService<ReportExportScheduler>();
        services.AddHostedService<ReportRetentionScheduler>();
        return services;
    }

    private static void Require(IServiceCollection services, params Type[] types)
    {
        foreach (var type in types)
            if (services.Count(x => x.ServiceType == type && !x.IsKeyedService) != 1)
                throw new InvalidOperationException($"Exactly one explicit reporting dependency required: {type.Name}.");
    }

    private static void Absent(IServiceCollection services, params Type[] types)
    {
        foreach (var type in types)
            if (services.Any(x => x.ServiceType == type && !x.IsKeyedService))
                throw new InvalidOperationException($"Reporting service already registered: {type.Name}.");
    }
}
