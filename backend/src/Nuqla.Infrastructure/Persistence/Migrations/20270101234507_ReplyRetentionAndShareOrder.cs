using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Nuqla.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ReplyRetentionAndShareOrder : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_idempotency_records_expires_at",
                schema: "foundation",
                table: "idempotency_records");

            migrationBuilder.AddColumn<long>(
                name: "sequence",
                schema: "safety",
                table: "trip_share_grants",
                type: "bigint",
                nullable: false,
                defaultValue: 0L)
                .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn);

            migrationBuilder.CreateIndex(
                name: "IX_idempotency_records_expires_at",
                schema: "foundation",
                table: "idempotency_records",
                column: "expires_at",
                filter: "response_json <> 'null'::jsonb");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_idempotency_records_expires_at",
                schema: "foundation",
                table: "idempotency_records");

            migrationBuilder.DropColumn(
                name: "sequence",
                schema: "safety",
                table: "trip_share_grants");

            migrationBuilder.CreateIndex(
                name: "IX_idempotency_records_expires_at",
                schema: "foundation",
                table: "idempotency_records",
                column: "expires_at");
        }
    }
}
