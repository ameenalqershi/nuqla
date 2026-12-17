using Microsoft.EntityFrameworkCore;
using Nuqla.Domain.Identity;

namespace Nuqla.Infrastructure.Persistence.Configurations;

internal static class StaffSecurityConfiguration
{
    public static void Apply(ModelBuilder model)
    {
        var policy = model.Entity<StaffSecurityPolicy>();
        policy.ToTable("staff_security", "identity", t => t.HasCheckConstraint("ck_staff_security",
            $"\"Id\" = '{StaffSecurityPolicy.SingleId}' AND \"Version\" > 1 AND \"SessionMinutes\" BETWEEN 10 AND 1440 AND \"MaxLoginAttempts\" BETWEEN 3 AND 10"));
        policy.HasKey(x => x.Id);
        policy.Property(x => x.Id).ValueGeneratedNever();
        policy.Property(x => x.Version).IsConcurrencyToken();
        policy.Ignore(x => x.Values);
    }
}
