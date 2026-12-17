using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Identity;
using System.Net.Mail;
using System.Text.RegularExpressions;
namespace Nuqla.Application.Profiles;

public sealed class ProfileService(IIdentityRepository repository, IUnitOfWork work, Nuqla.Application.Payments.IAutoTipStore? tips = null)
{
    public async Task<Profile> GetAsync(Guid actor, CancellationToken ct) => Map(await Account(actor, ct));
    public async Task<Profile> UpdateAsync(Guid actor, UpdateProfile request, long version, CancellationToken ct)
    {
        var name = request.FullName?.Trim();
        if (name is null || name.Length is < 2 or > 100 || name.Any(char.IsControl)) throw AppFault.Invalid("الاسم يجب أن يكون بين حرفين و100 حرف");
        if (request.Email is { Length: > 0 } email && (!MailAddress.TryCreate(email, out var parsed) || email.Length > 254 || !string.Equals(parsed.Address, email, StringComparison.Ordinal))) throw AppFault.Invalid("البريد الإلكتروني غير صحيح");
        if (request.EmergencyPhone is { Length: > 0 } phone && !Regex.IsMatch(phone, @"\A\+967[0-9]{9}\z")) throw AppFault.Invalid("رقم الطوارئ غير صحيح");
        await using var tx = await work.BeginAsync("account:" + actor, ct);
        var account = await Account(actor, ct);
        if (account.Version != version) throw AppFault.Version();
        account.UpdateProfile(name, Empty(request.Email), Empty(request.EmergencyPhone));
        await tx.CommitAsync(ct);
        return Map(account);
    }
    public async Task<Preferences> PreferencesAsync(Guid actor, CancellationToken ct)
    { var a = await Account(actor, ct); return new Preferences(a.Language, a.PushEnabled, a.MarketingEnabled, tips is null || a.Role != "rider" ? null : await tips.ReadAsync(actor, ct)); }
    public async Task<Preferences> UpdatePreferencesAsync(Guid actor, Preferences request, CancellationToken ct)
    {
        if (request.Language is not ("ar" or "en") || tips is null && request.AutoTipBasisPoints is not (null or 0))
            throw AppFault.Invalid("اللغة غير مدعومة أو الإكرامية التلقائية غير متاحة للدفع النقدي");
        await using var tx = await work.BeginAsync("account:" + actor, ct);
        var account = await Account(actor, ct);
        if (tips is not null && request.AutoTipBasisPoints is { } share)
        {
            if (account.Role != "rider" && share != 0) throw AppFault.Invalid("الإكرامية التلقائية للراكب فقط");
            if (account.Role == "rider") await tips.StageAsync(actor, share, ct);
        }
        account.UpdatePreferences(request.Language, request.PushEnabled, request.MarketingEnabled);
        await tx.CommitAsync(ct);
        return request;
    }
    private async Task<UserAccount> Account(Guid id, CancellationToken ct) => await repository.AccountAsync(id, ct) ?? throw AppFault.Missing();
    private static string? Empty(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
    public static Profile Map(UserAccount a) => new(a.Id, a.FullName, a.Phone, a.Status, a.Version, a.Email, a.EmergencyPhone);
}
