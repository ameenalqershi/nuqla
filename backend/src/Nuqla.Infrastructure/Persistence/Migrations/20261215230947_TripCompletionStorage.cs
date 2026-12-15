using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nuqla.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class TripCompletionStorage : Migration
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

            migrationBuilder.AddColumn<long>(
                name: "ActualDistanceMeters",
                schema: "trips",
                table: "trips",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ActualDurationSeconds",
                schema: "trips",
                table: "trips",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "CompletedAt",
                schema: "trips",
                table: "trips",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "CompletionEvidenceId",
                schema: "trips",
                table: "trips",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "CompletionPolicyId",
                schema: "trips",
                table: "trips",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "FinalCommissionMinor",
                schema: "trips",
                table: "trips",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "FinalFareMinor",
                schema: "trips",
                table: "trips",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "FinalPeakApplies",
                schema: "trips",
                table: "trips",
                type: "boolean",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_trips_CompletionEvidenceId",
                schema: "trips",
                table: "trips",
                column: "CompletionEvidenceId",
                unique: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_trip_assignment_state",
                schema: "trips",
                table: "trips",
                sql: "(\"Status\" = 'Searching' AND \"CaptainId\" IS NULL AND \"OfferId\" IS NULL\n AND \"AssignedAt\" IS NULL AND \"ArrivedAt\" IS NULL AND \"StartedAt\" IS NULL)\nOR (\"Status\" IN ('Assigned','Arriving','Arrived','InProgress','Completed') AND \"CaptainId\" IS NOT NULL\n AND \"CaptainId\" <> \"RiderId\" AND \"OfferId\" IS NOT NULL AND \"AssignedAt\" IS NOT NULL\n AND ((\"Status\" IN ('Arrived','InProgress','Completed') AND \"ArrivedAt\" IS NOT NULL)\n   OR (\"Status\" IN ('Assigned','Arriving') AND \"ArrivedAt\" IS NULL))\n AND ((\"Status\" IN ('InProgress','Completed') AND \"StartedAt\" IS NOT NULL)\n   OR (\"Status\" NOT IN ('InProgress','Completed') AND \"StartedAt\" IS NULL)))");

            migrationBuilder.AddCheckConstraint(
                name: "ck_trip_completion",
                schema: "trips",
                table: "trips",
                sql: "(\"Status\" = 'Completed' AND \"CompletedAt\" IS NOT NULL\n AND \"CompletionEvidenceId\" IS NOT NULL AND \"CompletionPolicyId\" IS NOT NULL\n AND \"ActualDistanceMeters\" IS NOT NULL AND \"ActualDistanceMeters\" > 0\n AND \"ActualDurationSeconds\" IS NOT NULL AND \"ActualDurationSeconds\" > 0\n AND \"ActualDurationSeconds\" <= EXTRACT(EPOCH FROM (\"CompletedAt\" - \"StartedAt\"))\n AND \"FinalPeakApplies\" IS NOT NULL\n AND \"FinalFareMinor\" IS NOT NULL AND \"FinalFareMinor\" >= 0\n AND \"FinalCommissionMinor\" IS NOT NULL\n AND \"FinalCommissionMinor\" BETWEEN 0 AND \"FinalFareMinor\")\nOR (\"Status\" <> 'Completed' AND \"CompletedAt\" IS NULL\n AND \"CompletionEvidenceId\" IS NULL AND \"CompletionPolicyId\" IS NULL\n AND \"ActualDistanceMeters\" IS NULL AND \"ActualDurationSeconds\" IS NULL\n AND \"FinalPeakApplies\" IS NULL AND \"FinalFareMinor\" IS NULL AND \"FinalCommissionMinor\" IS NULL)");

            migrationBuilder.AddCheckConstraint(
                name: "ck_trip_time",
                schema: "trips",
                table: "trips",
                sql: "\"UpdatedAt\" >= \"BookedAt\" AND (\"AssignedAt\" IS NULL OR\n\"AssignedAt\" BETWEEN \"BookedAt\" AND \"UpdatedAt\")\nAND (\"ArrivedAt\" IS NULL OR (\"AssignedAt\" IS NOT NULL AND\n\"ArrivedAt\" BETWEEN \"AssignedAt\" AND \"UpdatedAt\"))\nAND (\"StartedAt\" IS NULL OR (\"ArrivedAt\" IS NOT NULL AND\n\"StartedAt\" BETWEEN \"ArrivedAt\" AND \"UpdatedAt\"))\nAND (\"CompletedAt\" IS NULL OR (\"StartedAt\" IS NOT NULL AND\n\"CompletedAt\" BETWEEN \"StartedAt\" AND \"UpdatedAt\"))");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_trips_CompletionEvidenceId",
                schema: "trips",
                table: "trips");

            migrationBuilder.DropCheckConstraint(
                name: "ck_trip_assignment_state",
                schema: "trips",
                table: "trips");

            migrationBuilder.DropCheckConstraint(
                name: "ck_trip_completion",
                schema: "trips",
                table: "trips");

            migrationBuilder.DropCheckConstraint(
                name: "ck_trip_time",
                schema: "trips",
                table: "trips");

            migrationBuilder.DropColumn(
                name: "ActualDistanceMeters",
                schema: "trips",
                table: "trips");

            migrationBuilder.DropColumn(
                name: "ActualDurationSeconds",
                schema: "trips",
                table: "trips");

            migrationBuilder.DropColumn(
                name: "CompletedAt",
                schema: "trips",
                table: "trips");

            migrationBuilder.DropColumn(
                name: "CompletionEvidenceId",
                schema: "trips",
                table: "trips");

            migrationBuilder.DropColumn(
                name: "CompletionPolicyId",
                schema: "trips",
                table: "trips");

            migrationBuilder.DropColumn(
                name: "FinalCommissionMinor",
                schema: "trips",
                table: "trips");

            migrationBuilder.DropColumn(
                name: "FinalFareMinor",
                schema: "trips",
                table: "trips");

            migrationBuilder.DropColumn(
                name: "FinalPeakApplies",
                schema: "trips",
                table: "trips");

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
    }
}
