using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nuqla.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CaptainExpenseStorage : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "captain_expenses",
                schema: "finance",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CaptainId = table.Column<Guid>(type: "uuid", nullable: false),
                    AmountMinor = table.Column<long>(type: "bigint", nullable: false),
                    Category = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    IncurredAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Notes = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_captain_expenses", x => x.Id);
                    table.CheckConstraint("ck_captain_expense_amount", "\"AmountMinor\" BETWEEN 1 AND 1000000000");
                    table.CheckConstraint("ck_captain_expense_category", "\"Category\" IN ('fuel','maintenance','cleaning','fine','other')");
                    table.ForeignKey(
                        name: "FK_captain_expenses_accounts_CaptainId",
                        column: x => x.CaptainId,
                        principalSchema: "identity",
                        principalTable: "accounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_captain_expenses_CaptainId_IncurredAt_Id",
                schema: "finance",
                table: "captain_expenses",
                columns: new[] { "CaptainId", "IncurredAt", "Id" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "captain_expenses",
                schema: "finance");
        }
    }
}
