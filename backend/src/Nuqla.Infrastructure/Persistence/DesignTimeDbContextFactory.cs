using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Nuqla.Infrastructure.Persistence;

public sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<NuqlaDbContext>
{
    public NuqlaDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<NuqlaDbContext>();
        // Migration generation needs a provider, not a live database. Never use this default for deployment.
        NuqlaDbContext.Configure(options, Environment.GetEnvironmentVariable("ConnectionStrings__Nuqla")
            ?? "Host=127.0.0.1;Database=nuqla_design;Username=nuqla_design");
        return new NuqlaDbContext(options.Options);
    }
}
