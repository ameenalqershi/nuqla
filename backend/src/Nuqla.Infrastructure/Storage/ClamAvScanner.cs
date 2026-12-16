using System.Buffers.Binary;
using System.Net.Sockets;
using System.Text;

namespace Nuqla.Infrastructure.Storage;

public interface IMalwareScanner
{
    /// <summary>True only on an explicit clean verdict. Throws when no verdict is available.</summary>
    Task<bool> IsCleanAsync(ReadOnlyMemory<byte> content, CancellationToken ct);
}

/// <summary>clamd INSTREAM client. An unreachable or unclear scanner never means clean.</summary>
public sealed class ClamAvScanner(string host, int port) : IMalwareScanner
{
    public async Task<bool> IsCleanAsync(ReadOnlyMemory<byte> content, CancellationToken ct)
    {
        using var client = new TcpClient();
        await client.ConnectAsync(host, port, ct);
        await using var stream = client.GetStream();
        await stream.WriteAsync("zINSTREAM\0"u8.ToArray(), ct);
        var length = new byte[4];
        for (var offset = 0; offset < content.Length; offset += 65536)
        {
            var chunk = content.Slice(offset, Math.Min(65536, content.Length - offset));
            BinaryPrimitives.WriteInt32BigEndian(length, chunk.Length);
            await stream.WriteAsync(length, ct);
            await stream.WriteAsync(chunk, ct);
        }
        BinaryPrimitives.WriteInt32BigEndian(length, 0);
        await stream.WriteAsync(length, ct);
        var reply = new byte[512];
        var read = 0;
        while (read < reply.Length)
        {
            var count = await stream.ReadAsync(reply.AsMemory(read), ct);
            if (count == 0) break;
            read += count;
            if (reply[read - 1] == 0) break;
        }
        var verdict = Encoding.ASCII.GetString(reply, 0, read).TrimEnd('\0', '\n');
        if (verdict == "stream: OK") return true;
        if (verdict.StartsWith("stream: ", StringComparison.Ordinal) && verdict.EndsWith(" FOUND", StringComparison.Ordinal)) return false;
        throw new InvalidOperationException("Malware scanner returned no verdict.");
    }
}
