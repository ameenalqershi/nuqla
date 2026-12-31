using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Nuqla.Application.Support;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Support;

namespace Nuqla.Infrastructure.Messaging;

/// <summary>FCM HTTP v1. Sends the opaque notice ID with a neutral text, or the
/// fixed text of a trip event, and only to devices whose sign-in is still live. FCM reports acceptance, never delivery.
/// The notice ID is the collapse key, so a repeated send replaces the first one.</summary>
public sealed class FirebasePushProvider(DbContext db, HttpClient http, FirebaseAccount account, TimeProvider clock)
    : ISupportPushProvider
{
    public const int MaximumDevices = 10;

    public async Task<PushProviderOutcome> DeliverAsync(Guid eventId, Guid recipientId, Guid noticeId, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var recipient = await db.Set<UserAccount>().AsNoTracking().Where(a => a.Id == recipientId && a.Status == "active")
            .Select(a => a.Language).SingleOrDefaultAsync(ct);
        if (recipient is null) return PushProviderOutcome.PermanentFailure;
        var devices = await db.Set<PushDevice>().AsNoTracking().Where(d => d.ActorId == recipientId &&
                db.Set<LoginSession>().Any(s => s.FamilyId == d.SessionFamilyId && s.ActorId == recipientId &&
                    s.RevokedAt == null && s.RefreshExpiresAt > now))
            .OrderByDescending(d => d.UpdatedAt).Take(MaximumDevices).ToListAsync(ct);
        if (devices.Count == 0) return PushProviderOutcome.PermanentFailure;
        var notice = await db.Set<RecipientNotice>().AsNoTracking().SingleOrDefaultAsync(n => n.Id == noticeId && n.RecipientId == recipientId, ct);
        if (notice is null) return PushProviderOutcome.PermanentFailure;
        string token;
        try { token = await account.AccessTokenAsync(http, now, ct); }
        catch (HttpRequestException) { return PushProviderOutcome.Retry; }
        var accepted = false; var retry = false;
        foreach (var device in devices)
        {
            switch (await SendAsync(device, token, recipient, notice, now, ct))
            {
                case Result.Accepted: accepted = true; break;
                // The answer is about the registration that was sent to. The phone may have been registered again
                // since, perhaps by another account, and that newer registration stays.
                case Result.Gone:
                    await db.Set<PushDevice>().Where(d => d.Id == device.Id && d.ActorId == device.ActorId &&
                        d.SessionFamilyId == device.SessionFamilyId && d.UpdatedAt == device.UpdatedAt).ExecuteDeleteAsync(ct);
                    break;
                default: retry = true; break;
            }
        }
        return accepted ? PushProviderOutcome.Accepted : retry ? PushProviderOutcome.Retry : PushProviderOutcome.PermanentFailure;
    }

    private enum Result { Accepted, Gone, Retry }

    private async Task<Result> SendAsync(PushDevice device, string token, string language, RecipientNotice notice,
        DateTimeOffset now, CancellationToken ct)
    {
        var id = notice.Id.ToString();
        var open = notice.Kind is RecipientNotice.TripKind or RecipientNotice.OfferKind;
        var expires = notice.CreatedAt + notice.PushLifetime;
        var seconds = Math.Max(0, (long)(expires - now).TotalSeconds);
        var english = language == "en";
        using var request = new HttpRequestMessage(HttpMethod.Post,
            $"https://fcm.googleapis.com/v1/projects/{Uri.EscapeDataString(account.ProjectId)}/messages:send")
        {
            Content = JsonContent.Create(new
            {
                message = new
                {
                    token = device.Token,
                    notification = new
                    {
                        title = open ? notice.Title : english ? "Faid" : "فائد",
                        body = open ? notice.Body : english ? "You have a new notification." : "لديك إشعار جديد.",
                    },
                    data = new { noticeId = id },
                    android = new { collapse_key = id, priority = "HIGH", ttl = seconds + "s", notification = new { tag = id } },
                    apns = new { headers = new Dictionary<string, string> { ["apns-collapse-id"] = id, ["apns-priority"] = "10",
                        ["apns-expiration"] = expires.ToUnixTimeSeconds().ToString() } },
                }
            })
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        try
        {
            using var response = await http.SendAsync(request, ct);
            if (response.IsSuccessStatusCode) return Result.Accepted;
            return response.StatusCode == HttpStatusCode.NotFound && await UnregisteredAsync(response, ct) ? Result.Gone : Result.Retry;
        }
        catch (HttpRequestException) { return Result.Retry; }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { return Result.Retry; }
    }

    private static async Task<bool> UnregisteredAsync(HttpResponseMessage response, CancellationToken ct)
    {
        try
        {
            var body = await response.Content.ReadFromJsonAsync<JsonElement>(ct);
            return body.GetProperty("error").TryGetProperty("details", out var details) && details.EnumerateArray()
                .Any(d => d.TryGetProperty("errorCode", out var code) && code.GetString() == "UNREGISTERED");
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException) { return false; }
    }
}
