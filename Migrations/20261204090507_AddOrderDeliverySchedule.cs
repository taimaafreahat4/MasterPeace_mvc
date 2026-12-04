using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace StockMind.Migrations;

public partial class AddOrderDeliverySchedule : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            IF OBJECT_ID(N'dbo.Orders', N'U') IS NULL
                THROW 51000, N'The Orders table is required before delivery estimates can be added.', 1;

            IF COL_LENGTH(N'dbo.Orders', N'EstimatedDeliveryAt') IS NULL
                ALTER TABLE dbo.Orders ADD EstimatedDeliveryAt datetime2 NULL;

            IF COL_LENGTH(N'dbo.Orders', N'EstimatedDeliveryDays') IS NULL
                ALTER TABLE dbo.Orders ADD EstimatedDeliveryDays int NULL;

            IF NOT EXISTS (SELECT 1 FROM sys.check_constraints
                WHERE name = N'CK_Orders_DeliveryEstimate' AND parent_object_id = OBJECT_ID(N'dbo.Orders'))
                EXEC(N'ALTER TABLE dbo.Orders WITH CHECK ADD CONSTRAINT CK_Orders_DeliveryEstimate CHECK
                    ((EstimatedDeliveryDays IS NULL AND EstimatedDeliveryAt IS NULL)
                        OR (EstimatedDeliveryDays BETWEEN 1 AND 5 AND EstimatedDeliveryAt IS NOT NULL));');
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
        => throw new NotSupportedException("Removing delivery estimates could discard schedules already shown to customers.");
}
