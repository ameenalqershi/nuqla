using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Nuqla.Domain.Support;

namespace Nuqla.Infrastructure.Persistence.Configurations;

/// <summary>Explicit activation by the coordinated migration/composition owner.
/// Intentionally not auto-discovered by ApplyConfigurationsFromAssembly until the
/// shared EF snapshot and migration are prepared together.</summary>
public static class SupportConfiguration
{
    public static void Configure(ModelBuilder model, string schema = "support")
    {
        var tickets = model.Entity<SupportTicket>();
        tickets.ToTable("tickets", schema, t =>
        {
            t.HasCheckConstraint("ck_ticket_version", "\"Version\" >= 1");
            t.HasCheckConstraint("ck_ticket_status", "\"Status\" IN ('Open','InProgress','Closed')");
            t.HasCheckConstraint("ck_ticket_closed", "(\"Status\" = 'Closed') = (\"ClosedAt\" IS NOT NULL AND \"ClosureReason\" IS NOT NULL)");
            t.HasCheckConstraint("ck_ticket_changed", "\"ChangedAt\" >= \"CreatedAt\" AND (\"ClosedAt\" IS NULL OR \"ClosedAt\" <= \"ChangedAt\")");
            t.HasCheckConstraint("ck_ticket_role", "\"RequesterRole\" IN ('Rider','Captain')");
        });
        tickets.HasKey(x => x.Id);
        tickets.Property(x => x.Id).ValueGeneratedNever();
        tickets.Property(x => x.Subject).HasMaxLength(200).IsRequired();
        tickets.Property(x => x.Category).HasMaxLength(100).IsRequired();
        tickets.Property(x => x.RequesterRole).HasConversion<string>().HasMaxLength(16);
        tickets.Property(x => x.Status).HasConversion<string>().HasMaxLength(16);
        tickets.Property(x => x.ClosureReason).HasMaxLength(2000);
        tickets.Property(x => x.Version).IsConcurrencyToken();
        tickets.HasIndex(x => new { x.RequesterId, x.Id });
        tickets.HasIndex(x => new { x.AssignedStaffId, x.Status, x.Id });
        tickets.Ignore(x => x.Messages);
        var messages = tickets.Property<List<TicketMessage>>("_messages")
            .UsePropertyAccessMode(PropertyAccessMode.Field)
            .HasColumnName("messages").HasColumnType("jsonb").IsRequired()
            .HasConversion(v => Encode(v), v => Decode(v));
        messages.Metadata.SetValueComparer(new ValueComparer<List<TicketMessage>>(
            (a, b) => Encode(a!) == Encode(b!),
            a => StringComparer.Ordinal.GetHashCode(Encode(a)),
            a => Decode(Encode(a))));

        var notices = model.Entity<RecipientNotice>();
        notices.ToTable("notices", schema, t =>
        {
            t.HasCheckConstraint("ck_notice_read", "\"ReadAt\" IS NULL OR \"ReadAt\" >= \"CreatedAt\"");
            t.HasCheckConstraint("ck_notice_delivery", "\"DeliveryStatus\" IN ('Pending','Delivered','Failed')");
            t.HasCheckConstraint("ck_notice_resource", "(\"ResourceId\" IS NULL) = (\"ResourceKind\" IS NULL)");
        });
        notices.HasKey(x => x.Id);
        notices.Property(x => x.Id).ValueGeneratedNever();
        notices.Property(x => x.Title).HasMaxLength(200).IsRequired();
        notices.Property(x => x.Body).HasMaxLength(5000).IsRequired();
        notices.Property(x => x.Kind).HasMaxLength(100).IsRequired();
        notices.Property(x => x.ResourceKind).HasMaxLength(100);
        notices.Property(x => x.DeliveryStatus).HasConversion<string>().HasMaxLength(16);
        notices.Property(x => x.ReadAt).IsConcurrencyToken();
        notices.Property(x => x.DeliveryUpdatedAt).IsConcurrencyToken();
        notices.HasIndex(x => new { x.RecipientId, x.Id });

        var drafts = model.Entity<NoticeDraft>();
        drafts.ToTable("notice_drafts", schema, t =>
        {
            t.HasCheckConstraint("ck_notice_draft_count", "\"RecipientCount\" >= 0");
            t.HasCheckConstraint("ck_notice_draft_expiry", "\"ExpiresAt\" > \"CreatedAt\"");
            t.HasCheckConstraint("ck_notice_draft_audience", "\"Audience\" IN ('riders','captains','staff','all')");
        });
        drafts.HasKey(x => x.Id);
        drafts.Property(x => x.Id).ValueGeneratedNever();
        drafts.Property(x => x.Title).HasMaxLength(200).IsRequired();
        drafts.Property(x => x.Body).HasMaxLength(5000).IsRequired();
        drafts.Property(x => x.Audience).HasMaxLength(16).IsRequired();
        drafts.Property(x => x.RecipientFingerprint).HasMaxLength(64).IsRequired();
        drafts.Property(x => x.ConfirmedAt).IsConcurrencyToken();
        drafts.HasIndex(x => new { x.CreatorId, x.ExpiresAt });

        var attachments = model.Entity<SupportAttachment>();
        attachments.ToTable("ticket_attachments", schema, t =>
        {
            t.HasCheckConstraint("ck_attachment_size", "\"SizeBytes\" BETWEEN 1 AND 20971520");
            t.HasCheckConstraint("ck_attachment_purpose", "\"Purpose\" IN ('ticket','identity','vehicleDocument') AND (\"TicketId\" IS NULL OR \"Purpose\" = 'ticket')");
            t.HasCheckConstraint("ck_attachment_version", "\"Version\" >= 1");
            t.HasCheckConstraint("ck_attachment_status", "\"Status\" IN ('Pending','Verifying','Ready','Rejected','Expired')");
            t.HasCheckConstraint("ck_attachment_ready", "(\"Status\" = 'Ready') = (\"ObjectVersion\" IS NOT NULL)");
            t.HasCheckConstraint("ck_attachment_link", "\"TicketId\" IS NULL OR \"Status\" = 'Ready'");
            t.HasCheckConstraint("ck_attachment_expiry", "\"ExpiresAt\" > \"CreatedAt\"");
            t.HasCheckConstraint("ck_attachment_sha256", "\"Sha256\" ~ '^[0-9a-f]{64}$'");
        });
        attachments.HasKey(x => x.Id);
        attachments.Property(x => x.Id).ValueGeneratedNever();
        attachments.Property(x => x.Purpose).HasMaxLength(32).HasDefaultValue(SupportAttachment.TicketPurpose).IsRequired();
        attachments.Property(x => x.FileName).HasMaxLength(255).IsRequired();
        attachments.Property(x => x.ContentType).HasMaxLength(100).IsRequired();
        attachments.Property(x => x.Sha256).HasMaxLength(64).IsRequired();
        attachments.Property(x => x.Status).HasConversion<string>().HasMaxLength(16);
        attachments.Property(x => x.ObjectVersion).HasMaxLength(512);
        attachments.Property(x => x.FailureCode).HasMaxLength(100);
        attachments.Property(x => x.Version).IsConcurrencyToken();
        attachments.HasIndex(x => new { x.OwnerId, x.Id });
        attachments.HasIndex(x => new { x.TicketId, x.Id });
        attachments.HasOne<SupportTicket>().WithMany().HasForeignKey(x => x.TicketId).OnDelete(DeleteBehavior.Restrict);

        var devices = model.Entity<PushDevice>();
        devices.ToTable("push_devices", schema, t =>
            t.HasCheckConstraint("ck_push_device_platform", "\"Platform\" IN ('android','ios')"));
        devices.HasKey(x => x.Id);
        devices.Property(x => x.Id).ValueGeneratedNever();
        devices.Property(x => x.Token).HasMaxLength(2048).IsRequired();
        devices.Property(x => x.Platform).HasMaxLength(16).IsRequired();
        devices.HasIndex(x => x.Token).IsUnique();
        devices.HasIndex(x => new { x.ActorId, x.UpdatedAt });
    }

    private static string Encode(List<TicketMessage> messages) => JsonSerializer.Serialize(messages);
    private static List<TicketMessage> Decode(string json) =>
        (JsonSerializer.Deserialize<List<TicketMessage>>(json) ?? throw new InvalidOperationException("Invalid messages"))
        .Select(m => m with { AttachmentIds = Array.AsReadOnly(m.AttachmentIds.ToArray()) }).ToList();
}
