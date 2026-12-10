using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using StockMind.Data;

namespace StockMind.Migrations;

[DbContext(typeof(StockMindDb))]
[Migration("20261205211200_AddGoogleAccountLinks")]
public sealed class AddGoogleAccountLinks : Migration
{
    internal const string CreateTableSql = """
        IF OBJECT_ID(N'dbo.GoogleAccountLinks', N'U') IS NULL
        BEGIN
            CREATE TABLE dbo.GoogleAccountLinks
            (
                Subject varchar(255) COLLATE Latin1_General_100_BIN2 NOT NULL,
                UserId bigint NOT NULL,
                CONSTRAINT PK_GoogleAccountLinks PRIMARY KEY (Subject),
                CONSTRAINT FK_GoogleAccountLinks_Users_UserId FOREIGN KEY (UserId) REFERENCES dbo.Users(UserID) ON DELETE CASCADE
            );
            CREATE UNIQUE INDEX IX_GoogleAccountLinks_UserId ON dbo.GoogleAccountLinks(UserId);
        END
        """;

    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql(CreateTableSql);

    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.DropTable(name: "GoogleAccountLinks", schema: "dbo");
}
