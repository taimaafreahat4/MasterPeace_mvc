using Microsoft.EntityFrameworkCore.Migrations;

namespace StockMind.Migrations;

public partial class AddRegistrationProfiles : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            IF DB_NAME() NOT IN (N'StockMindDB', N'StockMindMVC')
                THROW 51000, N'This migration requires StockMindDB.', 1;

            IF OBJECT_ID(N'dbo.RegistrationProfiles', N'U') IS NULL
            BEGIN
                CREATE TABLE dbo.RegistrationProfiles (
                    UserId bigint NOT NULL CONSTRAINT PK_RegistrationProfiles PRIMARY KEY,
                    Username nvarchar(40) NOT NULL,
                    Photo varbinary(max) NULL,
                    PhotoType nvarchar(20) NULL,
                    CONSTRAINT FK_RegistrationProfiles_Users_UserId
                        FOREIGN KEY (UserId) REFERENCES dbo.Users (UserID),
                    CONSTRAINT CK_RegistrationProfiles_Photo CHECK (
                        (Photo IS NULL AND PhotoType IS NULL) OR
                        (Photo IS NOT NULL AND PhotoType IS NOT NULL AND PhotoType IN (N'image/png', N'image/jpeg')
                            AND DATALENGTH(Photo) BETWEEN 8 AND 2097152)
                    )
                );
                CREATE UNIQUE INDEX IX_RegistrationProfiles_Username ON dbo.RegistrationProfiles (Username);
            END
            ELSE IF COL_LENGTH(N'dbo.RegistrationProfiles', N'UserId') IS NULL
                OR COL_LENGTH(N'dbo.RegistrationProfiles', N'Username') <> 80
                OR COL_LENGTH(N'dbo.RegistrationProfiles', N'Username') IS NULL
                OR COL_LENGTH(N'dbo.RegistrationProfiles', N'Photo') <> -1
                OR COL_LENGTH(N'dbo.RegistrationProfiles', N'Photo') IS NULL
                OR COL_LENGTH(N'dbo.RegistrationProfiles', N'PhotoType') <> 40
                OR COL_LENGTH(N'dbo.RegistrationProfiles', N'PhotoType') IS NULL
                OR NOT EXISTS (
                    SELECT 1 FROM sys.foreign_key_columns
                    WHERE parent_object_id = OBJECT_ID(N'dbo.RegistrationProfiles')
                      AND referenced_object_id = OBJECT_ID(N'dbo.Users')
                      AND COL_NAME(parent_object_id, parent_column_id) = N'UserId'
                      AND COL_NAME(referenced_object_id, referenced_column_id) = N'UserID'
                )
                OR NOT EXISTS (
                    SELECT 1 FROM sys.indexes AS i
                    JOIN sys.index_columns AS ic ON ic.object_id = i.object_id AND ic.index_id = i.index_id
                    WHERE i.object_id = OBJECT_ID(N'dbo.RegistrationProfiles') AND i.is_unique = 1
                        AND i.is_disabled = 0 AND i.has_filter = 0 AND ic.key_ordinal = 1
                        AND COL_NAME(ic.object_id, ic.column_id) = N'Username'
                        AND NOT EXISTS (
                            SELECT 1 FROM sys.index_columns AS other
                            WHERE other.object_id = i.object_id AND other.index_id = i.index_id AND other.key_ordinal > 1
                        )
                )
                THROW 51002, N'The existing RegistrationProfiles table does not match the registration model.', 1;
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
        => throw new NotSupportedException("Removing RegistrationProfiles could delete account profile data.");
}
