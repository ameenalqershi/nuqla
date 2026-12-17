using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nuqla.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class DispatchRuleStorage : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "rules",
                schema: "dispatch",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    RadiusMeters = table.Column<int>(type: "integer", nullable: false),
                    OfferTimeoutSeconds = table.Column<int>(type: "integer", nullable: false),
                    MaxAttempts = table.Column<int>(type: "integer", nullable: false),
                    EtaWeight = table.Column<int>(type: "integer", nullable: false),
                    DistanceWeight = table.Column<int>(type: "integer", nullable: false),
                    RatingWeight = table.Column<int>(type: "integer", nullable: false),
                    FairnessWeight = table.Column<int>(type: "integer", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_rules", x => x.Id);
                    table.CheckConstraint("ck_rules_limits", "\"RadiusMeters\" BETWEEN 500 AND 50000 AND \"OfferTimeoutSeconds\" BETWEEN 10 AND 120 AND \"MaxAttempts\" BETWEEN 2 AND 20");
                    table.CheckConstraint("ck_rules_single", "\"Id\" = '6f0c8c0e-5d0b-4b57-9a43-1f5d2f6f7a10' AND \"Version\" > 1");
                    table.CheckConstraint("ck_rules_weights", "\"EtaWeight\" >= 0 AND \"DistanceWeight\" >= 0 AND \"RatingWeight\" >= 0 AND \"FairnessWeight\" >= 0 AND\n\"EtaWeight\" + \"DistanceWeight\" + \"RatingWeight\" + \"FairnessWeight\" = 10000");
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "rules",
                schema: "dispatch");
        }
    }
}
