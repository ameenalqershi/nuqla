using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Nuqla.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SafetyStorage : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "safety");

            migrationBuilder.CreateTable(
                name: "incidents",
                schema: "safety",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Number = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    Category = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Description = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    ReporterId = table.Column<Guid>(type: "uuid", nullable: true),
                    ReporterRole = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    TripId = table.Column<Guid>(type: "uuid", nullable: true),
                    Latitude = table.Column<double>(type: "double precision", nullable: true),
                    Longitude = table.Column<double>(type: "double precision", nullable: true),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    AssignedStaffId = table.Column<Guid>(type: "uuid", nullable: true),
                    DecisionReason = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    DecisionNotes = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_incidents", x => x.Id);
                    table.CheckConstraint("ck_incident_place", "(\"Latitude\" IS NULL) = (\"Longitude\" IS NULL)");
                    table.CheckConstraint("ck_incident_reporter", "(\"ReporterId\" IS NULL) = (\"Category\" = 'routeDeviation') AND (\"ReporterId\" IS NULL) = (\"ReporterRole\" IS NULL)");
                    table.CheckConstraint("ck_incident_resolved", "\"Status\" <> 2 OR (\"AssignedStaffId\" IS NOT NULL AND \"DecisionReason\" IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_incidents_accounts_AssignedStaffId",
                        column: x => x.AssignedStaffId,
                        principalSchema: "identity",
                        principalTable: "accounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_incidents_accounts_ReporterId",
                        column: x => x.ReporterId,
                        principalSchema: "identity",
                        principalTable: "accounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_incidents_trips_TripId",
                        column: x => x.TripId,
                        principalSchema: "trips",
                        principalTable: "trips",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "trip_share_grants",
                schema: "safety",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    trip_id = table.Column<Guid>(type: "uuid", nullable: false),
                    issuer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    token_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    revoked_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_trip_share_grants", x => x.id);
                    table.CheckConstraint("ck_share_digest", "token_hash ~ '^[0-9A-F]{64}$'");
                    table.CheckConstraint("ck_share_expiry", "expires_at > created_at");
                    table.CheckConstraint("ck_share_identity", "trip_id <> '00000000-0000-0000-0000-000000000000'::uuid AND issuer_id <> '00000000-0000-0000-0000-000000000000'::uuid");
                    table.CheckConstraint("ck_share_revocation", "revoked_at IS NULL OR revoked_at >= created_at");
                    table.ForeignKey(
                        name: "FK_trip_share_grants_accounts_issuer_id",
                        column: x => x.issuer_id,
                        principalSchema: "identity",
                        principalTable: "accounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_trip_share_grants_trips_trip_id",
                        column: x => x.trip_id,
                        principalSchema: "trips",
                        principalTable: "trips",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_incidents_AssignedStaffId",
                schema: "safety",
                table: "incidents",
                column: "AssignedStaffId");

            migrationBuilder.CreateIndex(
                name: "IX_incidents_CreatedAt_Id",
                schema: "safety",
                table: "incidents",
                columns: new[] { "CreatedAt", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_incidents_Number",
                schema: "safety",
                table: "incidents",
                column: "Number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_incidents_ReporterId",
                schema: "safety",
                table: "incidents",
                column: "ReporterId");

            migrationBuilder.CreateIndex(
                name: "IX_incidents_TripId",
                schema: "safety",
                table: "incidents",
                column: "TripId",
                unique: true,
                filter: "\"Category\" = 'routeDeviation'");

            migrationBuilder.CreateIndex(
                name: "IX_trip_share_grants_issuer_id",
                schema: "safety",
                table: "trip_share_grants",
                column: "issuer_id");

            migrationBuilder.CreateIndex(
                name: "IX_trip_share_grants_token_hash",
                schema: "safety",
                table: "trip_share_grants",
                column: "token_hash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_trip_share_grants_trip_id",
                schema: "safety",
                table: "trip_share_grants",
                column: "trip_id",
                filter: "revoked_at IS NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "incidents",
                schema: "safety");

            migrationBuilder.DropTable(
                name: "trip_share_grants",
                schema: "safety");
        }
    }
}
