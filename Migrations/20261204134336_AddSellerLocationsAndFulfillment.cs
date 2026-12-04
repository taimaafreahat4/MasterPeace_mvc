using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace StockMind.Migrations
{
    /// <inheritdoc />
    public partial class AddSellerLocationsAndFulfillment : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "FulfilledLocationID",
                table: "OrderItems",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "LocationID",
                table: "InventoryMovements",
                type: "bigint",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "SellerLocations",
                columns: table => new
                {
                    LocationId = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    SellerId = table.Column<long>(type: "bigint", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    City = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    Country = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    Address = table.Column<string>(type: "nvarchar(250)", maxLength: 250, nullable: true),
                    IsPrimary = table.Column<bool>(type: "bit", nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false, defaultValueSql: "(sysutcdatetime())")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SellerLocations", x => x.LocationId);
                    table.ForeignKey(
                        name: "FK_SellerLocations_SellerProfiles_SellerId",
                        column: x => x.SellerId,
                        principalTable: "SellerProfiles",
                        principalColumn: "SellerID",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ProductLocationInventories",
                columns: table => new
                {
                    ProductLocationInventoryId = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ProductId = table.Column<long>(type: "bigint", nullable: false),
                    LocationId = table.Column<long>(type: "bigint", nullable: false),
                    AvailableQuantity = table.Column<int>(type: "int", nullable: false),
                    ReservedQuantity = table.Column<int>(type: "int", nullable: false),
                    IncomingQuantity = table.Column<int>(type: "int", nullable: false),
                    LastUpdated = table.Column<DateTime>(type: "datetime2", nullable: false, defaultValueSql: "(sysutcdatetime())"),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProductLocationInventories", x => x.ProductLocationInventoryId);
                    table.CheckConstraint("CK_ProductLocationInventories_NonNegative", "[AvailableQuantity] >= 0 AND [ReservedQuantity] >= 0 AND [IncomingQuantity] >= 0");
                    table.ForeignKey(
                        name: "FK_ProductLocationInventories_Products_ProductId",
                        column: x => x.ProductId,
                        principalTable: "Products",
                        principalColumn: "ProductID",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ProductLocationInventories_SellerLocations_LocationId",
                        column: x => x.LocationId,
                        principalTable: "SellerLocations",
                        principalColumn: "LocationId",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_OrderItems_FulfilledLocationID",
                table: "OrderItems",
                column: "FulfilledLocationID");

            migrationBuilder.CreateIndex(
                name: "IX_InventoryMovements_LocationID",
                table: "InventoryMovements",
                column: "LocationID");

            migrationBuilder.CreateIndex(
                name: "IX_ProductLocationInventories_LocationId",
                table: "ProductLocationInventories",
                column: "LocationId");

            migrationBuilder.CreateIndex(
                name: "IX_ProductLocationInventories_ProductId_LocationId",
                table: "ProductLocationInventories",
                columns: new[] { "ProductId", "LocationId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SellerLocations_SellerId",
                table: "SellerLocations",
                column: "SellerId",
                unique: true,
                filter: "[IsPrimary] = 1");

            migrationBuilder.AddForeignKey(
                name: "FK_InventoryMovements_SellerLocations_LocationID",
                table: "InventoryMovements",
                column: "LocationID",
                principalTable: "SellerLocations",
                principalColumn: "LocationId",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_OrderItems_SellerLocations_FulfilledLocationID",
                table: "OrderItems",
                column: "FulfilledLocationID",
                principalTable: "SellerLocations",
                principalColumn: "LocationId",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.Sql("""
                INSERT INTO dbo.SellerLocations (SellerId, Name, City, Country, Address, IsPrimary, IsActive, CreatedAt)
                SELECT s.SellerID,
                       COALESCE(NULLIF(LTRIM(RTRIM(s.City)), N''), CONCAT(s.StoreName, N' main location')),
                       NULLIF(LTRIM(RTRIM(s.City)), N''), NULLIF(LTRIM(RTRIM(s.Country)), N''),
                       NULLIF(LTRIM(RTRIM(s.LocationDetails)), N''), 1, 1, SYSUTCDATETIME()
                FROM dbo.SellerProfiles AS s
                WHERE NOT EXISTS (SELECT 1 FROM dbo.SellerLocations AS l WHERE l.SellerId = s.SellerID);

                INSERT INTO dbo.ProductLocationInventories
                    (ProductId, LocationId, AvailableQuantity, ReservedQuantity, IncomingQuantity, LastUpdated)
                SELECT i.ProductID, l.LocationId, CASE WHEN i.AvailableQuantity < 0 THEN 0 ELSE i.AvailableQuantity END,
                       CASE WHEN i.ReservedQuantity < 0 THEN 0 ELSE i.ReservedQuantity END,
                       0, SYSUTCDATETIME()
                FROM dbo.Inventory AS i
                INNER JOIN dbo.Products AS p ON p.ProductID = i.ProductID
                INNER JOIN dbo.SellerLocations AS l ON l.SellerId = p.SellerID AND l.IsPrimary = 1
                WHERE NOT EXISTS (SELECT 1 FROM dbo.ProductLocationInventories AS pi WHERE pi.ProductId = i.ProductID);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_InventoryMovements_SellerLocations_LocationID",
                table: "InventoryMovements");

            migrationBuilder.DropForeignKey(
                name: "FK_OrderItems_SellerLocations_FulfilledLocationID",
                table: "OrderItems");

            migrationBuilder.DropTable(
                name: "ProductLocationInventories");

            migrationBuilder.DropTable(
                name: "SellerLocations");

            migrationBuilder.DropIndex(
                name: "IX_OrderItems_FulfilledLocationID",
                table: "OrderItems");

            migrationBuilder.DropIndex(
                name: "IX_InventoryMovements_LocationID",
                table: "InventoryMovements");

            migrationBuilder.DropColumn(
                name: "FulfilledLocationID",
                table: "OrderItems");

            migrationBuilder.DropColumn(
                name: "LocationID",
                table: "InventoryMovements");

        }
    }
}
