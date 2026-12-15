using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nuqla.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ResourceAuthorizationStorage : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "authorization");

            migrationBuilder.CreateTable(
                name: "resource_grants",
                schema: "authorization",
                columns: table => new
                {
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    Permission = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    ResourceKind = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    ResourceId = table.Column<Guid>(type: "uuid", nullable: false),
                    GrantedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    GrantedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    RevokedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    RevokedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Version = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_resource_grants", x => new { x.ActorId, x.Permission, x.ResourceKind, x.ResourceId });
                    table.CheckConstraint("ck_resource_grant_ids", "\"ActorId\" <> '00000000-0000-0000-0000-000000000000' AND\n\"ResourceId\" <> '00000000-0000-0000-0000-000000000000' AND\n\"GrantedBy\" <> '00000000-0000-0000-0000-000000000000' AND \"ActorId\" <> \"GrantedBy\"");
                    table.CheckConstraint("ck_resource_grant_keys", "\"Permission\" ~ '^[A-Za-z0-9._-]{1,128}$' AND\n\"ResourceKind\" ~ '^[A-Za-z0-9._-]{1,128}$'");
                    table.CheckConstraint("ck_resource_grant_state", "(\"RevokedAt\" IS NULL AND \"RevokedBy\" IS NULL AND \"Version\" = 1)\nOR (\"RevokedAt\" IS NOT NULL AND \"RevokedAt\" >= \"GrantedAt\" AND \"RevokedBy\" IS NOT NULL AND\n\"RevokedBy\" <> '00000000-0000-0000-0000-000000000000' AND \"Version\" = 2)");
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "resource_grants",
                schema: "authorization");
        }
    }
}
