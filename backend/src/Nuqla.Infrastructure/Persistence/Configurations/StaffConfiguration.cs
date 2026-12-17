using Microsoft.EntityFrameworkCore;
using Nuqla.Domain.Authorization;
using Nuqla.Domain.Identity;

namespace Nuqla.Infrastructure.Persistence.Configurations;

public static class StaffConfiguration
{
    public static void Apply(ModelBuilder model)
    {
        var role = model.Entity<StaffRoleRecord>();
        role.ToTable("staff_roles", "authorization");
        role.HasKey(x => x.Id);
        role.Property(x => x.Id).ValueGeneratedNever();
        role.Property(x => x.Name).HasMaxLength(100);
        role.Property(x => x.Description).HasMaxLength(200);
        role.Property(x => x.Version).IsConcurrencyToken();
        role.HasIndex(x => x.Position).IsUnique();
        var suspension = model.Entity<AccountSuspension>();
        suspension.ToTable("account_suspensions", "identity");
        suspension.HasKey(x => x.ActorId);
        suspension.Property(x => x.ActorId).ValueGeneratedNever();
        suspension.HasOne<UserAccount>().WithOne().HasForeignKey<AccountSuspension>(x => x.ActorId).OnDelete(DeleteBehavior.Restrict);
        var staff = model.Entity<StaffAssignment>();
        staff.ToTable("staff_assignments", "authorization", t =>
            t.HasCheckConstraint("ck_staff_assigner", "\"AssignedBy\" IS NULL OR \"AssignedBy\" <> \"ActorId\""));
        staff.HasKey(x => x.ActorId);
        staff.Property(x => x.ActorId).ValueGeneratedNever();
        staff.Property(x => x.Email).HasMaxLength(254);
        staff.HasIndex(x => x.Email).IsUnique();
        staff.Property(x => x.Version).IsConcurrencyToken();
        staff.HasOne<StaffRoleRecord>().WithMany().HasForeignKey(x => x.RoleId).OnDelete(DeleteBehavior.Restrict);
        staff.HasOne<UserAccount>().WithMany().HasForeignKey(x => x.ActorId).OnDelete(DeleteBehavior.Restrict);
        var proposal = model.Entity<ChangeProposal>();
        proposal.ToTable("change_proposals", "authorization", t =>
            t.HasCheckConstraint("ck_change_proposal", "\"ResourceVersion\" > 0 AND \"ExpiresAt\" > \"CreatedAt\" AND \"Digest\" ~ '^[0-9a-f]{64}$'"));
        proposal.HasKey(x => new { x.Kind, x.ResourceId });
        proposal.Property(x => x.Kind).HasMaxLength(64);
        proposal.Property(x => x.ProposalId).IsConcurrencyToken();
        proposal.Property(x => x.Digest).HasMaxLength(64);
        proposal.Property(x => x.Payload).HasMaxLength(40_000); // A zone boundary has up to 512 points.
        proposal.HasOne<UserAccount>().WithMany().HasForeignKey(x => x.RequesterId).OnDelete(DeleteBehavior.Restrict);
        var audit = model.Entity<AuditEntry>();
        audit.ToTable("audit_entries", "authorization");
        audit.HasKey(x => x.Id);
        audit.Property(x => x.Id).ValueGeneratedNever();
        audit.Property(x => x.Action).HasMaxLength(64);
        audit.Property(x => x.ResourceType).HasMaxLength(64);
        audit.Property(x => x.Before).HasMaxLength(4000);
        audit.Property(x => x.After).HasMaxLength(4000);
        audit.HasIndex(x => new { x.OccurredAt, x.Id });
    }
}
