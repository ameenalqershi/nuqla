using System.Net;
using System.Security.Cryptography;
using Nuqla.Application.Support;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Support;

namespace Nuqla.Infrastructure.Storage;

public sealed record S3StorageOptions(Uri Endpoint, string Region, string Bucket, string AccessKeyId, string SecretAccessKey)
{
    public void Validate()
    {
        if (!Endpoint.IsAbsoluteUri || Endpoint.Scheme != Uri.UriSchemeHttps || Endpoint.AbsolutePath != "/" ||
            Endpoint.Query.Length > 0 || Endpoint.UserInfo.Length > 0 || string.IsNullOrWhiteSpace(Region) ||
            string.IsNullOrWhiteSpace(AccessKeyId) || string.IsNullOrWhiteSpace(SecretAccessKey) ||
            Bucket.Length is < 3 or > 63 || Bucket.Any(c => !(char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c is '-' or '.')))
            throw new InvalidOperationException("Complete HTTPS S3 storage configuration required.");
    }
    public override string ToString() => $"S3 {Endpoint.Host}/{Bucket}";
}

/// <summary>Private objects on any S3-compatible service. Clients may only write the
/// incoming key. After inspection the server stores the scanned bytes under a key
/// named by their digest, which no client URL can write; readers get only that copy.</summary>
public sealed class S3PrivateStorage(HttpClient http, S3StorageOptions options, IMalwareScanner scanner,
    TimeProvider clock) : IPrivateAttachmentStorage
{
    public Task<UploadTicket> SignPutAsync(SupportAttachment attachment, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var now = clock.GetUtcNow();
        // The service rejects any other length, type or content for this URL.
        var checksum = Convert.ToBase64String(Convert.FromHexString(attachment.Sha256));
        var url = Sign(HttpMethod.Put, Incoming(attachment.Id), attachment.ExpiresAt - now, now, new()
        {
            ["content-length"] = attachment.SizeBytes.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["content-type"] = attachment.ContentType,
            ["x-amz-checksum-sha256"] = checksum,
        });
        return Task.FromResult(new UploadTicket(attachment.Id, url.AbsoluteUri, attachment.ExpiresAt, "PUT",
            attachment.ContentType, [new("Content-Type", attachment.ContentType), new("x-amz-checksum-sha256", checksum)]));
    }

    public Task<AttachmentAccess> SignReadAsync(Guid id, string objectVersion, DateTimeOffset expiresAt, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var now = clock.GetUtcNow();
        return Task.FromResult(new AttachmentAccess(
            Sign(HttpMethod.Get, Verified(id, objectVersion), expiresAt - now, now).AbsoluteUri, expiresAt));
    }

    public async Task<AttachmentVerificationEvidence> InspectAndScanAsync(Guid id, CancellationToken ct)
    {
        var content = await ReadAsync(Incoming(id), ct);
        // Missing or oversized uploads are a definitive failure, not an outage.
        if (content is null) return new("absent", 0, "unknown", "", false);
        var digest = Convert.ToHexStringLower(SHA256.HashData(content));
        var type = Detect(content);
        var clean = type != "unknown" && await scanner.IsCleanAsync(content, ct);
        if (clean)
        {
            using var body = new ByteArrayContent(content);
            body.Headers.ContentType = new(type);
            var now = clock.GetUtcNow();
            using var request = new HttpRequestMessage(HttpMethod.Put, Sign(HttpMethod.Put, Verified(id, digest),
                TimeSpan.FromMinutes(5), now, new() { ["content-type"] = type })) { Content = body };
            using var response = await SendAsync(request, ct);
            if (!response.IsSuccessStatusCode) throw new AttachmentStorageUnavailableException();
        }
        return new(digest, content.Length, type, digest, clean);
    }

    public async Task DeleteAsync(Guid id, string? objectVersion, CancellationToken ct)
    {
        foreach (var key in objectVersion is null ? [Incoming(id)] : new[] { Incoming(id), Verified(id, objectVersion) })
        {
            using var request = new HttpRequestMessage(HttpMethod.Delete, Sign(HttpMethod.Delete, key, TimeSpan.FromMinutes(5), clock.GetUtcNow()));
            using var response = await SendAsync(request, ct);
            if (!response.IsSuccessStatusCode && response.StatusCode != HttpStatusCode.NotFound) throw new AttachmentStorageUnavailableException();
        }
    }

    private async Task<byte[]?> ReadAsync(string key, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get,
            Sign(HttpMethod.Get, key, TimeSpan.FromMinutes(5), clock.GetUtcNow()));
        using var response = await SendAsync(request, ct);
        if (response.StatusCode == HttpStatusCode.NotFound) return null;
        if (!response.IsSuccessStatusCode) throw new AttachmentStorageUnavailableException();
        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        using var buffer = new MemoryStream();
        var chunk = new byte[65536];
        int read;
        while ((read = await stream.ReadAsync(chunk, ct)) > 0)
        {
            if (buffer.Length + read > SupportAttachment.MaxBytes) return null;
            buffer.Write(chunk, 0, read);
        }
        return buffer.ToArray();
    }

    private async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        try { return await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct); }
        catch (HttpRequestException) { throw new AttachmentStorageUnavailableException(); }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { throw new AttachmentStorageUnavailableException(); }
    }

    private static string Detect(ReadOnlySpan<byte> b) =>
        b.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xD8, 0xFF]) ? "image/jpeg" :
        b.StartsWith((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]) ? "image/png" :
        b.StartsWith("%PDF-"u8) ? "application/pdf" : "unknown";

    private static string Incoming(Guid id) => $"incoming/{id:N}";
    private static string Verified(Guid id, string version)
    {
        if (version.Length != 64 || version.Any(c => !char.IsAsciiHexDigitLower(c)))
            throw new ArgumentException("Content-addressed version required.");
        return $"verified/{id:N}/{version}";
    }

    private Uri Sign(HttpMethod method, string key, TimeSpan lifetime, DateTimeOffset now, Dictionary<string, string>? headers = null) =>
        AwsSignatureV4.Presign(method.Method, new Uri(options.Endpoint, $"/{options.Bucket}/{key}"), options.Region,
            options.AccessKeyId, options.SecretAccessKey, now, lifetime, headers);
}
