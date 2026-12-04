using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace StockMind.Migrations
{
    /// <inheritdoc />
    public partial class AddSellerRecommendationActions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "FulfillmentLocationId",
                table: "Listings",
                type: "bigint",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "SellerBundleDrafts",
                columns: table => new
                {
                    BundleDraftId = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    SellerId = table.Column<long>(type: "bigint", nullable: false),
                    ProductId = table.Column<long>(type: "bigint", nullable: false),
                    ComplementProductId = table.Column<long>(type: "bigint", nullable: false),
                    LocationId = table.Column<long>(type: "bigint", nullable: false),
                    Quantity = table.Column<int>(type: "int", nullable: false),
                    ProductUnitsPerBundle = table.Column<int>(type: "int", nullable: false),
                    ComplementUnitsPerBundle = table.Column<int>(type: "int", nullable: false),
                    BundlePrice = table.Column<decimal>(type: "decimal(12,2)", nullable: false),
                    ConfirmedReason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    Status = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false, defaultValue: "draft"),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false, defaultValueSql: "(sysutcdatetime())")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SellerBundleDrafts", x => x.BundleDraftId);
                    table.ForeignKey(
                        name: "FK_SellerBundleDrafts_Products_ComplementProductId",
                        column: x => x.ComplementProductId,
                        principalTable: "Products",
                        principalColumn: "ProductID");
                    table.ForeignKey(
                        name: "FK_SellerBundleDrafts_Products_ProductId",
                        column: x => x.ProductId,
                        principalTable: "Products",
                        principalColumn: "ProductID");
                    table.ForeignKey(
                        name: "FK_SellerBundleDrafts_SellerLocations_LocationId",
                        column: x => x.LocationId,
                        principalTable: "SellerLocations",
                        principalColumn: "LocationId");
                    table.ForeignKey(
                        name: "FK_SellerBundleDrafts_SellerProfiles_SellerId",
                        column: x => x.SellerId,
                        principalTable: "SellerProfiles",
                        principalColumn: "SellerID",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "SellerProductComplements",
                columns: table => new
                {
                    ComplementId = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    SellerId = table.Column<long>(type: "bigint", nullable: false),
                    ProductId = table.Column<long>(type: "bigint", nullable: false),
                    ComplementProductId = table.Column<long>(type: "bigint", nullable: false),
                    ProductUnitsPerBundle = table.Column<int>(type: "int", nullable: false),
                    ComplementUnitsPerBundle = table.Column<int>(type: "int", nullable: false),
                    ConfirmedReason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false, defaultValueSql: "(sysutcdatetime())")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SellerProductComplements", x => x.ComplementId);
                    table.ForeignKey(
                        name: "FK_SellerProductComplements_Products_ComplementProductId",
                        column: x => x.ComplementProductId,
                        principalTable: "Products",
                        principalColumn: "ProductID");
                    table.ForeignKey(
                        name: "FK_SellerProductComplements_Products_ProductId",
                        column: x => x.ProductId,
                        principalTable: "Products",
                        principalColumn: "ProductID");
                    table.ForeignKey(
                        name: "FK_SellerProductComplements_SellerProfiles_SellerId",
                        column: x => x.SellerId,
                        principalTable: "SellerProfiles",
                        principalColumn: "SellerID",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Listings_FulfillmentLocationId",
                table: "Listings",
                column: "FulfillmentLocationId");

            migrationBuilder.CreateIndex(
                name: "IX_SellerBundleDrafts_ComplementProductId",
                table: "SellerBundleDrafts",
                column: "ComplementProductId");

            migrationBuilder.CreateIndex(
                name: "IX_SellerBundleDrafts_LocationId",
                table: "SellerBundleDrafts",
                column: "LocationId");

            migrationBuilder.CreateIndex(
                name: "IX_SellerBundleDrafts_ProductId",
                table: "SellerBundleDrafts",
                column: "ProductId");

            migrationBuilder.CreateIndex(
                name: "IX_SellerBundleDrafts_SellerId",
                table: "SellerBundleDrafts",
                column: "SellerId");

            migrationBuilder.CreateIndex(
                name: "IX_SellerProductComplements_ComplementProductId",
                table: "SellerProductComplements",
                column: "ComplementProductId");

            migrationBuilder.CreateIndex(
                name: "IX_SellerProductComplements_ProductId",
                table: "SellerProductComplements",
                column: "ProductId");

            migrationBuilder.CreateIndex(
                name: "IX_SellerProductComplements_SellerId_ProductId_ComplementProductId",
                table: "SellerProductComplements",
                columns: new[] { "SellerId", "ProductId", "ComplementProductId" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_Listings_SellerLocations_FulfillmentLocationId",
                table: "Listings",
                column: "FulfillmentLocationId",
                principalTable: "SellerLocations",
                principalColumn: "LocationId",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Listings_SellerLocations_FulfillmentLocationId",
                table: "Listings");

            migrationBuilder.DropTable(
                name: "SellerBundleDrafts");

            migrationBuilder.DropTable(
                name: "SellerProductComplements");

            migrationBuilder.DropIndex(
                name: "IX_Listings_FulfillmentLocationId",
                table: "Listings");

            migrationBuilder.DropColumn(
                name: "FulfillmentLocationId",
                table: "Listings");
        }
    }
}
