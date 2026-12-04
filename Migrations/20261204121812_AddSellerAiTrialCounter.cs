using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace StockMind.Migrations
{
    /// <inheritdoc />
    public partial class AddSellerAiTrialCounter : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "AiTrialRunsUsed",
                schema: "dbo",
                table: "SellerFreePlans",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.Sql("""
                UPDATE dbo.SellerFreePlans
                SET AiTrialRunsUsed = 1
                WHERE RecommendationUsedAt IS NOT NULL;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "AiTrialRunsUsed",
                schema: "dbo",
                table: "SellerFreePlans");
        }
    }
}
