using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace StockMind.Migrations
{
    /// <inheritdoc />
    public partial class AddSellerCommissionPayPalPayment : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "CommissionPaymentBatches",
                schema: "dbo",
                columns: table => new
                {
                    CommissionPaymentBatchID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SellerID = table.Column<long>(type: "bigint", nullable: false),
                    JodAmount = table.Column<decimal>(type: "decimal(12,2)", nullable: false),
                    PayPalAmount = table.Column<decimal>(type: "decimal(12,2)", nullable: false),
                    PayPalCurrency = table.Column<string>(type: "char(3)", unicode: false, nullable: false),
                    PaymentStatus = table.Column<string>(type: "nvarchar(24)", maxLength: 24, nullable: false),
                    PayPalOrderId = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: true),
                    PayPalCaptureId = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CapturedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CommissionPaymentBatches", x => x.CommissionPaymentBatchID);
                    table.ForeignKey(
                        name: "FK_CommissionPaymentBatches_SellerProfiles_SellerID",
                        column: x => x.SellerID,
                        principalTable: "SellerProfiles",
                        principalColumn: "SellerID");
                });

            migrationBuilder.CreateIndex(
                name: "IX_CommissionPaymentBatches_PayPalCaptureId",
                schema: "dbo",
                table: "CommissionPaymentBatches",
                column: "PayPalCaptureId",
                unique: true,
                filter: "[PayPalCaptureId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_CommissionPaymentBatches_PayPalOrderId",
                schema: "dbo",
                table: "CommissionPaymentBatches",
                column: "PayPalOrderId",
                unique: true,
                filter: "[PayPalOrderId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_CommissionPaymentBatches_SellerID_PaymentStatus_CreatedAtUtc",
                schema: "dbo",
                table: "CommissionPaymentBatches",
                columns: new[] { "SellerID", "PaymentStatus", "CreatedAtUtc" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CommissionPaymentBatches",
                schema: "dbo");
        }
    }
}
