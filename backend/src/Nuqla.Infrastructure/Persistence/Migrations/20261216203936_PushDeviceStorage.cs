using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nuqla.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PushDeviceStorage : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "push_devices",
                schema: "support",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    SessionFamilyId = table.Column<Guid>(type: "uuid", nullable: false),
                    Token = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: false),
                    Platform = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_push_devices", x => x.Id);
                    table.CheckConstraint("ck_push_device_platform", "\"Platform\" IN ('android','ios')");
                });

            migrationBuilder.CreateIndex(
                name: "IX_push_devices_ActorId_UpdatedAt",
                schema: "support",
                table: "push_devices",
                columns: new[] { "ActorId", "UpdatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_push_devices_Token",
                schema: "support",
                table: "push_devices",
                column: "Token",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "push_devices",
                schema: "support");
        }
    }
}
