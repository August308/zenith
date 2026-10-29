using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Zenith.Infrastructure.Migrations
{
    /// <summary>
    /// 🆕 (2026-09-11, đợt 9) Bảng StudyReminders — lịch học người dùng tự đặt cho từng bài.
    ///
    /// ━━ CÁCH CHẠY ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
    ///   dotnet ef database update --project Zenith.Infrastructure --startup-project Zenith.Web
    ///
    /// ━━ AN TOÀN DỮ LIỆU ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
    /// Chỉ TẠO BẢNG MỚI, không đụng cột nào của bảng cũ ⇒ mọi dữ liệu hiện có giữ nguyên, và
    /// Down() chỉ cần xoá đúng bảng này.
    ///
    /// ⚠️ Migration này viết TAY (hộp cát không có dotnet ef). Tệp Designer và snapshot đã được
    /// cập nhật cùng lúc. Nếu `dotnet ef migrations add` lần sau báo có thay đổi lạ về
    /// StudyReminders, tức là mô hình và snapshot lệch — so với StudyReminderConfiguration.
    /// </summary>
    public partial class StudyReminders : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "StudyReminders",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Title = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    TargetKind = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    TargetId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Url = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    DueAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Repeat = table.Column<int>(type: "int", nullable: false),
                    Note = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    DoneAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StudyReminders", x => x.Id);
                    table.ForeignKey(
                        name: "FK_StudyReminders_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            // Chỉ mục ghép phục vụ đúng truy vấn GetActiveByUserAsync (lọc theo người, sắp theo giờ).
            // Nó cũng thay thế chỉ mục đơn trên UserId mà EF tự tạo cho khoá ngoại — cột đầu của
            // chỉ mục ghép đã là UserId nên EF không sinh thêm cái thứ hai.
            migrationBuilder.CreateIndex(
                name: "IX_StudyReminders_UserId_DueAtUtc",
                table: "StudyReminders",
                columns: new[] { "UserId", "DueAtUtc" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(name: "StudyReminders");
        }
    }
}
