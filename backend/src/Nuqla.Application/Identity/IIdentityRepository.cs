using Nuqla.Domain.Identity;
namespace Nuqla.Application.Identity;

public interface IIdentityRepository
{
    Task<UserAccount?> AccountAsync(Guid id, CancellationToken ct);
    Task<UserAccount?> AccountByPhoneAsync(string phone, string role, CancellationToken ct);
    Task<LoginChallenge?> ChallengeAsync(Guid id, CancellationToken ct);
    Task<IReadOnlyList<LoginChallenge>> RecentChallengesAsync(string phone, DateTimeOffset since, CancellationToken ct);
    Task<LoginSession?> SessionByAccessAsync(string hash, CancellationToken ct);
    Task<LoginSession?> SessionByRefreshAsync(string hash, CancellationToken ct);
    Task<IReadOnlyList<LoginSession>> FamilyAsync(Guid familyId, CancellationToken ct);
    Task<AdminCredential?> AdminAsync(string email, CancellationToken ct);
    /// <summary>Restores an account whose temporary suspension has ended, or whose owner returned before its deletion.</summary>
    Task EndDueSuspensionAsync(UserAccount account, DateTimeOffset now, CancellationToken ct);
    Task<StaffSecurity> StaffSecurityAsync(CancellationToken ct);
    void Add(UserAccount account);
    void Add(LoginChallenge challenge);
    void Add(LoginSession session);
    void Add(AdminCredential credential);
}
