using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;
using Nuqla.Application.Common;
using Nuqla.Application.Identity;
namespace Nuqla.Infrastructure.Identity;

public sealed class SecretService(IConfiguration config, IDataProtectionProvider protection) : ISecretService
{
    public string NewToken() => Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
    public string TokenHash(string token) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
    public string NewCode() => RandomNumberGenerator.GetInt32(1000000).ToString("D6", CultureInfo.InvariantCulture);
    public string HashCode(Guid challengeId, string code)
    {
        var key = config["Identity:OtpHashKey"];
        if (key is null || Encoding.UTF8.GetByteCount(key) < 32) throw new AppFault(503, "sms_unavailable", "خدمة التحقق غير مهيأة");
        return Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(key), Encoding.UTF8.GetBytes(challengeId + ":" + code)));
    }
    public bool CheckCode(Guid challengeId, string code, string hash)
        => CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(HashCode(challengeId, code)), Encoding.UTF8.GetBytes(hash));
    public string HashPassword(string password)
    {
        var salt = RandomNumberGenerator.GetBytes(16);
        var hash = Rfc2898DeriveBytes.Pbkdf2(password, salt, 210000, HashAlgorithmName.SHA512, 64);
        return Convert.ToBase64String(salt) + ":" + Convert.ToBase64String(hash);
    }
    public bool CheckPassword(string password, string hash)
    {
        try
        {
            var parts = hash.Split(':');
            var actual = Rfc2898DeriveBytes.Pbkdf2(password, Convert.FromBase64String(parts[0]), 210000, HashAlgorithmName.SHA512, 64);
            return CryptographicOperations.FixedTimeEquals(actual, Convert.FromBase64String(parts[1]));
        }
        catch (Exception e) when (e is FormatException or IndexOutOfRangeException) { return false; }
    }
    public string ProtectTotp(string secret) => protection.CreateProtector("Nuqla.AdminTotp.v1").Protect(secret);
    public long? VerifyTotp(string secret, string? code, DateTimeOffset now, long lastStep)
    {
        if (code is null || code.Length != 6 || !code.All(char.IsAsciiDigit)) return null;
        byte[] key;
        try { key = DecodeBase32(protection.CreateProtector("Nuqla.AdminTotp.v1").Unprotect(secret)); }
        catch (Exception e) when (e is CryptographicException or FormatException) { return null; }
        var current = now.ToUnixTimeSeconds() / 30;
        for (var step = current - 1; step <= current + 1; step++)
        {
            if (step <= lastStep) continue;
            var counter = new byte[8]; BinaryPrimitives.WriteInt64BigEndian(counter, step);
            var digest = HMACSHA1.HashData(key, counter); var offset = digest[^1] & 15;
            var value = (BinaryPrimitives.ReadInt32BigEndian(digest.AsSpan(offset, 4)) & int.MaxValue) % 1000000;
            if (CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(code), Encoding.ASCII.GetBytes(value.ToString("D6", CultureInfo.InvariantCulture)))) return step;
        }
        return null;
    }
    public static string NewTotpSecret()
    {
        const string alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
        return string.Create(32, 0, (text, _) => { for (var i = 0; i < text.Length; i++) text[i] = alphabet[RandomNumberGenerator.GetInt32(32)]; });
    }
    public static byte[] DecodeBase32(string input)
    {
        const string alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
        var bytes = new List<byte>(); var value = 0; var bits = 0;
        foreach (var c in input.TrimEnd('=').ToUpperInvariant())
        {
            var digit = alphabet.IndexOf(c); if (digit < 0) throw new FormatException();
            value = (value << 5) | digit; bits += 5;
            if (bits >= 8) { bits -= 8; bytes.Add((byte)(value >> bits)); }
        }
        if (bytes.Count < 20) throw new FormatException("TOTP secret requires at least 160 bits");
        return bytes.ToArray();
    }
}
