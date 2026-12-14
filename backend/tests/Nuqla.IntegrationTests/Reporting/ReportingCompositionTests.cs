using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Nuqla.Api.Composition;
using Nuqla.Api.Reporting;
using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Application.Reporting;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Reporting;
using Nuqla.Infrastructure.Persistence;
using Nuqla.Infrastructure.Reporting;

namespace Nuqla.IntegrationTests.Reporting;

public sealed class ReportingCompositionTests
{
    private static readonly ForecastPolicy Policy = new(3,2,5000,10000,TimeSpan.FromMinutes(5));
    private static readonly ReportExportSchedule ExportSchedule = new(TimeSpan.FromSeconds(1),TimeSpan.FromSeconds(5),TimeSpan.FromMinutes(1));
    private static readonly ReportRetentionSchedule RetentionSchedule = new(TimeSpan.FromMinutes(1),TimeSpan.FromSeconds(10),10);

    [Fact]
    public void Default_composition_does_not_activate_reporting()
    {
        var builder=WebApplication.CreateBuilder(new WebApplicationOptions{EnvironmentName="Testing"});
        builder.AddNuqla();
        Assert.DoesNotContain(builder.Services,s=>s.ServiceType==typeof(ReportExportService) ||
            s.ServiceType==typeof(IReportScope) || s.ServiceType==typeof(ReportQueryService) ||
            s.ImplementationType==typeof(ReportExportScheduler) || s.ImplementationType==typeof(ReportRetentionScheduler));
    }

    [Fact]
    public void Missing_or_ambiguous_dependencies_and_invalid_policies_fail_before_registration()
    {
        var services=Foundation();
        var before=services.Count;
        Assert.Throws<InvalidOperationException>(()=>services.AddReportingAccess());
        Assert.Equal(before,services.Count);
        var ports=new Ports();
        services.AddSingleton<IReportDataScope>(ports);
        services.AddSingleton<IReportDataScope>(ports);
        before=services.Count;
        Assert.Throws<InvalidOperationException>(()=>services.AddReportingAccess());
        Assert.Equal(before,services.Count);
        Assert.Throws<ArgumentException>(()=>services.AddReportingReads(Policy with{SampleCount=0}));
        Assert.Throws<ArgumentException>(()=>services.AddReportingWorkers(ExportSchedule with{IdleDelay=TimeSpan.Zero},RetentionSchedule));
        Assert.Equal(before,services.Count);
    }

