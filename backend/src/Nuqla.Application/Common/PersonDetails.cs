using System.Net.Mail;

namespace Nuqla.Application.Common;

/// <summary>What the service accepts as a person's name and e-mail, wherever one is written.</summary>
public static class PersonDetails
{
    public static string Name(string? value)
    {
        var name = value?.Trim();
        return name is { Length: >= 2 and <= 100 } && !name.Any(char.IsControl) && name.Any(char.IsLetter)
            ? name : throw AppFault.Invalid("الاسم يجب أن يكون بين حرفين و100 حرف");
    }

    /// <summary>The address as it was typed; its domain must have a dot.</summary>
    public static string Email(string? value) =>
        value is { Length: <= 254 } && MailAddress.TryCreate(value, out var parsed) && parsed.Address == value && parsed.Host.Contains('.')
            ? value : throw AppFault.Invalid("البريد الإلكتروني غير صحيح");
}
