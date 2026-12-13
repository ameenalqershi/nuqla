using Nuqla.Application.Support;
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
        services.AddScoped<ISupportRepository>(s => new SupportRepository(s.GetRequiredService<NuqlaDbContext>()));
        services.AddScoped<ISupportAttachmentAuthority>(s => new SupportAttachmentAuthority(s.GetRequiredService<NuqlaDbContext>()));
        services.AddScoped<ISupportResourcePolicy>(s => new SupportResourcePolicy(s.GetRequiredService<NuqlaDbContext>(),
            s.GetRequiredService<ISupportTripAuthority>(), s.GetRequiredService<ISupportAttachmentAuthority>(),
            s.GetRequiredService<ISupportAssignmentAuthority>()));
        services.AddScoped<ISupportNoticeStore>(s => new SupportNoticeStore(s.GetRequiredService<NuqlaDbContext>()));
        services.AddScoped<SupportNoticePublisher>();
        services.AddScoped<SupportTicketService>();
        services.AddScoped<NoticeInboxService>();
        return services;
    }

    public static IServiceCollection AddSupportInformation(this IServiceCollection services)
    {
        services.AddScoped<ISupportSummaryReader>(s => new SupportSummaryReader(s.GetRequiredService<NuqlaDbContext>()));
        services.AddScoped<SupportInformationService>();
        return services;
    }

    public static IServiceCollection AddSupportBroadcast(this IServiceCollection services)
    {
        services.AddScoped<INoticeBroadcastStore>(s => new NoticeBroadcastStore(s.GetRequiredService<NuqlaDbContext>()));
        services.AddScoped<NoticeBroadcastService>();
        return services;
    }

    // Explicit opt-in consumer; requires a real publication authority and host.
    public static IServiceCollection AddSupportPublicationDispatch(this IServiceCollection services)
    {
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
        services.AddSingleton(options);
        services.AddHostedService<NoticePublicationWorker>();
        return services;
    }

    public static IServiceCollection AddSupportPushConsumption(this IServiceCollection services)
    {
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
        services.AddSingleton(options);
        services.AddHostedService<NoticePushWorker>();
        return services;
    }

    public static IServiceCollection AddSupportAttachments(this IServiceCollection services)
    {
        services.AddScoped<IAttachmentUploadStore>(s => new AttachmentUploadStore(s.GetRequiredService<NuqlaDbContext>()));
        services.AddScoped<AttachmentUploadService>();
        services.AddScoped<AttachmentVerificationService>();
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
        services.AddSingleton(options);
        services.AddHostedService<AttachmentVerificationWorker>();
        return services;
    }
}
