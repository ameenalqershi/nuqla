using Nuqla.Application.Support;
using Nuqla.Application.Common;
using Microsoft.Extensions.Hosting;
using Nuqla.Infrastructure.Persistence;
using Nuqla.Infrastructure.Support;

namespace Nuqla.Api.Support;

/// <summary>Opt-in module composition. The serial migration owner must activate
/// SupportConfiguration and its migration before calling these methods.
/// External authorities, storage and options must be explicitly registered.</summary>
public static class SupportServiceRegistration
{
    public static IServiceCollection AddSupportCore(this IServiceCollection services)
    {
        Require(services, typeof(NuqlaDbContext), typeof(TimeProvider), typeof(IUnitOfWork), typeof(IIdempotentCommand), typeof(ISupportTripAuthority), typeof(ISupportAssignmentAuthority));
        Absent(services, typeof(ISupportRepository), typeof(ISupportAttachmentAuthority), typeof(ISupportResourcePolicy), typeof(ISupportNoticeStore), typeof(SupportNoticePublisher), typeof(SupportTicketService), typeof(NoticeInboxService));
        // Full legacy composition remains atomic: all required descriptors
        // were checked above before any of the independent families are added.
        return services.AddSupportRepository().AddSupportTickets().AddSupportInbox();
    }

    public static IServiceCollection AddSupportRepository(this IServiceCollection services)
    {
        Require(services, typeof(NuqlaDbContext));
        Absent(services, typeof(ISupportRepository));
        services.AddScoped<ISupportRepository>(s => new SupportRepository(s.GetRequiredService<NuqlaDbContext>()));
        return services;
    }

    public static IServiceCollection AddSupportTickets(this IServiceCollection services)
    {
        Require(services, typeof(NuqlaDbContext), typeof(TimeProvider), typeof(IUnitOfWork),
            typeof(IIdempotentCommand), typeof(ISupportRepository), typeof(ISupportTripAuthority), typeof(ISupportAssignmentAuthority));
        Absent(services, typeof(ISupportAttachmentAuthority), typeof(ISupportResourcePolicy), typeof(ISupportNoticeStore),
            typeof(SupportNoticePublisher), typeof(SupportTicketService));
        services.AddScoped<ISupportAttachmentAuthority>(s => new SupportAttachmentAuthority(s.GetRequiredService<NuqlaDbContext>()));
        services.AddScoped<ISupportResourcePolicy>(s => new SupportResourcePolicy(s.GetRequiredService<NuqlaDbContext>(),
            s.GetRequiredService<ISupportTripAuthority>(), s.GetRequiredService<ISupportAttachmentAuthority>(),
            s.GetRequiredService<ISupportAssignmentAuthority>()));
        services.AddScoped<ISupportNoticeStore>(s => new SupportNoticeStore(s.GetRequiredService<NuqlaDbContext>()));
        services.AddScoped<SupportNoticePublisher>();
        services.AddScoped<SupportTicketService>();
        return services;
    }

