using Nuqla.Application.Identity;

namespace Demo;

/// <summary>On the owner's test server only: every sign-in code, and every staff authenticator code, is one
/// known code, so the apps can be tried without reading messages. Everything else is the real service:
/// codes are still hashed, expire, count attempts and are used once. Never part of the product or the tests.</summary>
internal sealed class DemoFixedCode(ISecretService real, string code) : ISecretService
{
    public static bool Valid(string? code) => code is { Length: 6 } && code.All(char.IsAsciiDigit);

    public string NewCode() => code;
    public long? VerifyTotp(string secret, string? given, DateTimeOffset now, long lastStep) =>
        given == code ? Math.Max(now.ToUnixTimeSeconds() / 30, lastStep + 1) : real.VerifyTotp(secret, given, now, lastStep);

    public string NewToken() => real.NewToken();
    public string TokenHash(string token) => real.TokenHash(token);
    public string HashCode(Guid challengeId, string value) => real.HashCode(challengeId, value);
    public bool CheckCode(Guid challengeId, string value, string hash) => real.CheckCode(challengeId, value, hash);
    public string HashPassword(string password) => real.HashPassword(password);
    public bool CheckPassword(string password, string hash) => real.CheckPassword(password, hash);
}
