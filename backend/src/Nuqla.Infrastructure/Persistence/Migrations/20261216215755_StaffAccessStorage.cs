using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nuqla.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class StaffAccessStorage : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "audit_entries",
                schema: "authorization",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    Action = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    ResourceType = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    ResourceId = table.Column<Guid>(type: "uuid", nullable: false),
                    Before = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    After = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    OccurredAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_audit_entries", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "staff_roles",
                schema: "authorization",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Position = table.Column<int>(type: "integer", nullable: false),
                    Name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Description = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Owner = table.Column<bool>(type: "boolean", nullable: false),
                    Permissions = table.Column<string[]>(type: "text[]", nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_staff_roles", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "staff_assignments",
                schema: "authorization",
                columns: table => new
                {
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    RoleId = table.Column<Guid>(type: "uuid", nullable: false),
                    CityId = table.Column<Guid>(type: "uuid", nullable: true),
                    Email = table.Column<string>(type: "character varying(254)", maxLength: 254, nullable: false),
                    AssignedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    AssignedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ActivationNonce = table.Column<Guid>(type: "uuid", nullable: true),
                    ActivationExpiresAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ActivationFailures = table.Column<int>(type: "integer", nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_staff_assignments", x => x.ActorId);
                    table.CheckConstraint("ck_staff_assigner", "\"AssignedBy\" IS NULL OR \"AssignedBy\" <> \"ActorId\"");
                    table.ForeignKey(
                        name: "FK_staff_assignments_accounts_ActorId",
                        column: x => x.ActorId,
                        principalSchema: "identity",
                        principalTable: "accounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_staff_assignments_staff_roles_RoleId",
                        column: x => x.RoleId,
                        principalSchema: "authorization",
                        principalTable: "staff_roles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_audit_entries_OccurredAt_Id",
                schema: "authorization",
                table: "audit_entries",
                columns: new[] { "OccurredAt", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_staff_assignments_Email",
                schema: "authorization",
                table: "staff_assignments",
                column: "Email",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_staff_assignments_RoleId",
                schema: "authorization",
                table: "staff_assignments",
                column: "RoleId");

            migrationBuilder.CreateIndex(
                name: "IX_staff_roles_Position",
                schema: "authorization",
                table: "staff_roles",
                column: "Position",
                unique: true);
            migrationBuilder.Sql("""
                CREATE FUNCTION "authorization".protect_audit_entry() RETURNS trigger LANGUAGE plpgsql AS $fn$
                BEGIN RAISE EXCEPTION 'Audit history is immutable' USING ERRCODE='23514'; END;
                $fn$;
                CREATE TRIGGER protect_audit_entry BEFORE UPDATE OR DELETE OR TRUNCATE ON "authorization".audit_entries
                    FOR EACH STATEMENT EXECUTE FUNCTION "authorization".protect_audit_entry();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $fn$ BEGIN
                    IF EXISTS(SELECT 1 FROM "authorization".audit_entries) OR EXISTS(SELECT 1 FROM "authorization".staff_assignments)
                    THEN RAISE EXCEPTION 'Cannot discard staff access or audit history' USING ERRCODE='23514'; END IF;
                END $fn$;
                DROP TRIGGER protect_audit_entry ON "authorization".audit_entries;
                DROP FUNCTION "authorization".protect_audit_entry();
                """);
            migrationBuilder.DropTable(
                name: "audit_entries",
                schema: "authorization");

            migrationBuilder.DropTable(
                name: "staff_assignments",
                schema: "authorization");

            migrationBuilder.DropTable(
                name: "staff_roles",
                schema: "authorization");
        }
    }
}
