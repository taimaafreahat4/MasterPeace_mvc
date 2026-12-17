using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using StockMind.Data;

namespace StockMind.Migrations;

[DbContext(typeof(StockMindDb))]
[Migration("20261216090000_EnforceSingleActivePasswordResetToken")]
public partial class EnforceSingleActivePasswordResetToken : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // Keep the most recently issued unused link if older application versions
        // left multiple unused rows. Users and unrelated data are not modified.
        migrationBuilder.Sql("""
            ;WITH RankedTokens AS
            (
                SELECT PasswordResetTokenID,
                    ROW_NUMBER() OVER (PARTITION BY UserId ORDER BY CreatedAt DESC, PasswordResetTokenID DESC) AS RowNumber
                FROM dbo.PasswordResetTokens
                WHERE UsedAt IS NULL
            )
            UPDATE resetToken
            SET UsedAt = SYSUTCDATETIME()
            FROM dbo.PasswordResetTokens AS resetToken
            INNER JOIN RankedTokens AS ranked ON ranked.PasswordResetTokenID = resetToken.PasswordResetTokenID
            WHERE ranked.RowNumber > 1;
            """);

        migrationBuilder.CreateIndex(
            name: "IX_PasswordResetTokens_UserId_Unused",
            schema: "dbo",
            table: "PasswordResetTokens",
            column: "UserId",
            unique: true,
            filter: "[UsedAt] IS NULL");
    }

    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.DropIndex(
            name: "IX_PasswordResetTokens_UserId_Unused",
            schema: "dbo",
            table: "PasswordResetTokens");
}
