using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using StockMind.Data;

namespace StockMind.Migrations;

[DbContext(typeof(StockMindDb))]
[Migration("20261227120000_AddSellerVerification")]
public sealed class AddSellerVerification : Migration
{
    public const string PrepareSql = """
        IF OBJECT_ID(N'dbo.SellerVerificationRequests', N'U') IS NULL
        BEGIN
            CREATE TABLE dbo.SellerVerificationRequests (
                Id bigint IDENTITY NOT NULL CONSTRAINT PK_SellerVerificationRequests PRIMARY KEY,
                SellerId bigint NOT NULL,
                LegalBusinessName nvarchar(180) NOT NULL,
                RegistrationNumber nvarchar(80) NOT NULL,
                BusinessAddress nvarchar(400) NOT NULL,
                ApplicantCapacity nvarchar(20) NOT NULL,
                RequiresActivityLicense bit NOT NULL,
                Status nvarchar(20) NOT NULL,
                SubmittedAt datetime2 NOT NULL,
                ReviewedAt datetime2 NULL,
                ReviewedByUserId bigint NULL,
                ReviewNotes nvarchar(1000) NULL,
                RegistryChecked bit NOT NULL,
                IdentityChecked bit NOT NULL,
                AuthorityChecked bit NOT NULL,
                LicenseChecked bit NOT NULL,
                CONSTRAINT FK_SellerVerificationRequests_Seller FOREIGN KEY (SellerId) REFERENCES dbo.SellerProfiles(SellerID),
                CONSTRAINT FK_SellerVerificationRequests_Reviewer FOREIGN KEY (ReviewedByUserId) REFERENCES dbo.Users(UserID),
                CONSTRAINT CK_SellerVerificationRequests_Status CHECK (Status IN ('submitted','approved','changes_requested','rejected'))
            );
            CREATE INDEX IX_SellerVerificationRequests_SellerId_Id ON dbo.SellerVerificationRequests(SellerId,Id);
            CREATE INDEX IX_SellerVerificationRequests_ReviewedByUserId ON dbo.SellerVerificationRequests(ReviewedByUserId);
            CREATE UNIQUE INDEX IX_SellerVerificationRequests_OneSubmitted ON dbo.SellerVerificationRequests(SellerId) WHERE Status = N'submitted';
        END;
        IF OBJECT_ID(N'dbo.SellerVerificationDocuments', N'U') IS NULL
        BEGIN
            CREATE TABLE dbo.SellerVerificationDocuments (
                Id bigint IDENTITY NOT NULL CONSTRAINT PK_SellerVerificationDocuments PRIMARY KEY,
                RequestId bigint NOT NULL,
                Kind nvarchar(24) NOT NULL,
                FileName nvarchar(100) NOT NULL,
                ContentType nvarchar(30) NOT NULL,
                Content varbinary(max) NOT NULL,
                Length int NOT NULL,
                CONSTRAINT FK_SellerVerificationDocuments_Request FOREIGN KEY (RequestId) REFERENCES dbo.SellerVerificationRequests(Id) ON DELETE CASCADE
            );
            CREATE UNIQUE INDEX IX_SellerVerificationDocuments_RequestId_Kind ON dbo.SellerVerificationDocuments(RequestId,Kind);
        END;
        """;

    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql(PrepareSql);
    protected override void Down(MigrationBuilder migrationBuilder)
        => throw new NotSupportedException("Verification records must be retained. Remove them only through an explicit retention process.");
}
