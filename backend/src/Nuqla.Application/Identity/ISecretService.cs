namespace Nuqla.Application.Identity;

public interface ISecretService
{
    string NewToken();
    string TokenHash(string token);
    string NewCode();
    string HashCode(Guid challengeId, string code);
    bool CheckCode(Guid challengeId, string code, string hash);
    string HashPassword(string password);
    bool CheckPassword(string password, string hash);
    long? VerifyTotp(string secret, string? code, DateTimeOffset now, long lastStep);
}