    /// <summary>Support for riders and captains, answered by the staff of their city.
    /// Requires the private file storage registered with captain documents.</summary>
    public static IServiceCollection AddLiveSupport(this IServiceCollection services, IConfiguration section)
    {
        services.AddScoped(s => new LiveSupportAuthority(s.GetRequiredService<NuqlaDbContext>()));
        services.AddScoped<ISupportTripAuthority>(s => s.GetRequiredService<LiveSupportAuthority>());
        services.AddScoped<ISupportAssignmentAuthority>(s => s.GetRequiredService<LiveSupportAuthority>());
        services.AddScoped<ISupportTicketFacts>(s => s.GetRequiredService<LiveSupportAuthority>());
        Require(services, typeof(IPrivateAttachmentStorage), typeof(IAttachmentUploadStore));
        services.AddSupportTickets();
        services.AddScoped<AttachmentUploadService>();
        static string? Text(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
        services.AddSingleton(new SupportInformationOptions(Text(section["TimeZone"]) ?? throw new InvalidOperationException("Support:TimeZone is required."),
            section.GetValue<DayOfWeek?>("WeekStartsOn") ?? throw new InvalidOperationException("Support:WeekStartsOn is required."),
            Text(section["Phone"]), Text(section["Uri"])));
        return services.AddSupportInformation();
    }

    // Recipient-scoped inbox does not depend on trip/assignment, signing,
    // broadcast or push adapters. No worker is implicitly enabled.
    public static IServiceCollection AddSupportInbox(this IServiceCollection services)
    {
        Require(services, typeof(ISupportRepository), typeof(IUnitOfWork), typeof(TimeProvider));
        Absent(services, typeof(NoticeInboxService));
        services.AddScoped<NoticeInboxService>();
        return services;
    }

    public static IServiceCollection AddSupportInformation(this IServiceCollection services)
    {
        Require(services, typeof(NuqlaDbContext), typeof(TimeProvider), typeof(SupportInformationOptions));
        Absent(services, typeof(ISupportSummaryReader), typeof(SupportInformationService));
        services.AddScoped<ISupportSummaryReader>(s => new SupportSummaryReader(s.GetRequiredService<NuqlaDbContext>()));
        services.AddScoped<SupportInformationService>();
        return services;
    }

    public static IServiceCollection AddSupportBroadcast(this IServiceCollection services)
    {
        Require(services, typeof(NuqlaDbContext), typeof(TimeProvider), typeof(IUnitOfWork), typeof(IIdempotentCommand), typeof(INoticeAudienceAuthority));
        Absent(services, typeof(INoticeBroadcastStore), typeof(NoticeBroadcastService));
        services.AddScoped<INoticeBroadcastStore>(s => new NoticeBroadcastStore(s.GetRequiredService<NuqlaDbContext>()));
        services.AddScoped<NoticeBroadcastService>();
        return services;
    }

    // Explicit opt-in consumer; requires a real publication authority and host.
    public static IServiceCollection AddSupportPublicationDispatch(this IServiceCollection services)
    {
        Require(services, typeof(NuqlaDbContext), typeof(TimeProvider), typeof(IUnitOfWork), typeof(INoticeBroadcastStore), typeof(ISupportNoticeStore), typeof(INoticePublicationAuthority));
        Absent(services, typeof(NoticePublicationStore), typeof(INoticePublicationStore), typeof(INoticePublicationQueue), typeof(NoticePublicationDispatcher));
        services.AddScoped<NoticePublicationStore>(s => new NoticePublicationStore(s.GetRequiredService<NuqlaDbContext>()));
        services.AddScoped<INoticePublicationStore>(s => s.GetRequiredService<NoticePublicationStore>());
        services.AddScoped<INoticePublicationQueue>(s => s.GetRequiredService<NoticePublicationStore>());
        services.AddScoped<NoticePublicationDispatcher>();
        return services;
    }

    public static IServiceCollection AddSupportPublicationWorker(this IServiceCollection services, NoticePublicationWorkerOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        options.Validate();
        Require(services, typeof(TimeProvider), typeof(NoticePublicationDispatcher), typeof(INoticePublicationQueue));
        Absent(services, typeof(NoticePublicationWorkerOptions));
        AbsentWorker<NoticePublicationWorker>(services);
        services.AddSingleton(options);
        services.AddHostedService<NoticePublicationWorker>();
        return services;
    }

    public static IServiceCollection AddSupportPushConsumption(this IServiceCollection services)
    {
        Require(services, typeof(NuqlaDbContext), typeof(TimeProvider), typeof(IUnitOfWork), typeof(ISupportPushProvider));
        Absent(services, typeof(NoticePushStore), typeof(INoticePushStore), typeof(INoticePushQueue), typeof(NoticePushConsumer));
        services.AddScoped<NoticePushStore>(s => new NoticePushStore(s.GetRequiredService<NuqlaDbContext>()));
        services.AddScoped<INoticePushStore>(s => s.GetRequiredService<NoticePushStore>());
        services.AddScoped<INoticePushQueue>(s => s.GetRequiredService<NoticePushStore>());
        services.AddScoped<NoticePushConsumer>();
        return services;
    }

    public static IServiceCollection AddSupportPushWorker(this IServiceCollection services, NoticePushWorkerOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        options.Validate();
        Require(services, typeof(TimeProvider), typeof(NoticePushConsumer), typeof(INoticePushQueue));
        Absent(services, typeof(NoticePushWorkerOptions));
        AbsentWorker<NoticePushWorker>(services);
        services.AddSingleton(options);
        services.AddHostedService<NoticePushWorker>();
        return services;
    }

    public static IServiceCollection AddSupportAttachments(this IServiceCollection services)
    {
        Require(services, typeof(NuqlaDbContext), typeof(TimeProvider), typeof(IUnitOfWork), typeof(IIdempotentCommand), typeof(ISupportRepository), typeof(ISupportResourcePolicy), typeof(IPrivateAttachmentStorage));
        Absent(services, typeof(IAttachmentUploadStore), typeof(AttachmentUploadService), typeof(AttachmentVerificationService), typeof(AttachmentVerificationRequests), typeof(IAttachmentVerificationRequests), typeof(IAttachmentVerificationQueue), typeof(AttachmentVerificationConsumer));
        services.AddScoped<AttachmentUploadService>();
        services.AddScoped<AttachmentVerificationService>();
        return services.AddPrivateUploads();
    }

    /// <summary>Purpose-bound private uploads and their durable verification queue,
    /// without any ticket dependency.</summary>
    public static IServiceCollection AddPrivateUploads(this IServiceCollection services)
    {
        Require(services, typeof(NuqlaDbContext), typeof(TimeProvider), typeof(IUnitOfWork), typeof(IIdempotentCommand), typeof(IPrivateAttachmentStorage));
        Absent(services, typeof(IAttachmentUploadStore), typeof(PrivateUploadService), typeof(AttachmentVerificationConsumer));
        services.AddScoped<IAttachmentUploadStore>(s => new AttachmentUploadStore(s.GetRequiredService<NuqlaDbContext>()));
        services.AddScoped<PrivateUploadService>();
        services.AddScoped<AttachmentVerificationRequests>(s => new AttachmentVerificationRequests(s.GetRequiredService<NuqlaDbContext>()));
        services.AddScoped<IAttachmentVerificationRequests>(s => s.GetRequiredService<AttachmentVerificationRequests>());
        services.AddScoped<IAttachmentVerificationQueue>(s => s.GetRequiredService<AttachmentVerificationRequests>());
        services.AddScoped<AttachmentVerificationConsumer>();
        return services;
    }

    public static IServiceCollection AddSupportAttachmentVerificationWorker(this IServiceCollection services, AttachmentVerificationWorkerOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        options.Validate();
        Require(services, typeof(TimeProvider), typeof(AttachmentVerificationConsumer), typeof(IAttachmentVerificationQueue));
        Absent(services, typeof(AttachmentVerificationWorkerOptions));
        AbsentWorker<AttachmentVerificationWorker>(services);
        services.AddSingleton(options);
        services.AddHostedService<AttachmentVerificationWorker>();
        return services;
    }
    public static IServiceCollection AddSupportReportingProjection(this IServiceCollection services)
    {
        Require(services, typeof(NuqlaDbContext), typeof(TimeProvider), typeof(ISupportReportingScope));
        Absent(services, typeof(ISupportReportingReader));
        services.AddScoped<ISupportReportingReader>(s => new SupportReportingReader(s.GetRequiredService<NuqlaDbContext>(),
            s.GetRequiredService<ISupportReportingScope>(), s.GetRequiredService<TimeProvider>()));
        return services;
    }

    private static void Require(IServiceCollection services, params Type[] types)
    {
        foreach (var type in types)
            if (services.Count(x => x.ServiceType == type && !x.IsKeyedService) != 1)
                throw new InvalidOperationException($"Exactly one explicit support dependency required: {type.Name}.");
    }

    private static void Absent(IServiceCollection services, params Type[] types)
    {
        foreach (var type in types)
            if (services.Any(x => x.ServiceType == type && !x.IsKeyedService))
                throw new InvalidOperationException($"Support service already registered: {type.Name}.");
    }

    private static void AbsentWorker<T>(IServiceCollection services) where T : IHostedService
    {
        if (services.Any(x => x.ServiceType == typeof(IHostedService) && !x.IsKeyedService &&
            (x.ImplementationType == typeof(T) || x.ImplementationInstance is T)))
            throw new InvalidOperationException($"Support worker already registered: {typeof(T).Name}.");
    }
}
