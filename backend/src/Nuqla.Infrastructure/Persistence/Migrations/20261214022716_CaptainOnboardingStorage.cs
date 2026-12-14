using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nuqla.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CaptainOnboardingStorage : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "captain_onboarding");

            migrationBuilder.CreateTable(
                name: "review_revisions",
                schema: "captain_onboarding",
                columns: table => new
                {
                    CaptainId = table.Column<Guid>(type: "uuid", nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false),
                    ApprovedPolicyId = table.Column<Guid>(type: "uuid", nullable: true),
                    ApprovedPolicyVersion = table.Column<long>(type: "bigint", nullable: true),
                    ApprovalReviewerId = table.Column<Guid>(type: "uuid", nullable: true),
                    ApprovalAuditId = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_review_revisions", x => x.CaptainId);
                    table.CheckConstraint("ck_review_revision_approval", "(\"ApprovedPolicyId\" IS NULL AND \"ApprovedPolicyVersion\" IS NULL AND \"ApprovalReviewerId\" IS NULL AND \"ApprovalAuditId\" IS NULL)\nOR (\"ApprovedPolicyId\" IS NOT NULL AND \"ApprovedPolicyId\" <> '00000000-0000-0000-0000-000000000000'\nAND \"ApprovedPolicyVersion\" IS NOT NULL AND \"ApprovedPolicyVersion\" > 0\nAND \"ApprovalReviewerId\" IS NOT NULL AND \"ApprovalReviewerId\" <> \"CaptainId\"\nAND \"ApprovalReviewerId\" <> '00000000-0000-0000-0000-000000000000'\nAND \"ApprovalAuditId\" IS NOT NULL AND \"ApprovalAuditId\" <> '00000000-0000-0000-0000-000000000000')");
                    table.CheckConstraint("ck_review_revision_captain", "\"CaptainId\" <> '00000000-0000-0000-0000-000000000000'");
                    table.CheckConstraint("ck_review_revision_positive", "\"Version\" > 0");
                });

            migrationBuilder.CreateTable(
                name: "document_reviews",
                schema: "captain_onboarding",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CaptainId = table.Column<Guid>(type: "uuid", nullable: false),
                    VehicleId = table.Column<Guid>(type: "uuid", nullable: true),
                    DetailsVersion = table.Column<long>(type: "bigint", nullable: true),
                    Kind = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false, collation: "C"),
                    VerifiedFileId = table.Column<Guid>(type: "uuid", nullable: false),
                    SubmittedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ExpiresAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    State = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false),
                    ReviewerId = table.Column<Guid>(type: "uuid", nullable: true),
                    AuditId = table.Column<Guid>(type: "uuid", nullable: true),
                    DecidedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_document_reviews", x => x.Id);
                    table.UniqueConstraint("AK_document_reviews_Id_CaptainId", x => new { x.Id, x.CaptainId });
                    table.CheckConstraint("ck_document_decision", "(\"State\" = 'Pending' AND \"Version\" = 1 AND \"ReviewerId\" IS NULL AND \"AuditId\" IS NULL AND \"DecidedAt\" IS NULL AND \"Reason\" IS NULL)\nOR (\"State\" IN ('Approved','Rejected','Revoked') AND \"Version\" > 1\n AND \"ReviewerId\" IS NOT NULL AND \"ReviewerId\" <> \"CaptainId\" AND \"ReviewerId\" <> '00000000-0000-0000-0000-000000000000'\n AND \"AuditId\" IS NOT NULL AND \"AuditId\" <> '00000000-0000-0000-0000-000000000000'\n AND \"DecidedAt\" IS NOT NULL AND \"DecidedAt\" >= \"SubmittedAt\"\n AND ((\"State\" = 'Approved' AND \"Reason\" IS NULL AND \"DecidedAt\" < \"ExpiresAt\")\n   OR (\"State\" IN ('Rejected','Revoked') AND \"Reason\" IS NOT NULL AND length(btrim(\"Reason\")) > 0)))");
                    table.CheckConstraint("ck_document_ids", "\"Id\" <> '00000000-0000-0000-0000-000000000000' AND \"VerifiedFileId\" <> '00000000-0000-0000-0000-000000000000'\nAND \"CaptainId\" <> '00000000-0000-0000-0000-000000000000'");
                    table.CheckConstraint("ck_document_kind", "length(btrim(\"Kind\")) > 0 AND \"Kind\" = btrim(\"Kind\")");
                    table.CheckConstraint("ck_document_scope", "(\"VehicleId\" IS NULL AND \"DetailsVersion\" IS NULL) OR\n(\"VehicleId\" IS NOT NULL AND \"VehicleId\" <> '00000000-0000-0000-0000-000000000000'\n AND \"DetailsVersion\" IS NOT NULL AND \"DetailsVersion\" > 0)");
                    table.CheckConstraint("ck_document_window", "\"ExpiresAt\" > \"SubmittedAt\"");
                    table.ForeignKey(
                        name: "FK_document_reviews_review_revisions_CaptainId",
                        column: x => x.CaptainId,
                        principalSchema: "captain_onboarding",
                        principalTable: "review_revisions",
                        principalColumn: "CaptainId",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "review_decisions",
                schema: "captain_onboarding",
                columns: table => new
                {
                    AuditId = table.Column<Guid>(type: "uuid", nullable: false),
                    CaptainId = table.Column<Guid>(type: "uuid", nullable: false),
                    DocumentId = table.Column<Guid>(type: "uuid", nullable: true),
                    ReviewVersion = table.Column<long>(type: "bigint", nullable: false),
                    ReviewerId = table.Column<Guid>(type: "uuid", nullable: false),
                    Decision = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    At = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_review_decisions", x => x.AuditId);
                    table.CheckConstraint("ck_review_decision_record", "\"AuditId\" <> '00000000-0000-0000-0000-000000000000'\nAND \"ReviewerId\" <> '00000000-0000-0000-0000-000000000000'\nAND \"ReviewerId\" <> \"CaptainId\" AND \"ReviewVersion\" > 1\nAND ((\"DocumentId\" IS NULL AND \"Decision\" = 'approveCaptain')\n  OR (\"DocumentId\" IS NOT NULL AND \"Decision\" IN ('approve','reject','revoke')))\nAND ((\"Decision\" IN ('reject','revoke') AND \"Reason\" IS NOT NULL AND length(btrim(\"Reason\")) > 0)\n  OR (\"Decision\" IN ('approve','approveCaptain') AND \"Reason\" IS NULL))");
                    table.ForeignKey(
                        name: "FK_review_decisions_document_reviews_DocumentId_CaptainId",
                        columns: x => new { x.DocumentId, x.CaptainId },
                        principalSchema: "captain_onboarding",
                        principalTable: "document_reviews",
                        principalColumns: new[] { "Id", "CaptainId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_review_decisions_review_revisions_CaptainId",
                        column: x => x.CaptainId,
                        principalSchema: "captain_onboarding",
                        principalTable: "review_revisions",
                        principalColumn: "CaptainId",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_document_reviews_AuditId",
                schema: "captain_onboarding",
                table: "document_reviews",
                column: "AuditId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_document_reviews_CaptainId_Kind_SubmittedAt",
                schema: "captain_onboarding",
                table: "document_reviews",
                columns: new[] { "CaptainId", "Kind", "SubmittedAt" },
                unique: true,
                filter: "\"VehicleId\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_document_reviews_CaptainId_VehicleId_DetailsVersion_Kind_Su~",
                schema: "captain_onboarding",
                table: "document_reviews",
                columns: new[] { "CaptainId", "VehicleId", "DetailsVersion", "Kind", "SubmittedAt" },
                unique: true,
                filter: "\"VehicleId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_document_reviews_VerifiedFileId",
                schema: "captain_onboarding",
                table: "document_reviews",
                column: "VerifiedFileId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_review_decisions_CaptainId_ReviewVersion",
                schema: "captain_onboarding",
                table: "review_decisions",
                columns: new[] { "CaptainId", "ReviewVersion" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_review_decisions_DocumentId_CaptainId",
                schema: "captain_onboarding",
                table: "review_decisions",
                columns: new[] { "DocumentId", "CaptainId" });

            migrationBuilder.CreateIndex(
                name: "IX_review_revisions_ApprovalAuditId",
                schema: "captain_onboarding",
                table: "review_revisions",
                column: "ApprovalAuditId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "review_decisions",
                schema: "captain_onboarding");

            migrationBuilder.DropTable(
                name: "document_reviews",
                schema: "captain_onboarding");

            migrationBuilder.DropTable(
                name: "review_revisions",
                schema: "captain_onboarding");
        }
    }
}
