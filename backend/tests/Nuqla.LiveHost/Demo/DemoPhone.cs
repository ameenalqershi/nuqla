using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json.Nodes;

namespace Demo;

/// <summary>The API refused a step of the demo.</summary>
internal sealed class DemoFault(string step, int status, string code, string detail) : Exception($"{step}: {status} {code} {detail}")
{
    public string Step => step;
    public int Status => status;
    public string Code => code;
}

/// <summary>One person with one phone: signs in as the apps do and sends the same requests.</summary>
internal abstract class DemoPhone(DemoEngine engine)
{
    protected readonly DemoEngine Engine = engine;
    private string access = "", refresh = "";
    private DateTimeOffset until;
    public Guid Id;
    public bool Closed;
    public string[] Permissions = [];

    protected abstract Task<JsonNode> SignInAsync();

    private async Task SessionAsync()
    {
        if (until > Engine.Now.AddMinutes(1)) return;
        JsonNode? session = null;
        if (refresh.Length > 0)
            try { session = await Engine.SendAsync("", HttpMethod.Post, "auth/refresh", new { refreshToken = refresh }); }
            catch (DemoFault e) when (e.Status is 401 or 403) { refresh = ""; }
        session ??= await SignInAsync();
        (access, refresh, until, Id) = ((string)session["accessToken"]!, (string)session["refreshToken"]!, (DateTimeOffset)session["expiresAt"]!, (Guid)session["actorId"]!);
        Permissions = session["permissions"]!.AsArray().Select(p => (string)p!).ToArray();
    }

    public void Forget() { until = default; refresh = ""; }

    public async Task<JsonNode> SendAsync(HttpMethod method, string path, object? body = null, long? version = null)
    {
        await SessionAsync();
        return await Engine.SendAsync(access, method, path, body, version);
    }
    public Task<JsonNode> Get(string path) => SendAsync(HttpMethod.Get, path);
    public Task<JsonNode> Post(string path, object? body = null, long? version = null) => SendAsync(HttpMethod.Post, path, body, version);
    public Task<JsonNode> Put(string path, object body, long? version = null) => SendAsync(HttpMethod.Put, path, body, version);
    public async Task<List<JsonNode>> All(string path, int most = 500)
    {
        var all = new List<JsonNode>(); string? cursor = null;
        do
        {
            var page = await Get($"{path}{(path.Contains('?') ? '&' : '?')}limit=50{(cursor is null ? "" : "&cursor=" + Uri.EscapeDataString(cursor))}");
            all.AddRange(page["items"]!.AsArray().Select(i => i!)); cursor = (string?)page["nextCursor"];
        } while (cursor is not null && all.Count < most);
        return all;
    }
    /// <summary>A step the system must refuse; the demo shows that too.</summary>
    public async Task RefusedAsync(HttpMethod method, string path, object? body = null, long? version = null)
    {
        try { await SendAsync(method, path, body, version); }
        catch (DemoFault e) when (e.Status is >= 400 and < 500) { return; }
        throw new InvalidOperationException($"{method} {path} was accepted.");
    }

    /// <summary>Uploads a generated picture the way the apps do and waits for the virus scanner.</summary>
    public async Task<Guid> UploadAsync(string folder, string purpose, int seed)
    {
        var bytes = DemoPicture.Png(seed);
        var ticket = await Post(folder, new { fileName = $"photo-{seed}.png", contentType = "image/png", sizeBytes = bytes.Length, sha256 = Convert.ToHexStringLower(SHA256.HashData(bytes)), purpose });
        await Engine.StoreAsync(ticket, bytes);
        var id = (Guid)ticket["uploadId"]!;
        var place = folder == "attachments/uploads" ? folder : "captains/me/documents/uploads";
        await Post($"{place}/{id}/complete");
        await Engine.WorkersAsync("upload", async () => (string)(await Get($"{place}/{id}"))["status"]! == "ready");
        return id;
    }
}

