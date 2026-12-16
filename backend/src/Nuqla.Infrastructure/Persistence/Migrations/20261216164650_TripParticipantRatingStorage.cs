using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nuqla.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class TripParticipantRatingStorage : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "participant_ratings",
                schema: "trips",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TripId = table.Column<Guid>(type: "uuid", nullable: false),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    RecipientId = table.Column<Guid>(type: "uuid", nullable: false),
                    ActorRole = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Score = table.Column<int>(type: "integer", nullable: false),
                    Comment = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    KeyHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_participant_ratings", x => x.Id);
                    table.CheckConstraint("ck_participant_rating_shape", "\"ActorRole\" IN ('rider','captain') AND \"ActorId\"<>\"RecipientId\"\nAND \"Score\" BETWEEN 1 AND 5 AND \"KeyHash\" ~ '^[0-9a-f]{64}$'\nAND (\"Comment\" IS NULL OR length(btrim(\"Comment\"))>0)");
                    table.ForeignKey(
                        name: "FK_participant_ratings_accounts_ActorId",
                        column: x => x.ActorId,
                        principalSchema: "identity",
                        principalTable: "accounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_participant_ratings_accounts_RecipientId",
                        column: x => x.RecipientId,
                        principalSchema: "identity",
                        principalTable: "accounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_participant_ratings_trips_TripId",
                        column: x => x.TripId,
                        principalSchema: "trips",
                        principalTable: "trips",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_participant_ratings_ActorId_KeyHash",
                schema: "trips",
                table: "participant_ratings",
                columns: new[] { "ActorId", "KeyHash" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_participant_ratings_RecipientId_CreatedAt_Id",
                schema: "trips",
                table: "participant_ratings",
                columns: new[] { "RecipientId", "CreatedAt", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_participant_ratings_TripId_ActorId",
                schema: "trips",
                table: "participant_ratings",
                columns: new[] { "TripId", "ActorId" },
                unique: true);
            migrationBuilder.Sql("""
                CREATE FUNCTION trips.verify_participant_rating() RETURNS trigger LANGUAGE plpgsql AS $fn$
                BEGIN
                    IF NOT EXISTS(SELECT 1 FROM trips.trips t
                        WHERE t."Id"=NEW."TripId" AND t."Status"='Completed'
                        AND t."PaymentMethodId"='8434293b-ae71-4edc-b9fa-1b9348ae078e'::uuid
                        AND t."CompletedAt"<=NEW."CreatedAt"
                        AND ((NEW."ActorRole"='rider' AND t."RiderId"=NEW."ActorId" AND t."CaptainId"=NEW."RecipientId")
                          OR (NEW."ActorRole"='captain' AND t."CaptainId"=NEW."ActorId" AND t."RiderId"=NEW."RecipientId")))
                    THEN RAISE EXCEPTION 'Rating requires completed trip participant evidence' USING ERRCODE='23514';
                    END IF;
                    RETURN NULL;
                END;
                $fn$;
                CREATE CONSTRAINT TRIGGER verify_participant_rating AFTER INSERT ON trips.participant_ratings
                    DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION trips.verify_participant_rating();
                CREATE FUNCTION trips.protect_participant_rating() RETURNS trigger LANGUAGE plpgsql AS $fn$
                BEGIN RAISE EXCEPTION 'Participant rating is immutable' USING ERRCODE='23514'; END;
                $fn$;
                CREATE TRIGGER protect_participant_rating BEFORE UPDATE OR DELETE OR TRUNCATE ON trips.participant_ratings
                    FOR EACH STATEMENT EXECUTE FUNCTION trips.protect_participant_rating();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $fn$ BEGIN
                    IF EXISTS(SELECT 1 FROM trips.participant_ratings) THEN
                        RAISE EXCEPTION 'Cannot discard recorded participant ratings' USING ERRCODE='23514';
                    END IF;
                END $fn$;
                """);
            migrationBuilder.DropTable(
                name: "participant_ratings",
                schema: "trips");
            migrationBuilder.Sql("""
                DROP FUNCTION trips.verify_participant_rating();
                DROP FUNCTION trips.protect_participant_rating();
                """);
        }
    }
}
