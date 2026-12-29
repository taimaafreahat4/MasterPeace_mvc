using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace StockMind.Migrations
{
    /// <inheritdoc />
    public partial class AddSellerPayouts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "SellerPayouts",
                schema: "dbo",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StatementId = table.Column<long>(type: "bigint", nullable: false),
                    SellerId = table.Column<long>(type: "bigint", nullable: false),
                    RecipientEmail = table.Column<string>(type: "nvarchar(255)", maxLength: 255, nullable: false),
                    JodAmount = table.Column<decimal>(type: "decimal(12,2)", precision: 12, scale: 2, nullable: false),
                    Amount = table.Column<decimal>(type: "decimal(12,2)", precision: 12, scale: 2, nullable: false),
                    Currency = table.Column<string>(type: "nvarchar(3)", maxLength: 3, nullable: false),
                    Environment = table.Column<string>(type: "nvarchar(12)", maxLength: 12, nullable: false),
                    Status = table.Column<string>(type: "nvarchar(24)", maxLength: 24, nullable: false),
                    BatchId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    ItemId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    PreparedBy = table.Column<long>(type: "bigint", nullable: false),
                    SentBy = table.Column<long>(type: "bigint", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    SentAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CheckedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    PaidAt = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SellerPayouts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SellerPayouts_MonthlyFinancialStatements_StatementId",
                        column: x => x.StatementId,
                        principalSchema: "dbo",
                        principalTable: "MonthlyFinancialStatements",
                        principalColumn: "StatementID");
                    table.ForeignKey(
                        name: "FK_SellerPayouts_SellerProfiles_SellerId",
                        column: x => x.SellerId,
                        principalTable: "SellerProfiles",
                        principalColumn: "SellerID");
                });

            migrationBuilder.CreateIndex(
                name: "IX_SellerPayouts_BatchId",
                schema: "dbo",
                table: "SellerPayouts",
                column: "BatchId",
                unique: true,
                filter: "[BatchId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_SellerPayouts_SellerId",
                schema: "dbo",
                table: "SellerPayouts",
                column: "SellerId");

            migrationBuilder.CreateIndex(
                name: "IX_SellerPayouts_StatementId_Environment",
                schema: "dbo",
                table: "SellerPayouts",
                columns: new[] { "StatementId", "Environment" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "SellerPayouts",
                schema: "dbo");
        }
    }
}