/// <summary>Riders and captains: the code in the message.</summary>
internal class DemoMember(DemoEngine engine, string role, string phone, string name) : DemoPhone(engine)
{
    public string Phone = phone;
    public readonly string Name = name;
    public bool Busy;
    protected override async Task<JsonNode> SignInAsync()
    {
        var challenge = await Engine.SendAsync("", HttpMethod.Post, "auth/otp", new { phone = Phone, purpose = "signIn", role });
        return await Engine.SendAsync("", HttpMethod.Post, "auth/otp/verify", new { challengeId = (Guid)challenge["challengeId"]!, code = Engine.Code(Phone) });
    }
}

/// <summary>Staff: email, password and the authenticator application.</summary>
internal sealed class DemoStaff(DemoEngine engine, string name, string email, string password, string totp, City? city, string role) : DemoPhone(engine)
{
    public readonly string Name = name, Email = email, Password = password, Totp = totp, Role = role;
    public readonly City? City = city;
    private long step;
    protected override async Task<JsonNode> SignInAsync()
    {
        // The same code never opens two sessions.
        while (Engine.Now.ToUnixTimeSeconds() / 30 <= step) await Engine.Until(Engine.Now.AddSeconds(30));
        step = Engine.Now.ToUnixTimeSeconds() / 30;
        return await Engine.SendAsync("", HttpMethod.Post, "auth/admin", new { email = Email, password = Password, otpCode = Code(Totp, step) });
    }

    private static string Code(string secret, long step)
    {
        const string letters = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
        var bits = string.Concat(secret.Select(c => Convert.ToString(letters.IndexOf(c), 2).PadLeft(5, '0')));
        var key = Enumerable.Range(0, bits.Length / 8).Select(i => Convert.ToByte(bits.Substring(i * 8, 8), 2)).ToArray();
        var message = BitConverter.GetBytes(step); Array.Reverse(message);
        var hash = HMACSHA1.HashData(key, message); var at = hash[^1] & 15;
        return (((hash[at] & 127) << 24 | hash[at + 1] << 16 | hash[at + 2] << 8 | hash[at + 3]) % 1_000_000).ToString("000000", System.Globalization.CultureInfo.InvariantCulture);
    }
}

/// <summary>A plain coloured card: the demo holds no picture of a real document or person.</summary>
internal static class DemoPicture
{
    public static byte[] Png(int seed)
    {
        const int width = 320, height = 200;
        using var raw = new MemoryStream();
        var tone = (byte)(90 + seed * 37 % 120);
        for (var y = 0; y < height; y++)
        {
            raw.WriteByte(0);
            for (var x = 0; x < width; x++)
            {
                var edge = x < 8 || y < 8 || x >= width - 8 || y >= height - 8;
                var photo = x is > 24 and < 104 && y is > 40 and < 150;
                var line = x is > 124 and < 290 && y > 44 && y < 160 && (y - 44) % 24 < 8;
                raw.Write(edge ? [0, 111, 121] : photo ? [tone, 170, 180] : line ? [96, 117, 134] : [240, 246, 248]);
            }
        }
        // The last pixels carry the number, so no two files are the same.
        var pixels = raw.ToArray(); BitConverter.GetBytes(seed).CopyTo(pixels, pixels.Length - 4);
        using var png = new MemoryStream();
        png.Write([137, 80, 78, 71, 13, 10, 26, 10]);
        void Chunk(string name, byte[] data)
        {
            byte[] body = [.. System.Text.Encoding.ASCII.GetBytes(name), .. data];
            var number = new byte[4];
            System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(number, data.Length); png.Write(number);
            png.Write(body);
            System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(number, Crc(body)); png.Write(number);
        }
        Chunk("IHDR", [0, 0, width >> 8, width & 255, 0, 0, 0, height, 8, 2, 0, 0, 0]);
        using (var packed = new MemoryStream())
        {
            using (var zip = new System.IO.Compression.ZLibStream(packed, System.IO.Compression.CompressionLevel.Optimal, true)) zip.Write(pixels);
            Chunk("IDAT", packed.ToArray());
        }
        Chunk("IEND", []);
        return png.ToArray();
    }

    private static uint Crc(byte[] bytes)
    {
        var crc = uint.MaxValue;
        foreach (var b in bytes) { crc ^= b; for (var i = 0; i < 8; i++) crc = (crc & 1) != 0 ? crc >> 1 ^ 0xEDB88320 : crc >> 1; }
        return ~crc;
    }
}
