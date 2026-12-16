using System.Security.Cryptography;
using System.Text.Json;
using Nuqla.Application.Common;
using Nuqla.Application.Payments;
using Nuqla.Domain.Payments;

namespace Nuqla.Infrastructure.Payments;

/// <summary>Explicit internal HMAC envelope protocol, NOT a claim that any
/// named payment provider uses it. Keys are externally provisioned; no default.
/// Signs exact UTF-8 bytes, binds provider/operation/amount/event and timestamp.</summary>
public sealed class HmacPaymentEventVerifier : IPaymentEventVerifier
{
    private readonly IReadOnlyDictionary<Guid,byte[]> keys;
    private readonly TimeSpan maximumAge;
    public HmacPaymentEventVerifier(IReadOnlyDictionary<Guid,byte[]> keys, TimeSpan maximumAge)
    {
        ArgumentNullException.ThrowIfNull(keys);
        if (keys.Count==0 || keys.Any(p=>p.Key==Guid.Empty || p.Value is null || p.Value.Length<32) ||
            maximumAge<=TimeSpan.Zero || maximumAge>TimeSpan.FromMinutes(15))
            throw new ArgumentException("Explicit provider keys and freshness policy required.");
        this.keys=keys.ToDictionary(p=>p.Key,p=>p.Value.ToArray());
        this.maximumAge=maximumAge;
    }

    public VerifiedPaymentEvent Verify(Guid providerId, ReadOnlyMemory<byte> body,
        ReadOnlyMemory<byte> signature, DateTimeOffset now)
    {
        if (!keys.TryGetValue(providerId,out var key) || body.Length is < 2 or > 8192 || signature.Length!=32 ||
            !CryptographicOperations.FixedTimeEquals(HMACSHA256.HashData(key,body.Span),signature.Span))
            throw Invalid();
        try
        {
            using var json=JsonDocument.Parse(body,new JsonDocumentOptions{MaxDepth=3});
            var root=json.RootElement;
            var fields=new HashSet<string>(StringComparer.Ordinal)
                {"providerId","eventId","operationId","amountMinor","currency","status","issuedAt"};
            if (root.ValueKind!=JsonValueKind.Object || root.EnumerateObject().Any(p=>!fields.Remove(p.Name)) || fields.Count!=0)
                throw Invalid();
            var provider=root.GetProperty("providerId").GetGuid();
            var eventId=root.GetProperty("eventId").GetGuid();
            var operation=root.GetProperty("operationId").GetGuid();
            var amount=root.GetProperty("amountMinor").GetInt64();
            var currency=root.GetProperty("currency").GetString();
            var issued=DateTimeOffset.FromUnixTimeSeconds(root.GetProperty("issuedAt").GetInt64());
            var result=root.GetProperty("status").GetString() switch
            {
                "succeeded"=>PaymentStatus.Succeeded,
                "failed"=>PaymentStatus.Failed,
                _=>throw Invalid()
            };
            if (provider!=providerId || eventId==Guid.Empty || operation==Guid.Empty ||
                amount<=0 || currency!="YER" || issued>now || now-issued>maximumAge)
                throw Invalid();
            return new(provider,eventId,operation,amount,currency,result,
                Convert.ToHexString(SHA256.HashData(body.Span)).ToLowerInvariant());
        }
        catch(Exception e) when(e is JsonException or InvalidOperationException or FormatException or ArgumentException or OverflowException)
        { throw Invalid(); }
    }
    private static AppFault Invalid()=>new(401,"invalid_provider_event","إشعار الدفع غير صالح");
}
