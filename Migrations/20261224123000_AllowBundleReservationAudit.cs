using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using StockMind.Data;

namespace StockMind.Migrations;

[DbContext(typeof(StockMindDb))]
[Migration("20261224123000_AllowBundleReservationAudit")]
public sealed class AllowBundleReservationAudit : Migration
{
    public const string PrepareSql = """
        IF OBJECT_ID(N'dbo.InventoryMovements', N'U') IS NOT NULL
        BEGIN
            IF EXISTS (SELECT 1 FROM sys.check_constraints WHERE parent_object_id = OBJECT_ID(N'dbo.InventoryMovements')
                AND name = N'CK__Inventory__Quant__339FAB6E')
                ALTER TABLE dbo.InventoryMovements DROP CONSTRAINT CK__Inventory__Quant__339FAB6E;
            IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE parent_object_id = OBJECT_ID(N'dbo.InventoryMovements')
                AND name = N'CK_InventoryMovements_PhysicalOrReservation')
                ALTER TABLE dbo.InventoryMovements WITH CHECK ADD CONSTRAINT CK_InventoryMovements_PhysicalOrReservation
                CHECK (QuantityChange <> 0 OR MovementType IN (N'bundle_reservation', N'bundle_release'));
        END
        """;

    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql(PrepareSql);

    protected override void Down(MigrationBuilder migrationBuilder)
        => throw new NotSupportedException("Reservation audit rows must be retained; this constraint cannot be reverted safely.");
}
