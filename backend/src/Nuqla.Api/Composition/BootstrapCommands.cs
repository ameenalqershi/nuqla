using Microsoft.EntityFrameworkCore;
using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Api.Http;
using Nuqla.Domain.Identity;
using Nuqla.Infrastructure.Identity;
using Nuqla.Infrastructure.Persistence;
namespace Nuqla.Api.Composition;

public static class BootstrapCommands
{
    public static async Task ExecuteAsync(WebApplication app, bool migrate, bool bootstrap)
    {
        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<NuqlaDbContext>();
        if (db.Database.ProviderName is null) throw new InvalidOperationException("Database configuration is required.");
        if (migrate) { await DatabaseMigrator.MigrateAsync(db); app.Logger.LogInformation("Database migration completed."); }
        if (!bootstrap) return;
        var config = app.Configuration;
        var email = config["Bootstrap:Email"]?.Trim().ToLowerInvariant();
        var password = config["Bootstrap:Password"];
        var totp = config["Bootstrap:TotpSecret"];
        if (email is null || password is null || password.Length < 14 || totp is null) throw new InvalidOperationException("Bootstrap email, password (14+ characters) and TOTP secret required.");
        SecretService.DecodeBase32(totp);
        var repository = scope.ServiceProvider.GetRequiredService<IIdentityRepository>();
        var secrets = (SecretService)scope.ServiceProvider.GetRequiredService<ISecretService>();
        await using var tx = await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().BeginAsync("bootstrap:" + email, default);
        if (await repository.AdminAsync(email, default) != null) throw new InvalidOperationException("Administrator already exists; no credentials were changed.");
        var account = new UserAccount(Guid.NewGuid(), "admin:" + Guid.NewGuid().ToString("N")[..12], "control", DateTimeOffset.UtcNow);
        account.UpdateProfile("مدير النظام", email, null); account.SetPermissions(OperationAuthorization.AllControlPermissions());
        repository.Add(account); repository.Add(new AdminCredential(account.Id, email, secrets.HashPassword(password), secrets.ProtectTotp(totp)));
        await tx.CommitAsync(default);
        app.Logger.LogInformation("Administrator created. No credentials are logged.");
    }
}
