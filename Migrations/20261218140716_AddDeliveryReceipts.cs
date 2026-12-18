using System;
using Microsoft.EntityFrameworkCore.Migrations;
using StockMind.Data;

#nullable disable

namespace StockMind.Migrations
{
    /// <inheritdoc />
    public partial class AddDeliveryReceipts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "DeliveryReceipts",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    OrderId = table.Column<long>(type: "bigint", nullable: false),
                    BuyerId = table.Column<long>(type: "bigint", nullable: false),
                    SellerId = table.Column<long>(type: "bigint", nullable: true),
                    Status = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    SignedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    DocumentJson = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    DocumentHash = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    SignatureImage = table.Column<byte[]>(type: "varbinary(max)", nullable: true),
                    ServerSignature = table.Column<string>(type: "nvarchar(512)", maxLength: 512, nullable: true),
                    SigningKeyId = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    VerificationCode = table.Column<string>(type: "nvarchar(48)", maxLength: 48, nullable: false),
                    IpAddress = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    UserAgent = table.Column<string>(type: "nvarchar(512)", maxLength: 512, nullable: true),
                    GeoLat = table.Column<decimal>(type: "decimal(10,7)", precision: 10, scale: 7, nullable: true),
                    GeoLng = table.Column<decimal>(type: "decimal(10,7)", precision: 10, scale: 7, nullable: true),
                    Flagged = table.Column<bool>(type: "bit", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DeliveryReceipts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DeliveryReceipts_Orders_OrderId",
                        column: x => x.OrderId,
                        principalTable: "Orders",
                        principalColumn: "OrderID",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DeliveryReceipts_Users_BuyerId",
                        column: x => x.BuyerId,
                        principalTable: "Users",
                        principalColumn: "UserID",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "DeliveryAuditLogs",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ReceiptId = table.Column<long>(type: "bigint", nullable: false),
                    Action = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    ActorUserId = table.Column<long>(type: "bigint", nullable: false),
                    ActorRole = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Ip = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    UserAgent = table.Column<string>(type: "nvarchar(512)", maxLength: 512, nullable: false),
                    DetailsJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DeliveryAuditLogs", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DeliveryAuditLogs_DeliveryReceipts_ReceiptId",
                        column: x => x.ReceiptId,
                        principalTable: "DeliveryReceipts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "DeliveryEmails",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ReceiptId = table.Column<long>(type: "bigint", nullable: false),
                    UserId = table.Column<long>(type: "bigint", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    SentAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    NextAttemptAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    Attempts = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DeliveryEmails", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DeliveryEmails_DeliveryReceipts_ReceiptId",
                        column: x => x.ReceiptId,
                        principalTable: "DeliveryReceipts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "DeliveryIssues",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ReceiptId = table.Column<long>(type: "bigint", nullable: false),
                    BuyerId = table.Column<long>(type: "bigint", nullable: false),
                    Status = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DeliveryIssues", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DeliveryIssues_DeliveryReceipts_ReceiptId",
                        column: x => x.ReceiptId,
                        principalTable: "DeliveryReceipts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "DeliveryOtps",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ReceiptId = table.Column<long>(type: "bigint", nullable: false),
                    UserId = table.Column<long>(type: "bigint", nullable: false),
                    CodeHash = table.Column<byte[]>(type: "varbinary(32)", maxLength: 32, nullable: false),
                    Salt = table.Column<byte[]>(type: "varbinary(32)", maxLength: 32, nullable: false),
                    ExpiresAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Attempts = table.Column<int>(type: "int", nullable: false),
                    MaxAttempts = table.Column<int>(type: "int", nullable: false),
                    ConsumedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    Channel = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    MaskedTarget = table.Column<string>(type: "nvarchar(255)", maxLength: 255, nullable: false),
                    Ip = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    TokenHash = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    SessionHash = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    TokenExpiresAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    TokenUsedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DeliveryOtps", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DeliveryOtps_DeliveryReceipts_ReceiptId",
                        column: x => x.ReceiptId,
                        principalTable: "DeliveryReceipts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "DeliveryTicketMessages",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    IssueId = table.Column<long>(type: "bigint", nullable: false),
                    ActorUserId = table.Column<long>(type: "bigint", nullable: false),
                    ActorRole = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Message = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: false),
                    VisibleToSellerId = table.Column<long>(type: "bigint", nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DeliveryTicketMessages", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DeliveryTicketMessages_DeliveryIssues_IssueId",
                        column: x => x.IssueId,
                        principalTable: "DeliveryIssues",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_DeliveryAuditLogs_ReceiptId_CreatedAtUtc",
                table: "DeliveryAuditLogs",
                columns: new[] { "ReceiptId", "CreatedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_DeliveryEmails_ReceiptId",
                table: "DeliveryEmails",
                column: "ReceiptId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DeliveryIssues_ReceiptId",
                table: "DeliveryIssues",
                column: "ReceiptId");

            migrationBuilder.CreateIndex(
                name: "IX_DeliveryOtps_Ip_CreatedAtUtc",
                table: "DeliveryOtps",
                columns: new[] { "Ip", "CreatedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_DeliveryOtps_ReceiptId",
                table: "DeliveryOtps",
                column: "ReceiptId");

            migrationBuilder.CreateIndex(
                name: "IX_DeliveryOtps_UserId_CreatedAtUtc",
                table: "DeliveryOtps",
                columns: new[] { "UserId", "CreatedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_DeliveryReceipts_BuyerId",
                table: "DeliveryReceipts",
                column: "BuyerId");

            migrationBuilder.CreateIndex(
                name: "IX_DeliveryReceipts_OrderId",
                table: "DeliveryReceipts",
                column: "OrderId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DeliveryReceipts_VerificationCode",
                table: "DeliveryReceipts",
                column: "VerificationCode",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DeliveryTicketMessages_IssueId",
                table: "DeliveryTicketMessages",
                column: "IssueId");
            migrationBuilder.Sql("EXEC(N'" + DeliveryEvidenceGuards.ReceiptTrigger.Replace("'", "''") + "')");
            migrationBuilder.Sql("EXEC(N'" + DeliveryEvidenceGuards.AuditTrigger.Replace("'", "''") + "')");
            migrationBuilder.Sql("EXEC(N'" + DeliveryEvidenceGuards.OrderTrigger.Replace("'", "''") + "')");
            migrationBuilder.Sql("""
                ALTER TABLE DeliveryReceipts ADD CONSTRAINT CK_DeliveryReceiptSigned CHECK
                (Status <> 'Signed' OR (SignedAtUtc IS NOT NULL AND DocumentJson IS NOT NULL AND DocumentHash IS NOT NULL
                 AND SignatureImage IS NOT NULL AND ServerSignature IS NOT NULL AND SigningKeyId IS NOT NULL));
                ALTER TABLE DeliveryReceipts ADD CONSTRAINT CK_DeliveryReceiptStatus CHECK
                (Status IN ('Pending','OtpSent','Signed','Disputed','Cancelled'));
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS dbo.TR_Orders_SignedDelivery");
            migrationBuilder.DropTable(
                name: "DeliveryAuditLogs");

            migrationBuilder.DropTable(
                name: "DeliveryEmails");

            migrationBuilder.DropTable(
                name: "DeliveryOtps");

            migrationBuilder.DropTable(
                name: "DeliveryTicketMessages");

            migrationBuilder.DropTable(
                name: "DeliveryIssues");

            migrationBuilder.DropTable(
                name: "DeliveryReceipts");
        }
    }
}
