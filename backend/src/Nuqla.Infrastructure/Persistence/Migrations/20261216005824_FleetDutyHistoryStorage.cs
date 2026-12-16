using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nuqla.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class FleetDutyHistoryStorage : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "duty_observations",
                schema: "fleet",
                columns: table => new
                {
                    CaptainId = table.Column<Guid>(type: "uuid", nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false),
                    State = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    ObservedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    LastHeartbeat = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Baseline = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_duty_observations", x => new { x.CaptainId, x.Version });
                    table.CheckConstraint("ck_duty_observation_shape", "\"Version\" > 0 AND \"State\" IN ('Offline','Online','Busy','Break')\nAND ((\"State\" = 'Offline') = (\"LastHeartbeat\" IS NULL))");
                    table.ForeignKey(
                        name: "FK_duty_observations_captain_duty_CaptainId",
                        column: x => x.CaptainId,
                        principalSchema: "fleet",
                        principalTable: "captain_duty",
                        principalColumn: "CaptainId",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_duty_observations_CaptainId_ObservedAt_Version",
                schema: "fleet",
                table: "duty_observations",
                columns: new[] { "CaptainId", "ObservedAt", "Version" });

            // Baseline starts at migration time, never at a guessed shift start.
            // No other transaction can change duty state between capture and trigger installation.
            migrationBuilder.Sql("""
                LOCK TABLE fleet.captain_duty IN SHARE ROW EXCLUSIVE MODE;
                INSERT INTO fleet.duty_observations
                    ("CaptainId","Version","State","ObservedAt","LastHeartbeat","Baseline")
                SELECT "CaptainId","Version","State",statement_timestamp(),"LastHeartbeat",true
                FROM fleet.captain_duty;

                CREATE FUNCTION fleet.capture_duty_observation() RETURNS trigger LANGUAGE plpgsql AS $fn$
                BEGIN
                    IF TG_OP = 'UPDATE' THEN
                        IF NEW."State" IS NOT DISTINCT FROM OLD."State" AND
                           NEW."LastHeartbeat" IS NOT DISTINCT FROM OLD."LastHeartbeat" THEN
                            RETURN NEW;
                        END IF;
                        IF NEW."Version" <= OLD."Version" THEN
                            RAISE EXCEPTION 'Duty observation requires a newer version' USING ERRCODE = '23514';
                        END IF;
                    END IF;
                    INSERT INTO fleet.duty_observations
                        ("CaptainId","Version","State","ObservedAt","LastHeartbeat","Baseline")
                    VALUES (NEW."CaptainId",NEW."Version",NEW."State",
                        GREATEST(clock_timestamp(),(SELECT MAX("ObservedAt") FROM fleet.duty_observations
                            WHERE "CaptainId"=NEW."CaptainId")),NEW."LastHeartbeat",false);
                    RETURN NEW;
                END;
                $fn$;
                CREATE TRIGGER capture_duty_observation
                    AFTER INSERT OR UPDATE ON fleet.captain_duty
                    FOR EACH ROW EXECUTE FUNCTION fleet.capture_duty_observation();

                CREATE FUNCTION fleet.protect_duty_observation() RETURNS trigger LANGUAGE plpgsql AS $fn$
                BEGIN
                    IF TG_OP = 'INSERT' AND pg_trigger_depth() > 1 THEN RETURN NEW; END IF;
                    RAISE EXCEPTION 'Duty observation history is immutable and trigger-owned' USING ERRCODE = '23514';
                END;
                $fn$;
                CREATE TRIGGER protect_duty_observation_insert
                    BEFORE INSERT ON fleet.duty_observations
                    FOR EACH ROW EXECUTE FUNCTION fleet.protect_duty_observation();
                CREATE TRIGGER protect_duty_observation_change
                    BEFORE UPDATE OR DELETE OR TRUNCATE ON fleet.duty_observations
                    FOR EACH STATEMENT EXECUTE FUNCTION fleet.protect_duty_observation();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $fn$ BEGIN
                    IF EXISTS (SELECT 1 FROM fleet.duty_observations WHERE NOT "Baseline") THEN
                        RAISE EXCEPTION 'Cannot downgrade recorded duty history' USING ERRCODE = '23514';
                    END IF;
                END $fn$;
                """);
            migrationBuilder.Sql("DROP TRIGGER capture_duty_observation ON fleet.captain_duty; DROP FUNCTION fleet.capture_duty_observation();");
            migrationBuilder.DropTable(
                name: "duty_observations",
                schema: "fleet");
            migrationBuilder.Sql("DROP FUNCTION fleet.protect_duty_observation();");
        }
    }
}
