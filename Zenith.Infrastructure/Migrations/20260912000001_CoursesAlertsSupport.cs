using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Zenith.Infrastructure.Migrations
{
    /// <summary>
    /// 🆕 (2026-09-12, đợt 10) Khoá học + ghi danh, cảnh báo của Admin, hộp thư hỗ trợ; thêm
    /// Documents.CourseId, Quizzes.CourseId, Quizzes.IsPublished.
    ///
    /// ━━ AN TOÀN DỮ LIỆU ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
    /// Cột mới trên bảng cũ đều nullable hoặc có mặc định (IsPublished = 0) ⇒ mọi tài liệu, quiz
    /// hiện có vẫn là đồ CÁ NHÂN như trước, không ai tự nhiên thấy đồ của người khác.
    ///
    /// ⚠️ Viết TAY (hộp cát không có dotnet ef); Designer và snapshot sinh cùng lúc.
    /// </summary>
    public partial class CoursesAlertsSupport : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(name: "CourseId", table: "Documents", type: "uniqueidentifier", nullable: true);
            migrationBuilder.AddColumn<Guid>(name: "CourseId", table: "Quizzes", type: "uniqueidentifier", nullable: true);
            migrationBuilder.AddColumn<bool>(name: "IsPublished", table: "Quizzes", type: "bit", nullable: false, defaultValue: false);
            migrationBuilder.CreateIndex(name: "IX_Documents_CourseId", table: "Documents", column: "CourseId");
            migrationBuilder.CreateIndex(name: "IX_Quizzes_CourseId", table: "Quizzes", column: "CourseId");

            migrationBuilder.CreateTable(
                name: "Courses",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Title = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    Description = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    CreatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    IsPublished = table.Column<bool>(type: "bit", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table => table.PrimaryKey("PK_Courses", x => x.Id));

            migrationBuilder.CreateTable(
                name: "Enrollments",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CourseId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Enrollments", x => x.Id);
                    table.ForeignKey(name: "FK_Enrollments_Courses_CourseId", column: x => x.CourseId, principalTable: "Courses", principalColumn: "Id", onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(name: "FK_Enrollments_Users_UserId", column: x => x.UserId, principalTable: "Users", principalColumn: "Id", onDelete: ReferentialAction.Cascade);
                });
            migrationBuilder.CreateIndex(name: "IX_Enrollments_CourseId_UserId", table: "Enrollments", columns: new[] { "CourseId", "UserId" }, unique: true);
            migrationBuilder.CreateIndex(name: "IX_Enrollments_UserId", table: "Enrollments", column: "UserId");

            migrationBuilder.CreateTable(
                name: "StudentAlerts",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ToUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    FromUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CourseId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Title = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    Body = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    ActionUrl = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    ReadAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StudentAlerts", x => x.Id);
                    table.ForeignKey(name: "FK_StudentAlerts_Users_ToUserId", column: x => x.ToUserId, principalTable: "Users", principalColumn: "Id", onDelete: ReferentialAction.Cascade);
                });
            migrationBuilder.CreateIndex(name: "IX_StudentAlerts_ToUserId_ReadAtUtc", table: "StudentAlerts", columns: new[] { "ToUserId", "ReadAtUtc" });

            migrationBuilder.CreateTable(
                name: "SupportThreads",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Kind = table.Column<int>(type: "int", nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    Subject = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    LastMessageAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UserUnread = table.Column<bool>(type: "bit", nullable: false),
                    AdminUnread = table.Column<bool>(type: "bit", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SupportThreads", x => x.Id);
                    table.ForeignKey(name: "FK_SupportThreads_Users_UserId", column: x => x.UserId, principalTable: "Users", principalColumn: "Id", onDelete: ReferentialAction.Cascade);
                });
            migrationBuilder.CreateIndex(name: "IX_SupportThreads_UserId", table: "SupportThreads", column: "UserId");
            migrationBuilder.CreateIndex(name: "IX_SupportThreads_LastMessageAtUtc", table: "SupportThreads", column: "LastMessageAtUtc");

            migrationBuilder.CreateTable(
                name: "SupportMessages",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ThreadId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SenderId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    FromAdmin = table.Column<bool>(type: "bit", nullable: false),
                    Body = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SupportMessages", x => x.Id);
                    table.ForeignKey(name: "FK_SupportMessages_SupportThreads_ThreadId", column: x => x.ThreadId, principalTable: "SupportThreads", principalColumn: "Id", onDelete: ReferentialAction.Cascade);
                });
            migrationBuilder.CreateIndex(name: "IX_SupportMessages_ThreadId", table: "SupportMessages", column: "ThreadId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(name: "SupportMessages");
            migrationBuilder.DropTable(name: "SupportThreads");
            migrationBuilder.DropTable(name: "StudentAlerts");
            migrationBuilder.DropTable(name: "Enrollments");
            migrationBuilder.DropTable(name: "Courses");
            migrationBuilder.DropIndex(name: "IX_Documents_CourseId", table: "Documents");
            migrationBuilder.DropIndex(name: "IX_Quizzes_CourseId", table: "Quizzes");
            migrationBuilder.DropColumn(name: "CourseId", table: "Documents");
            migrationBuilder.DropColumn(name: "CourseId", table: "Quizzes");
            migrationBuilder.DropColumn(name: "IsPublished", table: "Quizzes");
        }
    }
}
