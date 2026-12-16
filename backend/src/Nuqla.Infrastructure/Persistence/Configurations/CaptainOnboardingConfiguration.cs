using Microsoft.EntityFrameworkCore;
using Nuqla.Domain.CaptainOnboarding;

namespace Nuqla.Infrastructure.Persistence.Configurations;

/// <summary>Opt-in mapping for serial migration integration; not auto-discovered.</summary>
public static class CaptainOnboardingConfiguration
{
    public static void Configure(ModelBuilder model, string schema = "captain_onboarding")
    {
        var r = model.Entity<CaptainReviewRevision>();
        r.ToTable("review_revisions", schema, t =>
        {
            t.HasCheckConstraint("ck_review_revision_positive", "\"Version\" > 0");
            t.HasCheckConstraint("ck_review_revision_captain", "\"CaptainId\" <> '00000000-0000-0000-0000-000000000000'");
            t.HasCheckConstraint("ck_review_revision_approval", """
                ("ApprovedPolicyId" IS NULL AND "ApprovedPolicyVersion" IS NULL AND "ApprovalReviewerId" IS NULL AND "ApprovalAuditId" IS NULL)
                OR ("ApprovedPolicyId" IS NOT NULL AND "ApprovedPolicyId" <> '00000000-0000-0000-0000-000000000000'
                AND "ApprovedPolicyVersion" IS NOT NULL AND "ApprovedPolicyVersion" > 0
                AND "ApprovalReviewerId" IS NOT NULL AND "ApprovalReviewerId" <> "CaptainId"
                AND "ApprovalReviewerId" <> '00000000-0000-0000-0000-000000000000'
                AND "ApprovalAuditId" IS NOT NULL AND "ApprovalAuditId" <> '00000000-0000-0000-0000-000000000000')
                """);
        });
        r.HasKey(x => x.CaptainId);
        r.Property(x => x.CaptainId).ValueGeneratedNever();
        r.Property(x => x.Version).IsConcurrencyToken();
        r.HasIndex(x => x.ApprovalAuditId).IsUnique();
        var d = model.Entity<DocumentReview>();
        d.ToTable("document_reviews", schema, t =>
        {
            t.HasCheckConstraint("ck_document_ids", """
                "Id" <> '00000000-0000-0000-0000-000000000000' AND "VerifiedFileId" <> '00000000-0000-0000-0000-000000000000'
                AND "CaptainId" <> '00000000-0000-0000-0000-000000000000'
                """);
            t.HasCheckConstraint("ck_document_scope", """
                ("VehicleId" IS NULL AND "DetailsVersion" IS NULL) OR
                ("VehicleId" IS NOT NULL AND "VehicleId" <> '00000000-0000-0000-0000-000000000000'
                 AND "DetailsVersion" IS NOT NULL AND "DetailsVersion" > 0)
                """);
            t.HasCheckConstraint("ck_document_window", "\"ExpiresAt\" > \"SubmittedAt\"");
            t.HasCheckConstraint("ck_document_instructions", "\"ReuploadInstructions\" IS NULL OR (\"State\" = 'Rejected' AND length(btrim(\"ReuploadInstructions\")) > 0)");
            t.HasCheckConstraint("ck_document_kind", "length(btrim(\"Kind\")) > 0 AND \"Kind\" = btrim(\"Kind\")");
            t.HasCheckConstraint("ck_document_decision", """
                ("State" = 'Pending' AND "Version" = 1 AND "ReviewerId" IS NULL AND "AuditId" IS NULL AND "DecidedAt" IS NULL AND "Reason" IS NULL)
                OR ("State" IN ('Approved','Rejected','Revoked') AND "Version" > 1
                 AND "ReviewerId" IS NOT NULL AND "ReviewerId" <> "CaptainId" AND "ReviewerId" <> '00000000-0000-0000-0000-000000000000'
                 AND "AuditId" IS NOT NULL AND "AuditId" <> '00000000-0000-0000-0000-000000000000'
                 AND "DecidedAt" IS NOT NULL AND "DecidedAt" >= "SubmittedAt"
                 AND (("State" = 'Approved' AND "Reason" IS NULL AND "DecidedAt" < "ExpiresAt")
                   OR ("State" IN ('Rejected','Revoked') AND "Reason" IS NOT NULL AND length(btrim("Reason")) > 0)))
                """);
        });
        d.HasKey(x => x.Id);
        d.Property(x => x.Id).ValueGeneratedNever();
        d.Property(x => x.Version).IsConcurrencyToken();
        d.Property(x => x.State).HasConversion<string>().HasMaxLength(16);
        d.Property(x => x.Kind).HasMaxLength(128).UseCollation("C");
        d.Property(x => x.Reason).HasMaxLength(500);
        d.Property(x => x.ReuploadInstructions).HasMaxLength(500);
        d.HasIndex(x => x.VerifiedFileId).IsUnique();
        d.HasIndex(x => x.AuditId).IsUnique();
        d.HasIndex(x => new { x.CaptainId, x.Kind, x.SubmittedAt }).IsUnique()
            .HasFilter("\"VehicleId\" IS NULL");
        d.HasIndex(x => new { x.CaptainId, x.VehicleId, x.DetailsVersion, x.Kind, x.SubmittedAt }).IsUnique()
            .HasFilter("\"VehicleId\" IS NOT NULL");
        d.HasOne<CaptainReviewRevision>().WithMany().HasForeignKey(x => x.CaptainId).OnDelete(DeleteBehavior.Restrict);
        // Historical references remain after the current decision is replaced.
        d.HasAlternateKey(x => new { x.Id, x.CaptainId });
        var history = model.Entity<ReviewDecisionRecord>();
        history.ToTable("review_decisions", schema, t =>
        {
            t.HasCheckConstraint("ck_review_decision_record", """
                "AuditId" <> '00000000-0000-0000-0000-000000000000'
                AND "ReviewerId" <> '00000000-0000-0000-0000-000000000000'
                AND "ReviewerId" <> "CaptainId" AND "ReviewVersion" > 1
                AND (("DocumentId" IS NULL AND "Decision" = 'approveCaptain')
                  OR ("DocumentId" IS NOT NULL AND "Decision" IN ('approve','reject','revoke')))
                AND (("Decision" IN ('reject','revoke') AND "Reason" IS NOT NULL AND length(btrim("Reason")) > 0)
                  OR ("Decision" IN ('approve','approveCaptain') AND "Reason" IS NULL))
                """);
        });
        history.HasKey(x => x.AuditId);
        history.Property(x => x.AuditId).ValueGeneratedNever();
        history.Property(x => x.Decision).HasMaxLength(16);
        history.Property(x => x.Reason).HasMaxLength(500);
        history.HasIndex(x => new { x.CaptainId, x.ReviewVersion }).IsUnique();
        history.HasOne<CaptainReviewRevision>().WithMany().HasForeignKey(x => x.CaptainId).OnDelete(DeleteBehavior.Restrict);
        history.HasOne<DocumentReview>().WithMany()
            .HasForeignKey(x => new { x.DocumentId, x.CaptainId })
            .HasPrincipalKey(x => new { x.Id, x.CaptainId }).OnDelete(DeleteBehavior.Restrict);
        var views = model.Entity<DocumentFileView>();
        views.ToTable("document_file_views", schema);
        views.HasKey(x => x.Id);
        views.Property(x => x.Id).ValueGeneratedNever();
        views.HasIndex(x => new { x.DocumentId, x.ReviewerId });
        views.HasOne<DocumentReview>().WithMany().HasForeignKey(x => x.DocumentId).OnDelete(DeleteBehavior.Restrict);
        var joined = model.Entity<CaptainRegistrationRecord>();
        joined.ToTable("registrations", schema, t => t.HasCheckConstraint("ck_registration_identity", """
            ("ProtectedNationalNumber" IS NULL) = ("NationalNumberFingerprint" IS NULL)
            AND ("ProtectedNationalNumber" IS NULL) = ("IdentitySubmittedAt" IS NULL)
            """));
        joined.HasKey(x => x.CaptainId);
        joined.Property(x => x.CaptainId).ValueGeneratedNever();
        joined.Property(x => x.ProtectedNationalNumber).HasMaxLength(1024);
        joined.Property(x => x.NationalNumberFingerprint).HasMaxLength(64);
        joined.HasIndex(x => x.NationalNumberFingerprint).IsUnique();
        joined.HasIndex(x => x.CityId);
        joined.HasOne<Nuqla.Domain.Identity.UserAccount>().WithMany().HasForeignKey(x => x.CaptainId).OnDelete(DeleteBehavior.Restrict);
        var vehicles = model.Entity<VehicleDecisionRecord>();
        vehicles.ToTable("vehicle_decisions", schema);
        vehicles.HasKey(x => x.Id);
        vehicles.Property(x => x.Id).ValueGeneratedNever();
        vehicles.Property(x => x.Reason).HasMaxLength(500);
        vehicles.HasIndex(x => new { x.VehicleId, x.VehicleVersion }).IsUnique();
    }
}