    [Fact]
    public async Task Independent_registration_does_not_require_unrelated_sources()
    {
        var services=Foundation();
        var ports=new Ports();
        services.AddSingleton<IReportDataScope>(ports);
        services.AddSingleton<IReportRows>(ports);
        services.AddReportingAccess().AddReportingQuery();
        var before=services.Count;
        Assert.Throws<InvalidOperationException>(()=>services.AddReportingTripSummary());
        Assert.Throws<InvalidOperationException>(()=>services.AddReportingOperationalSummaries());
        Assert.Throws<InvalidOperationException>(()=>services.AddReportingDashboardReads());
        Assert.Throws<InvalidOperationException>(()=>services.AddReportingQuery());
        Assert.Equal(before,services.Count);
        await using var provider=services.BuildServiceProvider(new ServiceProviderOptions{ValidateScopes=true,ValidateOnBuild=true});
        await using var scope=provider.CreateAsyncScope();
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<ReportQueryService>());
        Assert.Null(scope.ServiceProvider.GetService<TripReportService>());
        Assert.Null(scope.ServiceProvider.GetService<OperationalReportService>());
        Assert.Null(scope.ServiceProvider.GetService<DashboardReportService>());
        Assert.Null(scope.ServiceProvider.GetService<ReportExportService>());
    }

    [Fact]
    public async Task All_report_services_are_scoped_workers_explicit_and_storage_is_shared()
    {
        var root=Path.Combine(Path.GetTempPath(),"nuqla-report-composition-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var services=Foundation();
            var ports=new Ports();
            services.AddSingleton<IReportDataScope>(ports);
            services.AddSingleton<IReportRows>(ports);
            services.AddSingleton<IReportArtifactLinks>(ports);
            services.AddSingleton<ITripReportSource>(ports);
            services.AddSingleton<IOperationalReportSource>(ports);
            services.AddSingleton<IDashboardReportSource>(ports);
            services.AddReportingAccess().AddReportingPrivateFiles(root).AddReportingExports().AddReportingReads(Policy);
            Assert.DoesNotContain(services,s=>s.ServiceType==typeof(IHostedService));
            Assert.Throws<InvalidOperationException>(()=>services.AddReportingAccess());
            services.AddReportingWorkers(ExportSchedule,RetentionSchedule);
            Assert.Throws<InvalidOperationException>(()=>services.AddReportingWorkers(ExportSchedule,RetentionSchedule));
            await using var provider=services.BuildServiceProvider(new ServiceProviderOptions{ValidateScopes=true,ValidateOnBuild=true});
            Assert.Equal(2,provider.GetServices<IHostedService>().Count());
            Assert.Same(provider.GetRequiredService<IPrivateReportArtifacts>(),provider.GetRequiredService<IPrivateReportArtifactReader>());
            Assert.Same(provider.GetRequiredService<IPrivateReportArtifacts>(),provider.GetRequiredService<IPrivateReportArtifactDeletion>());
            await using var a=provider.CreateAsyncScope();
            await using var b=provider.CreateAsyncScope();
            Assert.Same(a.ServiceProvider.GetRequiredService<IReportSessionAuthority>(),a.ServiceProvider.GetRequiredService<IReportExportAuthority>());
            Assert.NotSame(a.ServiceProvider.GetRequiredService<IReportSessionAuthority>(),b.ServiceProvider.GetRequiredService<IReportSessionAuthority>());
            Assert.NotSame(a.ServiceProvider.GetRequiredService<ReportExportWorker>(),b.ServiceProvider.GetRequiredService<ReportExportWorker>());
            Assert.IsType<ReportSessionScope>(a.ServiceProvider.GetRequiredService<IReportScope>());
            Assert.IsType<ReportExportRepository>(a.ServiceProvider.GetRequiredService<IReportExportRepository>());
            Assert.IsType<ReportExportQueue>(a.ServiceProvider.GetRequiredService<IReportExportQueue>());
            Assert.NotNull(a.ServiceProvider.GetRequiredService<ReportExportService>());
            Assert.NotNull(a.ServiceProvider.GetRequiredService<ReportDownloadService>());
            Assert.NotNull(a.ServiceProvider.GetRequiredService<ReportArtifactRetention>());
            Assert.NotNull(a.ServiceProvider.GetRequiredService<ReportQueryService>());
            Assert.NotNull(a.ServiceProvider.GetRequiredService<TripReportService>());
            Assert.NotNull(a.ServiceProvider.GetRequiredService<OperationalReportService>());
            Assert.NotNull(a.ServiceProvider.GetRequiredService<DashboardReportService>());
        }
        finally {Directory.Delete(root,true);}
    }

    private static ServiceCollection Foundation()
    {
        var services=new ServiceCollection();
        services.AddLogging();
        services.AddDbContext<NuqlaDbContext>(o=>NuqlaDbContext.Configure(o,"Host=localhost;Database=nuqla_test;Username=nuqla_test"));
        services.AddSingleton(TimeProvider.System);
        services.AddScoped<IUnitOfWork,EfUnitOfWork>();
        services.AddScoped<IIdempotentCommand,IdempotentCommand>();
        return services;
    }

    // No synthetic data: these ports are registered only to validate the object graph.
    private sealed class Ports:IReportDataScope,IReportRows,IReportArtifactLinks,ITripReportSource,IOperationalReportSource,IDashboardReportSource
    {
        public Task<bool> AllowsAsync(AuthenticatedActor current,string operation,ReportSelection selection,CancellationToken ct)=>throw new NotSupportedException();
        public Task<IReadOnlyList<ReportRow>> ReadAsync(AuthenticatedActor actor,string operation, ReportSelection selection,Guid? after,int take,CancellationToken ct)=>throw new NotSupportedException();
        public Task<Uri> CreateReadLinkAsync(string artifactKey,DateTimeOffset expiresAt,CancellationToken ct)=>throw new NotSupportedException();
        public Task<TripReportData?> ReadAsync(AuthenticatedActor actor,ReportSelection selection,CancellationToken ct)=>throw new NotSupportedException();
        public Task<bool> IsTripSnapshotCurrentAsync(AuthenticatedActor actor,OperationalReportFence fence,CancellationToken ct)=>throw new NotSupportedException();
        public Task<OperationalReportSnapshot<RevenueFacts>?> RevenueAsync(AuthenticatedActor actor,ReportSelection selection,CancellationToken ct)=>throw new NotSupportedException();
        public Task<OperationalReportSnapshot<PaymentFacts>?> PaymentsAsync(AuthenticatedActor actor,ReportSelection selection,CancellationToken ct)=>throw new NotSupportedException();
        public Task<OperationalReportSnapshot<CaptainFacts>?> CaptainsAsync(AuthenticatedActor actor,ReportSelection selection,CancellationToken ct)=>throw new NotSupportedException();
        public Task<OperationalReportSnapshot<RiderFacts>?> RidersAsync(AuthenticatedActor actor,ReportSelection selection,CancellationToken ct)=>throw new NotSupportedException();
        public Task<DashboardFacts?> DashboardAsync(AuthenticatedActor actor,CancellationToken ct)=>throw new NotSupportedException();
        public Task<AnalyticsFacts?> AnalyticsAsync(AuthenticatedActor actor,Guid? cityId,DateTimeOffset? from,DateTimeOffset? to,CancellationToken ct)=>throw new NotSupportedException();
        public Task<ReportSummary?> SummaryAsync(AuthenticatedActor actor,ReportSelection selection,CancellationToken ct)=>throw new NotSupportedException();
        public Task<ForecastFacts?> ForecastAsync(AuthenticatedActor actor,Guid? cityId,CancellationToken ct)=>throw new NotSupportedException();
        public Task<IReadOnlyList<LiveEvent>?> EventsAsync(AuthenticatedActor actor,long after,int take,CancellationToken ct)=>throw new NotSupportedException();
        public Task<bool> IsCurrentAsync(AuthenticatedActor actor,string operation,Guid? cityId,CancellationToken ct)=>throw new NotSupportedException();
        public Task<bool> IsOperationalSnapshotCurrentAsync(AuthenticatedActor actor,OperationalReportFence fence,CancellationToken ct)=>throw new NotSupportedException();
        public Task<bool> IsSnapshotCurrentAsync(AuthenticatedActor actor,ReportCompositeFence fence,CancellationToken ct)=>throw new NotSupportedException();
    }
}
