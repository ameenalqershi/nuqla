using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Nuqla.Application.Common;
using Nuqla.Contracts.V1;

namespace Nuqla.Infrastructure.Persistence;

/// <summary>The key a client sends so that repeating a request does not repeat what it did.</summary>
public static partial class IdempotencyKeys
{
    public static string Require(string? key) => key is not null && Valid().IsMatch(key) ? key
        : throw AppFault.Invalid("يلزم مفتاح طلب صالح لمنع تكرار العملية");

    public static string Hash(object payload) => Convert.ToHexStringLower(SHA256.HashData(
        Encoding.UTF8.GetBytes(JsonSerializer.Serialize(payload, ContractJson.CreateOptions()))));

    public static AppFault Reused() => new(409, "idempotency_conflict", "استُخدم مفتاح الطلب لبيانات مختلفة");

    [GeneratedRegex(@"\A[!-~]{16,128}\z")]
    private static partial Regex Valid();
}
