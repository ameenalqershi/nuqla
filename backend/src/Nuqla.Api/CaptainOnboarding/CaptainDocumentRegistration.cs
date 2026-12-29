using System.Security.Claims;
using System.Text.Json;
using Nuqla.Api.Http;
using Nuqla.Api.Support;
using Nuqla.Application.CaptainOnboarding;
using Nuqla.Application.Identity;
using Nuqla.Application.Support;
using Nuqla.Contracts.V1;
using Nuqla.Infrastructure.CaptainOnboarding;
using Nuqla.Infrastructure.Persistence;
using Nuqla.Infrastructure.Storage;

namespace Nuqla.Api.CaptainOnboarding;

public static class CaptainDocumentRegistration
{
    /// <summary>Requires real private storage and a malware scanner; there is no
    /// in-memory or unscanned fallback.</summary>
    public static IServiceCollection AddCaptainDocuments(this IServiceCollection services,
        IConfiguration configuration,IEnumerable<string> rejectionReasons)
    {
        var storage=configuration.GetSection("Storage");
        if(!Uri.TryCreate(storage["Endpoint"],UriKind.Absolute,out var endpoint))
            throw new InvalidOperationException("Storage:Endpoint must be an absolute HTTPS URL.");
        var options=new S3StorageOptions(endpoint,storage["Region"]??"",storage["Bucket"]??"",
            storage["AccessKeyId"]??"",storage["SecretAccessKey"]??"");
        options.Validate();
        var scannerHost=configuration["MalwareScanner:Host"];
        var scannerPort=configuration.GetValue<int?>("MalwareScanner:Port")??3310;
        if(string.IsNullOrWhiteSpace(scannerHost)||scannerPort is <1 or >65535)
            throw new InvalidOperationException("MalwareScanner:Host is required before files are accepted.");
        services.AddSingleton(new DocumentRejectionReasons(rejectionReasons));
        services.AddSingleton<IMalwareScanner>(new ClamAvScanner(scannerHost,scannerPort));
        // Signed URLs are credentials: never let the HTTP client log them.
        services.AddHttpClient("private-storage",c=>c.Timeout=TimeSpan.FromSeconds(30)).RemoveAllLoggers();
        services.AddScoped<IPrivateAttachmentStorage>(s=>new S3PrivateStorage(
            s.GetRequiredService<IHttpClientFactory>().CreateClient("private-storage"),options,
            s.GetRequiredService<IMalwareScanner>(),s.GetRequiredService<TimeProvider>()));
        services.AddPrivateUploads();
        services.AddSupportAttachmentVerificationWorker(new(10,TimeSpan.FromSeconds(3),TimeSpan.FromSeconds(90)));
        services.AddScoped<LiveCaptainReviewAuthority>();
        services.AddScoped<ICaptainCommandAccess>(s=>s.GetRequiredService<LiveCaptainReviewAuthority>());
        services.AddScoped<ICaptainDocumentAuthority>(s=>s.GetRequiredService<LiveCaptainReviewAuthority>());
        services.AddScoped<ICaptainReviewDecisionAuthority>(s=>s.GetRequiredService<LiveCaptainReviewAuthority>());
        services.AddScoped(s=>new AuthorizedCaptainReviewParticipant(s.GetRequiredService<NuqlaDbContext>(),
            s.GetRequiredService<DocumentRequirements>(),s.GetRequiredService<TimeProvider>(),
            s.GetRequiredService<ICaptainDocumentAuthority>(),s.GetRequiredService<ICaptainReviewDecisionAuthority>()));
        services.AddScoped<CaptainReviewCommands>();
        services.AddScoped<CaptainDocumentService>();
        services.AddScoped<DocumentExpiryNotices>();
        services.AddHostedService<DocumentExpiryWorker>();
        services.AddScoped<Nuqla.Application.Fleet.IFleetVehicleDecisionAuthority,LiveVehicleReviewAuthority>();
        Nuqla.Api.Fleet.FleetEndpoints.AddFleetVehicleReview(services);
        return services;
    }

    public static void MapCaptainDocuments(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/v1/captains/me/documents/upload",async(HttpContext c,JsonElement body,CaptainDocumentService s,CancellationToken ct)=>
            Private(c,await s.CreateUploadAsync(Actor(c),RequestContracts.Decode<FileUploadRequest>(body),Key(c),ct)))
            .ForOperation("createDocumentUpload");
        app.MapPost("/api/v1/captains/me/documents/uploads/{id:guid}/complete",async(Guid id,HttpContext c,CaptainDocumentService s,CancellationToken ct)=>
            Private(c,await s.CompleteUploadAsync(Actor(c),id,Key(c),ct))).ForOperation("completeDocumentUpload");
        app.MapGet("/api/v1/captains/me/documents/uploads/{id:guid}",async(Guid id,HttpContext c,CaptainDocumentService s,CancellationToken ct)=>
            Private(c,await s.GetUploadAsync(Actor(c),id,ct))).ForOperation("getDocumentUploadState");
        app.MapPost("/api/v1/captains/me/documents",async(HttpContext c,JsonElement body,CaptainDocumentService s,CancellationToken ct)=>
            Private(c,await s.SubmitAsync(Actor(c),RequestContracts.Decode<DocumentInput>(body),Key(c),ct))).ForOperation("submitDocument");
        app.MapGet("/api/v1/captains/me/documents",async(HttpContext c,CaptainDocumentService s,string? cursor,int? limit,CancellationToken ct)=>
            Private(c,await s.ListOwnAsync(Actor(c),cursor,limit??25,ct))).ForOperation("listDocuments");
        app.MapGet("/api/v1/attachments/{id:guid}/access",async(Guid id,HttpContext c,CaptainDocumentService s,
            IAttachmentUploadStore files,CancellationToken ct)=>
        {
            // One address serves both kinds of private file; each owner checks its own access.
            var tickets=c.RequestServices.GetService<AttachmentUploadService>();
            if(tickets is not null&&(await files.FindAsync(id,false,ct))?.Purpose==Nuqla.Domain.Support.SupportAttachment.TicketPurpose)
                return Private(c,await tickets.GetAccessAsync(Actor(c),id,ct));
            return Private(c,await s.GetFileAsync(Actor(c),id,ct));
        }).ForOperation("getAttachmentAccess");
        app.MapPost("/api/v1/documents/{id:guid}/decision",async(Guid id,HttpContext c,JsonElement body,CaptainDocumentService s,CancellationToken ct)=>
            Private(c,await s.ReviewAsync(Actor(c),id,c.Version(),Key(c),RequestContracts.Decode<DocumentDecision>(body),ct)))
            .ForOperation("reviewDocument");
        app.MapPost("/api/v1/captains/{id:guid}/decision",async(Guid id,HttpContext c,JsonElement body,CaptainDocumentService s,CancellationToken ct)=>
            Private(c,await s.ReviewCaptainAsync(Actor(c),id,c.Version(),Key(c),RequestContracts.Decode<Decision>(body),ct)))
            .ForOperation("reviewCaptain");
    }

    private static string Key(HttpContext c)=>c.Request.Headers["Idempotency-Key"].ToString();
    private static IResult Private<T>(HttpContext c,T value)
    {
        c.Response.Headers.CacheControl="no-store";
        return Results.Ok(value);
    }
    internal static AuthenticatedActor Actor(HttpContext c)=>new(c.ActorId(),Guid.Parse(c.User.FindFirstValue("sid")!),
        c.User.FindFirstValue(ClaimTypes.Role)!,c.User.FindAll("permission").Select(p=>p.Value).ToArray());
}
