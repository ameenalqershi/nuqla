using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Nuqla.Infrastructure.Storage;

/// <summary>AWS Signature Version 4 query signing for any S3-compatible service.</summary>
public static class AwsSignatureV4
{
    public const string UnsignedPayload = "UNSIGNED-PAYLOAD";

    public static Uri Presign(string method, Uri resource, string region, string accessKey, string secretKey,
        DateTimeOffset now, TimeSpan lifetime, IReadOnlyDictionary<string, string>? signedHeaders = null)
    {
        ArgumentNullException.ThrowIfNull(resource);
        if (resource.Query.Length > 0 || lifetime < TimeSpan.FromSeconds(1) || lifetime > TimeSpan.FromDays(7))
            throw new ArgumentException("Unsigned resource and bounded lifetime required.");
        var stamp = now.UtcDateTime.ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture);
        var scope = $"{stamp[..8]}/{region}/s3/aws4_request";
        var headers = new SortedDictionary<string, string>(StringComparer.Ordinal) { ["host"] = resource.Authority };
        foreach (var (name, value) in signedHeaders ?? new Dictionary<string, string>())
            headers.Add(name.ToLowerInvariant(), value.Trim());
        var names = string.Join(';', headers.Keys);
        var query = string.Join('&', new SortedDictionary<string, string>(StringComparer.Ordinal)
        {
            ["X-Amz-Algorithm"] = "AWS4-HMAC-SHA256",
            ["X-Amz-Credential"] = accessKey + "/" + scope,
            ["X-Amz-Date"] = stamp,
            ["X-Amz-Expires"] = ((long)lifetime.TotalSeconds).ToString(CultureInfo.InvariantCulture),
            ["X-Amz-SignedHeaders"] = names,
        }.Select(x => Uri.EscapeDataString(x.Key) + "=" + Uri.EscapeDataString(x.Value)));
        var canonical = string.Join('\n', method, resource.AbsolutePath, query,
            string.Concat(headers.Select(x => x.Key + ":" + x.Value + "\n")), names, UnsignedPayload);
        var toSign = string.Join('\n', "AWS4-HMAC-SHA256", stamp, scope,
            Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(canonical))));
        var key = Encoding.UTF8.GetBytes("AWS4" + secretKey);
        foreach (var part in new[] { stamp[..8], region, "s3", "aws4_request", toSign })
            key = HMACSHA256.HashData(key, Encoding.UTF8.GetBytes(part));
        return new Uri($"{resource.GetLeftPart(UriPartial.Path)}?{query}&X-Amz-Signature={Convert.ToHexStringLower(key)}");
    }
}
