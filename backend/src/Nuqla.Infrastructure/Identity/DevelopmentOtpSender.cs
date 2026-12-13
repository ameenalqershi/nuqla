using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Nuqla.Application.Common;
using Nuqla.Application.Identity;
namespace Nuqla.Infrastructure.Identity;

/// <summary>Private test SMS outbox. It is never served by HTTP or enabled in Production.</summary>
public sealed class DevelopmentOtpSender(IHostEnvironment environment, IConfiguration config) : IOtpSender
{
    public async Task SendAsync(Guid challengeId, string phone, string code, DateTimeOffset expiresAt, CancellationToken ct)
    {
        var path = config["Sms:OutboxDirectory"];
        if (!environment.IsDevelopment() || config["Sms:Provider"] != "Development" || string.IsNullOrWhiteSpace(path))
            throw new AppFault(503, "sms_unavailable", "خدمة الرسائل غير متاحة حاليًا");
        Directory.CreateDirectory(path);
        if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        var file = Path.Combine(path, challengeId + ".json");
        var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write, Share = FileShare.None };
        if (!OperatingSystem.IsWindows()) options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        await using var stream = new FileStream(file, options);
        await JsonSerializer.SerializeAsync(stream, new { challengeId, phone, code, expiresAt }, cancellationToken: ct);
    }
}
