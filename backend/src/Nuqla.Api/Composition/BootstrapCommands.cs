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
    public static async Task ExecuteAsync(WebApplication app, bool migrate, bool bootstrap, bool catalog = false)
    {
        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<NuqlaDbContext>();
        if (db.Database.ProviderName is null) throw new InvalidOperationException("Database configuration is required.");
        if (migrate) { await DatabaseMigrator.MigrateAsync(db); app.Logger.LogInformation("Database migration completed."); }
        if (catalog)
        {
            var path = app.Configuration["Catalog:File"] ?? throw new InvalidOperationException("Catalog__File is required.");
            var cities = app.Configuration.GetSection("CashCycle:Cities").GetChildren().Select(c => c.GetValue<Guid>("Id")).ToArray();
            var changes = await Nuqla.Infrastructure.Catalog.CatalogProvisioning.ApplyAsync(db,
                Nuqla.Infrastructure.Catalog.CatalogFile.Parse(await File.ReadAllTextAsync(path)), cities, DateTimeOffset.UtcNow, default);
            foreach (var change in changes) app.Logger.LogInformation("Catalog: {Change}", change);
            app.Logger.LogInformation("Catalog applied: {Count} changes.", changes.Count);
        }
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
        if (await repository.AdminAsync(email, default) is { } existing)
        {
            var current = await repository.AccountAsync(existing.ActorId, default) ?? throw new InvalidOperationException("Administrator account is missing.");
            // Only a console administrator, never a staff member promoted by re-running this.
            if (await db.Set<Nuqla.Domain.Authorization.StaffAssignment>().FindAsync(current.Id) is { CityId: not null })
                throw new InvalidOperationException("This email belongs to a city staff member.");
            await StaffProvisioning.EnsureAsync(db, current, email, OperationAuthorization.AllControlPermissions(), DateTimeOffset.UtcNow, default);
            await tx.CommitAsync(default);
            app.Logger.LogInformation("Administrator already exists: roles and permissions refreshed, no credentials were changed.");
            return;
        }
        var account = new UserAccount(Guid.NewGuid(), "admin:" + Guid.NewGuid().ToString("N")[..12], "control", DateTimeOffset.UtcNow);
        account.UpdateProfile("مدير النظام", email, null); account.SetPermissions(OperationAuthorization.AllControlPermissions());
        repository.Add(account); repository.Add(new AdminCredential(account.Id, email, secrets.HashPassword(password), secrets.ProtectTotp(totp)));
        await StaffProvisioning.EnsureAsync(db, account, email, OperationAuthorization.AllControlPermissions(), DateTimeOffset.UtcNow, default);
        await tx.CommitAsync(default);
        app.Logger.LogInformation("Administrator created. No credentials are logged.");
    }
}
