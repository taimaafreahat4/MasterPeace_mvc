using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace StockMind.Migrations
{
    /// <inheritdoc />
    public partial class AddSellerPayoutReceipts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "ReceiptEmailSentAt",
                schema: "dbo",
                table: "SellerPayouts",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ReceiptEmailState",
                schema: "dbo",
                table: "SellerPayouts",
                type: "nvarchar(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "");

            migrationBuilder.Sql("UPDATE dbo.SellerPayouts SET ReceiptEmailState = N'Pending' WHERE ReceiptEmailState = N'';");

            migrationBuilder.AddColumn<DateTime>(
                name: "ReceiptNotifiedAt",
                schema: "dbo",
                table: "SellerPayouts",
                type: "datetime2",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ReceiptEmailSentAt",
                schema: "dbo",
                table: "SellerPayouts");

            migrationBuilder.DropColumn(
                name: "ReceiptEmailState",
                schema: "dbo",
                table: "SellerPayouts");

            migrationBuilder.DropColumn(
                name: "ReceiptNotifiedAt",
                schema: "dbo",
                table: "SellerPayouts");
        }
    }
}
