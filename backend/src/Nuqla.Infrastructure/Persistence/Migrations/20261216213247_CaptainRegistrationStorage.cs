using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nuqla.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CaptainRegistrationStorage : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "registrations",
                schema: "captain_onboarding",
                columns: table => new
                {
                    CaptainId = table.Column<Guid>(type: "uuid", nullable: false),
                    CityId = table.Column<Guid>(type: "uuid", nullable: false),
                    RegisteredAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ProtectedNationalNumber = table.Column<string>(type: "character varying(1024)", maxLength: 1024, nullable: true),
                    NationalNumberFingerprint = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    IdentitySubmittedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_registrations", x => x.CaptainId);
                    table.CheckConstraint("ck_registration_identity", "(\"ProtectedNationalNumber\" IS NULL) = (\"NationalNumberFingerprint\" IS NULL)\nAND (\"ProtectedNationalNumber\" IS NULL) = (\"IdentitySubmittedAt\" IS NULL)");
                    table.ForeignKey(
                        name: "FK_registrations_accounts_CaptainId",
                        column: x => x.CaptainId,
                        principalSchema: "identity",
                        principalTable: "accounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "vehicle_decisions",
                schema: "captain_onboarding",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    VehicleId = table.Column<Guid>(type: "uuid", nullable: false),
                    CaptainId = table.Column<Guid>(type: "uuid", nullable: false),
                    ReviewerId = table.Column<Guid>(type: "uuid", nullable: false),
                    VehicleVersion = table.Column<long>(type: "bigint", nullable: false),
                    DetailsVersion = table.Column<long>(type: "bigint", nullable: false),
                    CategoryVersion = table.Column<long>(type: "bigint", nullable: false),
                    Approved = table.Column<bool>(type: "boolean", nullable: false),
                    Reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    DecidedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_vehicle_decisions", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_registrations_CityId",
                schema: "captain_onboarding",
                table: "registrations",
                column: "CityId");

            migrationBuilder.CreateIndex(
                name: "IX_registrations_NationalNumberFingerprint",
                schema: "captain_onboarding",
                table: "registrations",
                column: "NationalNumberFingerprint",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_vehicle_decisions_VehicleId_VehicleVersion",
                schema: "captain_onboarding",
                table: "vehicle_decisions",
                columns: new[] { "VehicleId", "VehicleVersion" },
                unique: true);
            migrationBuilder.Sql("""
                CREATE FUNCTION captain_onboarding.protect_vehicle_decision() RETURNS trigger LANGUAGE plpgsql AS $fn$
                BEGIN RAISE EXCEPTION 'Vehicle decision history is immutable' USING ERRCODE='23514'; END;
                $fn$;
                CREATE TRIGGER protect_vehicle_decision BEFORE UPDATE OR DELETE OR TRUNCATE ON captain_onboarding.vehicle_decisions
                    FOR EACH STATEMENT EXECUTE FUNCTION captain_onboarding.protect_vehicle_decision();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $fn$ BEGIN
                    IF EXISTS(SELECT 1 FROM captain_onboarding.registrations) OR
                        EXISTS(SELECT 1 FROM captain_onboarding.vehicle_decisions)
                    THEN RAISE EXCEPTION 'Cannot discard captain registrations or vehicle decisions' USING ERRCODE='23514'; END IF;
                END $fn$;
                DROP TRIGGER protect_vehicle_decision ON captain_onboarding.vehicle_decisions;
                DROP FUNCTION captain_onboarding.protect_vehicle_decision();
                """);
            migrationBuilder.DropTable(
                name: "registrations",
                schema: "captain_onboarding");

            migrationBuilder.DropTable(
                name: "vehicle_decisions",
                schema: "captain_onboarding");
        }
    }
}
