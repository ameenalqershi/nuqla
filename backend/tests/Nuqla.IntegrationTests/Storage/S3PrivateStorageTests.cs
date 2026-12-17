using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using Nuqla.Application.Support;
using Nuqla.Domain.Support;
using Nuqla.Infrastructure.Storage;

namespace Nuqla.IntegrationTests.Storage;

/// <summary>In-memory S3 peer: enforces the signed content type and checksum.</summary>
internal sealed class MemoryS3 : HttpMessageHandler
{
    public Dictionary<string, (byte[] Content, string Type)> Objects { get; } = [];
    public bool Down { get; set; }
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        if (Down) throw new HttpRequestException("offline");
        var path = request.RequestUri!.AbsolutePath;
        Assert.Contains("X-Amz-Signature=", request.RequestUri.Query);
        if (request.Method == HttpMethod.Get)
            return Objects.TryGetValue(path, out var found)
                ? new(HttpStatusCode.OK) { Content = new ByteArrayContent(found.Content) } : new(HttpStatusCode.NotFound);
        if (request.Method == HttpMethod.Delete) return new(Objects.Remove(path) ? HttpStatusCode.NoContent : HttpStatusCode.NotFound);
        Assert.Equal(HttpMethod.Put, request.Method);
        var body = await request.Content!.ReadAsByteArrayAsync(ct);
        if (request.Headers.TryGetValues("x-amz-checksum-sha256", out var checksum) &&
            checksum.Single() != Convert.ToBase64String(SHA256.HashData(body))) return new(HttpStatusCode.BadRequest);
        Objects[path] = (body, request.Content.Headers.ContentType!.ToString());
        return new(HttpStatusCode.OK);
    }
}

internal sealed class StubScanner : IMalwareScanner
{
    public bool Clean { get; set; } = true;
    public Task<bool> IsCleanAsync(ReadOnlyMemory<byte> content, CancellationToken ct) => Task.FromResult(Clean);
}

public sealed class S3PrivateStorageTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 17, 0, 0, 0, TimeSpan.Zero);
    private static readonly S3StorageOptions Options = new(new Uri("https://storage.example.invalid"), "auto", "nuqla-private", "key", "secret");
    internal static byte[] Png(byte seed = 1) => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, seed];

    [Fact]
    public void PresignedUrlMatchesPublishedAwsExample()
    {
        // Example from the AWS "Authenticating Requests: Using Query Parameters" reference.
        var url = AwsSignatureV4.Presign("GET", new Uri("https://examplebucket.s3.amazonaws.com/test.txt"), "us-east-1",
            "AKIAIOSFODNN7EXAMPLE", "wJalrXUtnFEMI/K7MDENG/bPxRfiCYEXAMPLEKEY",
            new DateTimeOffset(2013, 5, 24, 0, 0, 0, TimeSpan.Zero), TimeSpan.FromDays(1));
        Assert.EndsWith("X-Amz-Signature=aeeed9bbccd4d02ee5c0109b86d86835f995330da4c265957d157751f604d404", url.Query);
    }

    [Fact]
    public async Task OnlyScannedContentAddressedCopyIsEverReadable()
    {
        var s3 = new MemoryS3(); var scanner = new StubScanner();
        using var http = new HttpClient(s3);
        var storage = new S3PrivateStorage(http, Options, scanner, new TestClock { Now = Now });
        var content = Png(); var digest = Convert.ToHexStringLower(SHA256.HashData(content));
        var file = new SupportAttachment(Guid.NewGuid(), "id.png", "image/png", content.Length, digest, Now, "identity");
        var ticket = await storage.SignPutAsync(file, default);
        Assert.Contains("content-length%3Bcontent-type%3Bhost%3Bx-amz-checksum-sha256", ticket.UploadUrl);
        Assert.DoesNotContain("secret", ticket.UploadUrl);
        var missing = await storage.InspectAndScanAsync(file.Id, default);
        Assert.False(missing.ScanClean);
        s3.Objects[new Uri(ticket.UploadUrl).AbsolutePath] = (content, "image/png");
        scanner.Clean = false;
        Assert.False((await storage.InspectAndScanAsync(file.Id, default)).ScanClean);
        Assert.Single(s3.Objects);
        scanner.Clean = true;
        Assert.Equal(new AttachmentVerificationEvidence(digest, content.Length, "image/png", digest, true),
            await storage.InspectAndScanAsync(file.Id, default));
        // Replacing the client-writable object cannot change what reviewers read.
        s3.Objects[new Uri(ticket.UploadUrl).AbsolutePath] = (Png(9), "image/png");
        var read = await storage.SignReadAsync(file.Id, digest, Now.AddMinutes(2), default);
        Assert.Equal(content, await http.GetByteArrayAsync(read.Url));
        s3.Objects[new Uri(ticket.UploadUrl).AbsolutePath] = (Encoding.ASCII.GetBytes("<html>"), "image/png");
        Assert.Equal("unknown", (await storage.InspectAndScanAsync(file.Id, default)).DetectedContentType);
        s3.Down = true;
        await Assert.ThrowsAsync<AttachmentStorageUnavailableException>(() => storage.InspectAndScanAsync(file.Id, default));
        await Assert.ThrowsAsync<AttachmentStorageUnavailableException>(() => storage.DeleteAsync(file.Id, digest, default));
        s3.Down = false;
        Assert.Equal(2, s3.Objects.Count);
        await storage.DeleteAsync(file.Id, digest, default); await storage.DeleteAsync(file.Id, digest, default);
        Assert.Empty(s3.Objects);
        Assert.Throws<InvalidOperationException>(() => (Options with { Endpoint = new Uri("http://storage.example.invalid") }).Validate());
    }

    [Theory]
    [InlineData("stream: OK\0", true)]
    [InlineData("stream: Eicar-Test-Signature FOUND\0", false)]
    [InlineData("INSTREAM size limit exceeded. ERROR\0", null)]
    [InlineData("", null)]
    public async Task ScannerSpeaksInstreamAndNeverAssumesClean(string reply, bool? expected)
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var content = RandomNumberGenerator.GetBytes(70000);
        var server = Task.Run(async () =>
        {
            using var peer = await listener.AcceptTcpClientAsync();
            await using var stream = peer.GetStream();
            var command = new byte[10]; await stream.ReadExactlyAsync(command);
            Assert.Equal("zINSTREAM\0", Encoding.ASCII.GetString(command));
            using var received = new MemoryStream(); var size = new byte[4];
            while (true)
            {
                await stream.ReadExactlyAsync(size);
                var length = BinaryPrimitives.ReadInt32BigEndian(size);
                if (length == 0) break;
                var chunk = new byte[length]; await stream.ReadExactlyAsync(chunk); received.Write(chunk);
            }
            Assert.Equal(content, received.ToArray());
            await stream.WriteAsync(Encoding.ASCII.GetBytes(reply));
        });
        var scanner = new ClamAvScanner("127.0.0.1", ((IPEndPoint)listener.LocalEndpoint).Port);
        if (expected is { } clean) Assert.Equal(clean, await scanner.IsCleanAsync(content, default));
        else await Assert.ThrowsAsync<InvalidOperationException>(() => scanner.IsCleanAsync(content, default));
        await server;
    }
}
