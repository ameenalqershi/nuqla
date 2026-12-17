using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nuqla.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AdministrationStorage : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "administration");

            migrationBuilder.CreateTable(
                name: "risk_reviews",
                schema: "administration",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Rule = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    OperationId = table.Column<Guid>(type: "uuid", nullable: false),
                    AccountId = table.Column<Guid>(type: "uuid", nullable: false),
                    AccountRole = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    AmountMinor = table.Column<long>(type: "bigint", nullable: false),
                    Evidence = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    Status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    ReasonCode = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    DecidedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    DecidedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_risk_reviews", x => x.Id);
                    table.CheckConstraint("ck_risk_review", "\"AmountMinor\" >= 0 AND (\"DecidedBy\" IS NULL) = (\"Status\" = 'Pending') AND (\"DecidedAt\" IS NULL) = (\"Status\" = 'Pending')\nAND (\"ReasonCode\" IS NOT NULL) = (\"Status\" = 'Confirmed') AND \"AccountRole\" IN ('rider','captain')");
                    table.ForeignKey(
                        name: "FK_risk_reviews_accounts_AccountId",
                        column: x => x.AccountId,
                        principalSchema: "identity",
                        principalTable: "accounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_risk_reviews_accounts_DecidedBy",
                        column: x => x.DecidedBy,
                        principalSchema: "identity",
                        principalTable: "accounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "setting_revisions",
                schema: "administration",
                columns: table => new
                {
                    Key = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false),
                    Value = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    ChangedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    ChangedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_setting_revisions", x => new { x.Key, x.Version });
                    table.CheckConstraint("ck_setting_revision", "\"Version\" > 1");
                    table.ForeignKey(
                        name: "FK_setting_revisions_accounts_ChangedBy",
                        column: x => x.ChangedBy,
                        principalSchema: "identity",
                        principalTable: "accounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_risk_reviews_AccountId",
                schema: "administration",
                table: "risk_reviews",
                column: "AccountId");

            migrationBuilder.CreateIndex(
                name: "IX_risk_reviews_CreatedAt",
                schema: "administration",
                table: "risk_reviews",
                column: "CreatedAt");

            migrationBuilder.CreateIndex(
                name: "IX_risk_reviews_DecidedBy",
                schema: "administration",
                table: "risk_reviews",
                column: "DecidedBy");

            migrationBuilder.CreateIndex(
                name: "IX_risk_reviews_Rule_OperationId",
                schema: "administration",
                table: "risk_reviews",
                columns: new[] { "Rule", "OperationId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_risk_reviews_waiting",
                schema: "administration",
                table: "risk_reviews",
                columns: new[] { "Rule", "AccountId" },
                unique: true,
                filter: "\"Status\" = 'Pending'");

            migrationBuilder.CreateIndex(
                name: "IX_setting_revisions_ChangedBy",
                schema: "administration",
                table: "setting_revisions",
                column: "ChangedBy");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "risk_reviews",
                schema: "administration");

            migrationBuilder.DropTable(
                name: "setting_revisions",
                schema: "administration");
        }
    }
}
