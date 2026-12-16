using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nuqla.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CaptainProjectionStampStorage : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "captain_projection_stamps",
                schema: "fleet",
                columns: table => new
                {
                    CaptainId = table.Column<Guid>(type: "uuid", nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false),
                    Fingerprint = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_captain_projection_stamps", x => x.CaptainId);
                    table.CheckConstraint("ck_captain_projection_stamp", " \"Version\">0 AND \"Fingerprint\" ~ '^[0-9a-f]{64}$' ");
                    table.ForeignKey(
                        name: "FK_captain_projection_stamps_accounts_CaptainId",
                        column: x => x.CaptainId,
                        principalSchema: "identity",
                        principalTable: "accounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });
            migrationBuilder.Sql("""
                CREATE FUNCTION fleet.guard_captain_projection_stamp() RETURNS trigger LANGUAGE plpgsql AS $fn$
                BEGIN
                    IF TG_OP<>'UPDATE' THEN
                        RAISE EXCEPTION 'Captain projection versions cannot be removed' USING ERRCODE='23514';
                    END IF;
                    IF NEW."CaptainId"<>OLD."CaptainId" OR NEW."Version"<>OLD."Version"+1
                        OR NEW."Fingerprint"=OLD."Fingerprint"
                    THEN RAISE EXCEPTION 'Captain projection revision must advance exactly once' USING ERRCODE='23514';
                    END IF;
                    RETURN NEW;
                END;
                $fn$;
                CREATE TRIGGER guard_captain_projection_stamp BEFORE UPDATE OR DELETE ON fleet.captain_projection_stamps
                    FOR EACH ROW EXECUTE FUNCTION fleet.guard_captain_projection_stamp();
                CREATE TRIGGER prevent_captain_projection_truncate BEFORE TRUNCATE ON fleet.captain_projection_stamps
                    FOR EACH STATEMENT EXECUTE FUNCTION fleet.guard_captain_projection_stamp();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $fn$ BEGIN
                    IF EXISTS(SELECT 1 FROM fleet.captain_projection_stamps) THEN
                        RAISE EXCEPTION 'Cannot downgrade observed captain projection versions' USING ERRCODE='23514';
                    END IF;
                END $fn$;
                """);
            migrationBuilder.DropTable(
                name: "captain_projection_stamps",
                schema: "fleet");
            migrationBuilder.Sql("DROP FUNCTION fleet.guard_captain_projection_stamp();");
        }
    }
}
