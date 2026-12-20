using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Zenith.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class Dot55ViToken : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "TokenTopUpOrders",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TxnRef = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    PackageCode = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    AmountVnd = table.Column<long>(type: "bigint", nullable: false),
                    Tokens = table.Column<long>(type: "bigint", nullable: false),
                    Provider = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    PaidAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ProviderTransactionNo = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: true),
                    BankCode = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    ResponseCode = table.Column<string>(type: "nvarchar(8)", maxLength: 8, nullable: true),
                    Note = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    CreatedByAdminId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TokenTopUpOrders", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TokenTopUpOrders_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "TokenUsageLogs",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Feature = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    PromptTokens = table.Column<int>(type: "int", nullable: false),
                    CompletionTokens = table.Column<int>(type: "int", nullable: false),
                    TotalTokens = table.Column<int>(type: "int", nullable: false),
                    FromFree = table.Column<int>(type: "int", nullable: false),
                    FromPaid = table.Column<int>(type: "int", nullable: false),
                    Estimated = table.Column<bool>(type: "bit", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TokenUsageLogs", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TokenUsageLogs_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "TokenWallets",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PaidBalance = table.Column<long>(type: "bigint", nullable: false),
                    WindowStartedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    WindowUsed = table.Column<long>(type: "bigint", nullable: false),
                    WeekStartUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    WeekUsed = table.Column<long>(type: "bigint", nullable: false),
                    LifetimeUsed = table.Column<long>(type: "bigint", nullable: false),
                    LifetimePurchased = table.Column<long>(type: "bigint", nullable: false),
                    Version = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TokenWallets", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TokenWallets_Users_Id",
                        column: x => x.Id,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_TokenTopUpOrders_TxnRef",
                table: "TokenTopUpOrders",
                column: "TxnRef",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_TokenTopUpOrders_UserId_CreatedAt",
                table: "TokenTopUpOrders",
                columns: new[] { "UserId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_TokenUsageLogs_CreatedAt",
                table: "TokenUsageLogs",
                column: "CreatedAt");

            migrationBuilder.CreateIndex(
                name: "IX_TokenUsageLogs_UserId_CreatedAt",
                table: "TokenUsageLogs",
                columns: new[] { "UserId", "CreatedAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "TokenTopUpOrders");

            migrationBuilder.DropTable(
                name: "TokenUsageLogs");

            migrationBuilder.DropTable(
                name: "TokenWallets");
        }
    }
}
