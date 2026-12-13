namespace Nuqla.Application.Identity;

public interface IOtpSender
{
    Task SendAsync(Guid challengeId, string phone, string code, DateTimeOffset expiresAt, CancellationToken ct);
}
