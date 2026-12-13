using System.Text.Json;
using System.Text.RegularExpressions;

namespace Nuqla.Infrastructure.Persistence;

/// <summary>Storage for a successfully completed command; request handling and expiry policy are not implemented here.</summary>
public sealed class IdempotencyRecord
{
    private IdempotencyRecord() { }

    public IdempotencyRecord(Guid actorId, string operationId, string key, string requestHash, int statusCode,
        string responseJson, DateTimeOffset createdAt, DateTimeOffset expiresAt)
    {
        if (actorId == Guid.Empty) throw new ArgumentException("Actor ID required", nameof(actorId));
        if (string.IsNullOrWhiteSpace(operationId) || operationId.Length > 128) throw new ArgumentException("Operation required", nameof(operationId));
        if (!Regex.IsMatch(key, @"\A[!-~]{16,128}\z")) throw new ArgumentException("Invalid key", nameof(key));
        if (!Regex.IsMatch(requestHash, @"\A[0-9a-f]{64}\z")) throw new ArgumentException("Expected SHA-256 hex", nameof(requestHash));
        if (statusCode is < 200 or > 299) throw new ArgumentOutOfRangeException(nameof(statusCode));
        if (expiresAt <= createdAt) throw new ArgumentOutOfRangeException(nameof(expiresAt));
        using var document = JsonDocument.Parse(responseJson);
        ActorId = actorId;
        OperationId = operationId;
        Key = key;
        RequestHash = requestHash;
        StatusCode = statusCode;
        ResponseJson = responseJson;
        CreatedAt = createdAt.ToUniversalTime();
        ExpiresAt = expiresAt.ToUniversalTime();
    }

    public Guid ActorId { get; private set; }
    public string OperationId { get; private set; } = null!;
    public string Key { get; private set; } = null!;
    public string RequestHash { get; private set; } = null!;
    public int StatusCode { get; private set; }
    public string ResponseJson { get; private set; } = null!;
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset ExpiresAt { get; private set; }
}
