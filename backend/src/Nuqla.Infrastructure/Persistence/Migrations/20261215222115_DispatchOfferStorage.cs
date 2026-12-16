using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nuqla.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class DispatchOfferStorage : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "dispatch");

            migrationBuilder.CreateTable(
                name: "offers",
                schema: "dispatch",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TripId = table.Column<Guid>(type: "uuid", nullable: false),
                    RiderId = table.Column<Guid>(type: "uuid", nullable: false),
                    CaptainId = table.Column<Guid>(type: "uuid", nullable: false),
                    VehicleId = table.Column<Guid>(type: "uuid", nullable: false),
                    CategoryId = table.Column<Guid>(type: "uuid", nullable: false),
                    TripVersion = table.Column<long>(type: "bigint", nullable: false),
                    CategoryVersion = table.Column<long>(type: "bigint", nullable: false),
                    DutyVersion = table.Column<long>(type: "bigint", nullable: false),
                    Passengers = table.Column<int>(type: "integer", nullable: false),
                    PickupLatitude = table.Column<double>(type: "double precision", nullable: false),
                    PickupLongitude = table.Column<double>(type: "double precision", nullable: false),
                    IssuedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ExpiresAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    State = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false),
                    ResolvedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    AssignedTripVersion = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_offers", x => x.Id);
                    table.CheckConstraint("ck_offer_deadline", "\"ExpiresAt\" > \"IssuedAt\" AND (\"ResolvedAt\" IS NULL OR \"ResolvedAt\" >= \"IssuedAt\")");
                    table.CheckConstraint("ck_offer_evidence", "\"Id\" <> '00000000-0000-0000-0000-000000000000' AND\n\"TripId\" <> '00000000-0000-0000-0000-000000000000' AND\n\"RiderId\" <> '00000000-0000-0000-0000-000000000000' AND\n\"CaptainId\" <> '00000000-0000-0000-0000-000000000000' AND\n\"VehicleId\" <> '00000000-0000-0000-0000-000000000000' AND\n\"CategoryId\" <> '00000000-0000-0000-0000-000000000000' AND\n\"RiderId\" <> \"CaptainId\" AND \"TripVersion\" > 0 AND\n\"CategoryVersion\" > 0 AND \"DutyVersion\" > 0 AND \"Passengers\" > 0");
                    table.CheckConstraint("ck_offer_point", "\"PickupLatitude\" BETWEEN -90 AND 90 AND \"PickupLongitude\" BETWEEN -180 AND 180");
                    table.CheckConstraint("ck_offer_state", "(\"State\" = 'Pending' AND \"Version\" = 1 AND \"ResolvedAt\" IS NULL AND \"AssignedTripVersion\" IS NULL)\nOR (\"State\" = 'Accepted' AND \"Version\" = 2 AND \"ResolvedAt\" IS NOT NULL AND\n    \"ResolvedAt\" < \"ExpiresAt\" AND \"AssignedTripVersion\" IS NOT NULL AND \"AssignedTripVersion\" > \"TripVersion\")\nOR (\"State\" IN ('Rejected','Superseded') AND \"Version\" = 2 AND \"ResolvedAt\" IS NOT NULL AND\n    \"ResolvedAt\" < \"ExpiresAt\" AND \"AssignedTripVersion\" IS NULL)\nOR (\"State\" = 'Expired' AND \"Version\" = 2 AND \"ResolvedAt\" IS NOT NULL AND\n    \"ResolvedAt\" >= \"ExpiresAt\" AND \"AssignedTripVersion\" IS NULL)");
                });

            migrationBuilder.CreateIndex(
                name: "IX_offers_CaptainId_State_ExpiresAt",
                schema: "dispatch",
                table: "offers",
                columns: new[] { "CaptainId", "State", "ExpiresAt" });

            migrationBuilder.CreateIndex(
                name: "IX_offers_TripId_State",
                schema: "dispatch",
                table: "offers",
                columns: new[] { "TripId", "State" });

            migrationBuilder.CreateIndex(
                name: "IX_offers_TripId_TripVersion",
                schema: "dispatch",
                table: "offers",
                columns: new[] { "TripId", "TripVersion" },
                unique: true,
                filter: "\"State\" = 'Accepted'");

            migrationBuilder.CreateIndex(
                name: "IX_offers_TripId_TripVersion_CaptainId",
                schema: "dispatch",
                table: "offers",
                columns: new[] { "TripId", "TripVersion", "CaptainId" },
                unique: true,
                filter: "\"State\" = 'Pending'");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "offers",
                schema: "dispatch");
        }
    }
}
