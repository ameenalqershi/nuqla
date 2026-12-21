using System.Net.Http.Headers;
using System.Text;
using System.Text.RegularExpressions;
using Nuqla.Application.Common;
using Nuqla.Application.Identity;

namespace Nuqla.Infrastructure.Messaging;

/// <summary>Sender is either an E.164 number, an approved alphanumeric name, or a
/// Messaging Service SID (MG...).</summary>
public sealed record TwilioOptions(string AccountSid, string AuthToken, string Sender)
{
    public void Validate()
    {
        if (!Regex.IsMatch(AccountSid, @"\AAC[0-9a-fA-F]{32}\z") || AuthToken.Length is < 16 or > 128 ||
            !Regex.IsMatch(Sender, @"\A(\+[1-9][0-9]{7,14}|MG[0-9a-fA-F]{32}|(?=.*[A-Za-z])[A-Za-z0-9 ]{1,11})\z"))
            throw new InvalidOperationException("Complete Twilio SMS configuration required (Sms:Twilio).");
    }
    public override string ToString() => "Twilio";
}

/// <summary>Twilio Programmable Messaging behind IOtpSender. To change the SMS
/// company, add another IOtpSender and select it in SmsComposition.</summary>
public sealed class TwilioOtpSender(HttpClient http, TwilioOptions options, TimeProvider clock) : IOtpSender
{
    public async Task SendAsync(Guid challengeId, string phone, string code, DateTimeOffset expiresAt, CancellationToken ct)
    {
        var minutes = Math.Max(1, (int)Math.Ceiling((expiresAt - clock.GetUtcNow()).TotalMinutes));
        using var request = new HttpRequestMessage(HttpMethod.Post,
            $"https://api.twilio.com/2010-04-01/Accounts/{options.AccountSid}/Messages.json")
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["To"] = phone,
                [options.Sender.StartsWith("MG", StringComparison.Ordinal) && options.Sender.Length == 34
                    ? "MessagingServiceSid" : "From"] = options.Sender,
                ["Body"] = $"رمز نقلة: {code}\nصالح {minutes} دقائق. لا تشاركه مع أحد.",
            })
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Basic",
            Convert.ToBase64String(Encoding.ASCII.GetBytes(options.AccountSid + ":" + options.AuthToken)));
        try
        {
            using var response = await http.SendAsync(request, ct);
            if (response.IsSuccessStatusCode) return;
        }
        catch (HttpRequestException) { }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { }
        // Never expose the provider's reply, the number or the code.
        throw new AppFault(503, "sms_unavailable", "خدمة الرسائل غير متاحة حاليًا");
    }
}
