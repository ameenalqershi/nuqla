using System.Text.Json;
using System.Text.RegularExpressions;
using Nuqla.Application.Common;
using Nuqla.Domain.Common;

namespace Nuqla.Infrastructure.Persistence;

/// <summary>A completed command and its answer. The answer may be given again until <see cref="ExpiresAt"/>; then
/// <see cref="IdempotencyRetention"/> erases it. The key stays for ever, so an old request is refused and never
/// carried out twice.</summary>
public sealed class IdempotencyRecord
{
    /// <summary>What an erased answer is stored as. No command answers with it.</summary>
    public const string Erased = "null";

    private IdempotencyRecord() { }

    public IdempotencyRecord(Guid actorId, string operationId, string key, string requestHash, int statusCode,
        string responseJson, DateTimeOffset createdAt, DateTimeOffset expiresAt)
    {
        if (actorId == Guid.Empty) throw new ArgumentException("Actor ID required", nameof(actorId));
        if (string.IsNullOrWhiteSpace(operationId) || operationId.Length > 128 || !StoredText.Fits(operationId)) throw new ArgumentException("Operation required", nameof(operationId));
        if (!Regex.IsMatch(key, @"\A[!-~]{16,128}\z")) throw new ArgumentException("Invalid key", nameof(key));
        if (!Regex.IsMatch(requestHash, @"\A[0-9a-f]{64}\z")) throw new ArgumentException("Expected SHA-256 hex", nameof(requestHash));
        if (statusCode is < 200 or > 299) throw new ArgumentOutOfRangeException(nameof(statusCode));
        // PostgreSQL keeps microseconds: hold and compare what will be stored.
        createdAt = Stored(createdAt); expiresAt = Stored(expiresAt);
        if (expiresAt <= createdAt) throw new ArgumentOutOfRangeException(nameof(expiresAt));
        using var document = JsonDocument.Parse(responseJson);
        if (document.RootElement.ValueKind == JsonValueKind.Null || !Fits(document.RootElement)) throw new ArgumentException("Storable answer required", nameof(responseJson));
        ActorId = actorId;
        OperationId = operationId;
        Key = key;
        RequestHash = requestHash;
        StatusCode = statusCode;
        ResponseJson = responseJson;
        CreatedAt = createdAt;
        ExpiresAt = expiresAt;
    }

    public Guid ActorId { get; private set; }
    public string OperationId { get; private set; } = null!;
    public string Key { get; private set; } = null!;
    public string RequestHash { get; private set; } = null!;
    public int StatusCode { get; private set; }
    public string ResponseJson { get; private set; } = null!;
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset ExpiresAt { get; private set; }

    /// <summary>The stored answer, while it may still be given. Call it after the request itself was compared.</summary>
    public string AnswerAt(DateTimeOffset now) => now < ExpiresAt && ResponseJson != Erased ? ResponseJson
        : throw new AppFault(409, "state_conflict", "نُفّذ هذا الطلب من قبل وانتهت مدة حفظ نتيجته. حدّث الصفحة لترى الحالة الآن");

    private static DateTimeOffset Stored(DateTimeOffset at) => new(at.UtcTicks - at.UtcTicks % 10, TimeSpan.Zero);

    // A jsonb column refuses the same text as any other, but only once it is unescaped.
    private static bool Fits(JsonElement json) => json.ValueKind switch
    {
        JsonValueKind.Object => json.EnumerateObject().All(p => Fits(() => p.Name) && Fits(p.Value)),
        JsonValueKind.Array => json.EnumerateArray().All(Fits),
        JsonValueKind.String => Fits(() => json.GetString()),
        _ => true,
    };

    private static bool Fits(Func<string?> text)
    {
        try { return StoredText.Fits(text()); }
        catch (InvalidOperationException) { return false; } // Half of a surrogate pair cannot be read at all.
    }
}
