using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nuqla.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class TripStartVerificationStorage : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_trip_assignment_state",
                schema: "trips",
                table: "trips");

            migrationBuilder.DropCheckConstraint(
                name: "ck_trip_time",
                schema: "trips",
                table: "trips");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "StartedAt",
                schema: "trips",
                table: "trips",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "start_challenges",
                schema: "trips",
                columns: table => new
                {
                    TripId = table.Column<Guid>(type: "uuid", nullable: false),
                    TripVersion = table.Column<long>(type: "bigint", nullable: false),
                    Nonce = table.Column<byte[]>(type: "bytea", nullable: false),
                    IssuedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ExpiresAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    FailedAttempts = table.Column<int>(type: "integer", nullable: false),
                    AttemptLimit = table.Column<int>(type: "integer", nullable: false),
                    ConsumedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_start_challenges", x => x.TripId);
                    table.CheckConstraint("ck_trip_start_challenge", "\"TripVersion\" > 0 AND \"AttemptLimit\" BETWEEN 1 AND 10\nAND \"FailedAttempts\" BETWEEN 0 AND \"AttemptLimit\"\nAND octet_length(\"Nonce\") = 32 AND \"ExpiresAt\" > \"IssuedAt\"\nAND (\"ConsumedAt\" IS NULL OR \"ConsumedAt\" >= \"IssuedAt\" AND \"ConsumedAt\" < \"ExpiresAt\")");
                    table.ForeignKey(
                        name: "FK_start_challenges_trips_TripId",
                        column: x => x.TripId,
                        principalSchema: "trips",
                        principalTable: "trips",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "ck_trip_assignment_state",
                schema: "trips",
                table: "trips",
                sql: "(\"Status\" = 'Searching' AND \"CaptainId\" IS NULL AND \"OfferId\" IS NULL\n AND \"AssignedAt\" IS NULL AND \"ArrivedAt\" IS NULL AND \"StartedAt\" IS NULL)\nOR (\"Status\" IN ('Assigned','Arriving','Arrived','InProgress') AND \"CaptainId\" IS NOT NULL\n AND \"CaptainId\" <> \"RiderId\" AND \"OfferId\" IS NOT NULL AND \"AssignedAt\" IS NOT NULL\n AND ((\"Status\" IN ('Arrived','InProgress') AND \"ArrivedAt\" IS NOT NULL)\n   OR (\"Status\" IN ('Assigned','Arriving') AND \"ArrivedAt\" IS NULL))\n AND ((\"Status\" = 'InProgress' AND \"StartedAt\" IS NOT NULL)\n   OR (\"Status\" <> 'InProgress' AND \"StartedAt\" IS NULL)))");

            migrationBuilder.AddCheckConstraint(
                name: "ck_trip_time",
                schema: "trips",
                table: "trips",
                sql: "\"UpdatedAt\" >= \"BookedAt\" AND (\"AssignedAt\" IS NULL OR\n\"AssignedAt\" BETWEEN \"BookedAt\" AND \"UpdatedAt\")\nAND (\"ArrivedAt\" IS NULL OR (\"AssignedAt\" IS NOT NULL AND\n\"ArrivedAt\" BETWEEN \"AssignedAt\" AND \"UpdatedAt\"))\nAND (\"StartedAt\" IS NULL OR (\"ArrivedAt\" IS NOT NULL AND\n\"StartedAt\" BETWEEN \"ArrivedAt\" AND \"UpdatedAt\"))");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "start_challenges",
                schema: "trips");

            migrationBuilder.DropCheckConstraint(
                name: "ck_trip_assignment_state",
                schema: "trips",
                table: "trips");

            migrationBuilder.DropCheckConstraint(
                name: "ck_trip_time",
                schema: "trips",
                table: "trips");

            migrationBuilder.DropColumn(
                name: "StartedAt",
                schema: "trips",
                table: "trips");

            migrationBuilder.AddCheckConstraint(
                name: "ck_trip_assignment_state",
                schema: "trips",
                table: "trips",
                sql: "(\"Status\" = 'Searching' AND \"CaptainId\" IS NULL AND \"OfferId\" IS NULL\n AND \"AssignedAt\" IS NULL AND \"ArrivedAt\" IS NULL)\nOR (\"Status\" IN ('Assigned','Arriving','Arrived') AND \"CaptainId\" IS NOT NULL\n AND \"CaptainId\" <> \"RiderId\" AND \"OfferId\" IS NOT NULL AND \"AssignedAt\" IS NOT NULL\n AND ((\"Status\" = 'Arrived' AND \"ArrivedAt\" IS NOT NULL)\n   OR (\"Status\" <> 'Arrived' AND \"ArrivedAt\" IS NULL)))");

            migrationBuilder.AddCheckConstraint(
                name: "ck_trip_time",
                schema: "trips",
                table: "trips",
                sql: "\"UpdatedAt\" >= \"BookedAt\" AND (\"AssignedAt\" IS NULL OR\n\"AssignedAt\" BETWEEN \"BookedAt\" AND \"UpdatedAt\")\nAND (\"ArrivedAt\" IS NULL OR (\"AssignedAt\" IS NOT NULL AND\n\"ArrivedAt\" BETWEEN \"AssignedAt\" AND \"UpdatedAt\"))");
        }
    }
}
