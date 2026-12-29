using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace StockMind.Migrations
{
    /// <inheritdoc />
    public partial class AddDailySandboxPayouts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_SellerPayouts_StatementId_Environment",
                schema: "dbo",
                table: "SellerPayouts");

            migrationBuilder.AddColumn<decimal>(
                name: "CommissionSnapshot",
                schema: "dbo",
                table: "SellerPayouts",
                type: "decimal(12,2)",
                precision: 12,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "SalesSnapshot",
                schema: "dbo",
                table: "SellerPayouts",
                type: "decimal(12,2)",
                precision: 12,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "TestDay",
                schema: "dbo",
                table: "SellerPayouts",
                type: "date",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_SellerPayouts_StatementId_Environment",
                schema: "dbo",
                table: "SellerPayouts",
                columns: new[] { "StatementId", "Environment" },
                unique: true,
                filter: "[TestDay] IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_SellerPayouts_StatementId_Environment_TestDay",
                schema: "dbo",
                table: "SellerPayouts",
                columns: new[] { "StatementId", "Environment", "TestDay" },
                unique: true,
                filter: "[TestDay] IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_SellerPayouts_StatementId_Environment",
                schema: "dbo",
                table: "SellerPayouts");

            migrationBuilder.DropIndex(
                name: "IX_SellerPayouts_StatementId_Environment_TestDay",
                schema: "dbo",
                table: "SellerPayouts");

            migrationBuilder.DropColumn(
                name: "CommissionSnapshot",
                schema: "dbo",
                table: "SellerPayouts");

            migrationBuilder.DropColumn(
                name: "SalesSnapshot",
                schema: "dbo",
                table: "SellerPayouts");

            migrationBuilder.DropColumn(
                name: "TestDay",
                schema: "dbo",
                table: "SellerPayouts");

            migrationBuilder.CreateIndex(
                name: "IX_SellerPayouts_StatementId_Environment",
                schema: "dbo",
                table: "SellerPayouts",
                columns: new[] { "StatementId", "Environment" },
                unique: true);
        }
    }
}
