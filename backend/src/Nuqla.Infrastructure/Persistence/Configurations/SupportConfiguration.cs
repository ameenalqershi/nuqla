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
        drafts.Property(x => x.ConfirmedAt).IsConcurrencyToken();
        drafts.HasIndex(x => new { x.CreatorId, x.ExpiresAt });
    }

    private static string Encode(List<TicketMessage> messages) => JsonSerializer.Serialize(messages);
    private static List<TicketMessage> Decode(string json) =>
        (JsonSerializer.Deserialize<List<TicketMessage>>(json) ?? throw new InvalidOperationException("Invalid messages"))
        .Select(m => m with { AttachmentIds = Array.AsReadOnly(m.AttachmentIds.ToArray()) }).ToList();
}
