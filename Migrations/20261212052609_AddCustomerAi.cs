using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace StockMind.Migrations
{
    /// <inheritdoc />
    public partial class AddCustomerAi : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "CustomerAIConversations",
                schema: "dbo",
                columns: table => new
                {
                    ConversationID = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    UserID = table.Column<long>(type: "bigint", nullable: true),
                    GuestSessionId = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: true),
                    Title = table.Column<string>(type: "nvarchar(180)", maxLength: 180, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false, defaultValueSql: "(sysutcdatetime())"),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: false, defaultValueSql: "(sysutcdatetime())"),
                    IsArchived = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CustomerAIConversations", x => x.ConversationID);
                    table.ForeignKey(
                        name: "FK_CustomerAIConversations_Users_UserID",
                        column: x => x.UserID,
                        principalTable: "Users",
                        principalColumn: "UserID",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "CustomerAIMessages",
                schema: "dbo",
                columns: table => new
                {
                    MessageID = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ConversationID = table.Column<long>(type: "bigint", nullable: false),
                    Role = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Content = table.Column<string>(type: "nvarchar(max)", maxLength: 30000, nullable: false),
                    Intent = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: true),
                    Model = table.Column<string>(type: "nvarchar(180)", maxLength: 180, nullable: true),
                    Status = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false, defaultValueSql: "(sysutcdatetime())")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CustomerAIMessages", x => x.MessageID);
                    table.ForeignKey(
                        name: "FK_CustomerAIMessages_CustomerAIConversations_ConversationID",
                        column: x => x.ConversationID,
                        principalSchema: "dbo",
                        principalTable: "CustomerAIConversations",
                        principalColumn: "ConversationID",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "CustomerAIAttachments",
                schema: "dbo",
                columns: table => new
                {
                    AttachmentID = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    MessageID = table.Column<long>(type: "bigint", nullable: false),
                    StorageKey = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    MimeType = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    FileSize = table.Column<long>(type: "bigint", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false, defaultValueSql: "(sysutcdatetime())")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CustomerAIAttachments", x => x.AttachmentID);
                    table.ForeignKey(
                        name: "FK_CustomerAIAttachments_CustomerAIMessages_MessageID",
                        column: x => x.MessageID,
                        principalSchema: "dbo",
                        principalTable: "CustomerAIMessages",
                        principalColumn: "MessageID",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "CustomerAIFeedback",
                schema: "dbo",
                columns: table => new
                {
                    FeedbackID = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    MessageID = table.Column<long>(type: "bigint", nullable: false),
                    UserID = table.Column<long>(type: "bigint", nullable: true),
                    Rating = table.Column<byte>(type: "tinyint", nullable: false),
                    Comment = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false, defaultValueSql: "(sysutcdatetime())")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CustomerAIFeedback", x => x.FeedbackID);
                    table.ForeignKey(
                        name: "FK_CustomerAIFeedback_CustomerAIMessages_MessageID",
                        column: x => x.MessageID,
                        principalSchema: "dbo",
                        principalTable: "CustomerAIMessages",
                        principalColumn: "MessageID",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_CustomerAIFeedback_Users_UserID",
                        column: x => x.UserID,
                        principalTable: "Users",
                        principalColumn: "UserID");
                });

            migrationBuilder.CreateTable(
                name: "CustomerAIGeneratedImages",
                schema: "dbo",
                columns: table => new
                {
                    GeneratedImageID = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    MessageID = table.Column<long>(type: "bigint", nullable: false),
                    StorageKey = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    Prompt = table.Column<string>(type: "nvarchar(max)", maxLength: 10000, nullable: false),
                    Model = table.Column<string>(type: "nvarchar(180)", maxLength: 180, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false, defaultValueSql: "(sysutcdatetime())")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CustomerAIGeneratedImages", x => x.GeneratedImageID);
                    table.ForeignKey(
                        name: "FK_CustomerAIGeneratedImages_CustomerAIMessages_MessageID",
                        column: x => x.MessageID,
                        principalSchema: "dbo",
                        principalTable: "CustomerAIMessages",
                        principalColumn: "MessageID",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "CustomerAIProductResults",
                schema: "dbo",
                columns: table => new
                {
                    ResultID = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    MessageID = table.Column<long>(type: "bigint", nullable: false),
                    ProductID = table.Column<long>(type: "bigint", nullable: false),
                    RankingScore = table.Column<decimal>(type: "decimal(8,5)", nullable: false),
                    MatchReasons = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CustomerAIProductResults", x => x.ResultID);
                    table.ForeignKey(
                        name: "FK_CustomerAIProductResults_CustomerAIMessages_MessageID",
                        column: x => x.MessageID,
                        principalSchema: "dbo",
                        principalTable: "CustomerAIMessages",
                        principalColumn: "MessageID",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_CustomerAIProductResults_Products_ProductID",
                        column: x => x.ProductID,
                        principalTable: "Products",
                        principalColumn: "ProductID");
                });

            migrationBuilder.CreateIndex(
                name: "IX_CustomerAIAttachments_MessageID",
                schema: "dbo",
                table: "CustomerAIAttachments",
                column: "MessageID");

            migrationBuilder.CreateIndex(
                name: "IX_CustomerAIConversations_GuestSessionId_UpdatedAt",
                schema: "dbo",
                table: "CustomerAIConversations",
                columns: new[] { "GuestSessionId", "UpdatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_CustomerAIConversations_UserID_UpdatedAt",
                schema: "dbo",
                table: "CustomerAIConversations",
                columns: new[] { "UserID", "UpdatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_CustomerAIFeedback_MessageID_UserID",
                schema: "dbo",
                table: "CustomerAIFeedback",
                columns: new[] { "MessageID", "UserID" });

            migrationBuilder.CreateIndex(
                name: "IX_CustomerAIFeedback_UserID",
                schema: "dbo",
                table: "CustomerAIFeedback",
                column: "UserID");

            migrationBuilder.CreateIndex(
                name: "IX_CustomerAIGeneratedImages_MessageID",
                schema: "dbo",
                table: "CustomerAIGeneratedImages",
                column: "MessageID");

            migrationBuilder.CreateIndex(
                name: "IX_CustomerAIMessages_ConversationID_CreatedAt",
                schema: "dbo",
                table: "CustomerAIMessages",
                columns: new[] { "ConversationID", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_CustomerAIProductResults_MessageID_ProductID",
                schema: "dbo",
                table: "CustomerAIProductResults",
                columns: new[] { "MessageID", "ProductID" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CustomerAIProductResults_ProductID",
                schema: "dbo",
                table: "CustomerAIProductResults",
                column: "ProductID");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CustomerAIAttachments",
                schema: "dbo");

            migrationBuilder.DropTable(
                name: "CustomerAIFeedback",
                schema: "dbo");

            migrationBuilder.DropTable(
                name: "CustomerAIGeneratedImages",
                schema: "dbo");

            migrationBuilder.DropTable(
                name: "CustomerAIProductResults",
                schema: "dbo");

            migrationBuilder.DropTable(
                name: "CustomerAIMessages",
                schema: "dbo");

            migrationBuilder.DropTable(
                name: "CustomerAIConversations",
                schema: "dbo");
        }
    }
}
