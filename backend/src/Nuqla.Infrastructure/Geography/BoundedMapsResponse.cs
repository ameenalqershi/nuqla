using System.Buffers;
using System.Text.Json;

namespace Nuqla.Infrastructure.Geography;

/// <summary>Bound bytes actually read, not only the Content-Length header.
/// Apply one deadline to headers and streamed body. Never log response or URL.</summary>
internal static class BoundedMapsResponse
{
    internal const int MaximumBytes = 2 * 1024 * 1024;
    private static readonly TimeSpan MaximumDuration = TimeSpan.FromSeconds(8);

    internal static async Task<JsonDocument> ReadAsync(HttpClient http, HttpRequestMessage request,
        CancellationToken ct)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var timeout = http.Timeout;
        deadline.CancelAfter(timeout == Timeout.InfiniteTimeSpan || timeout > MaximumDuration
            ? MaximumDuration : timeout);
        var token = deadline.Token;
        using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token);
        if (!response.IsSuccessStatusCode ||
            response.Content.Headers.ContentLength is > MaximumBytes)
            throw new HttpRequestException("Maps response rejected.");
        await using var stream = await response.Content.ReadAsStreamAsync(token);
        using var body = new MemoryStream();
        var buffer = ArrayPool<byte>.Shared.Rent(16384);
        try
        {
            while (true)
            {
                // Read one extra byte to distinguish exactly-at-limit from oversized.
                var remaining = MaximumBytes + 1 - (int)body.Length;
                var count = await stream.ReadAsync(buffer.AsMemory(0, Math.Min(remaining, buffer.Length)), token);
                if (count == 0) break;
                if (body.Length + count > MaximumBytes)
                    throw new HttpRequestException("Maps response exceeded size limit.");
                body.Write(buffer, 0, count);
            }
            token.ThrowIfCancellationRequested();
            return JsonDocument.Parse(body.ToArray());
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer, clearArray: true);
        }
    }
}
