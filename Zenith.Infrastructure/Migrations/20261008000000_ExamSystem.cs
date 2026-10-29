using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Zenith.Infrastructure.Migrations
{
    // 🆕 (2026-10-08, đợt 24) HỆ THỐNG RA ĐỀ — năm bảng mới, không sửa bảng nào đang có.
    //
    //   BankQuestions     ngân hàng câu hỏi (chủ đề + mức độ nhận thức + trạng thái duyệt)
    //   ExamPapers        đề gốc: ma trận đã dùng, hạt giống, số mã đề
    //   ExamPaperItems    BẢN CHỤP từng câu của đề (sửa ngân hàng sau này không đổi đề đã ra)
    //   ExamSessions      ca thi: giờ mở, giờ đóng, mã vào thi
    //   ExamSubmissions   bài làm; chỉ mục DUY NHẤT (ExamSessionId, UserId) = mỗi người một lượt
    //
    // Mã đề (101, 102…) KHÔNG có bảng: suy tất định từ ExamPapers.Seed — xem ExamShuffler.
    //
    // Khoá ngoại: ExamPapers→ExamPaperItems (xoá theo), ExamPapers→ExamSessions (CHẶN xoá),
    // ExamSessions→ExamSubmissions (xoá theo). Các cột OwnerId/UserId/CourseId/BankQuestionId cố ý
    // không có khoá ngoại — lý do ghi ở ExamConfigurations.cs.
    //
    // Vì chỉ THÊM bảng nên chưa chạy migration này thì phần còn lại của ứng dụng vẫn chạy; chỉ các
    // trang /admin/bank, /admin/exams và /exam báo lỗi "Invalid object name".
    public partial class ExamSystem : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "BankQuestions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Content = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: false),
                    CorrectAnswer = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    CourseId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Explanation = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    FixedOptionOrder = table.Column<bool>(type: "bit", nullable: false),
                    Level = table.Column<int>(type: "int", nullable: false),
                    OptionsJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    OwnerId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SourceQuestionId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Status = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Topic = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    Type = table.Column<int>(type: "int", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BankQuestions", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ExamPapers",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    BlueprintJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    CourseId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    DurationMinutes = table.Column<int>(type: "int", nullable: false),
                    OwnerId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Seed = table.Column<long>(type: "bigint", nullable: false),
                    ShuffleOptions = table.Column<bool>(type: "bit", nullable: false),
                    ShuffleQuestions = table.Column<bool>(type: "bit", nullable: false),
                    Subject = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    Title = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    VersionCount = table.Column<int>(type: "int", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ExamPapers", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ExamPaperItems",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    BankQuestionId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Content = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: false),
                    CorrectAnswer = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    ExamPaperId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Explanation = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    FixedOptionOrder = table.Column<bool>(type: "bit", nullable: false),
                    Level = table.Column<int>(type: "int", nullable: false),
                    OptionsJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    OrderIndex = table.Column<int>(type: "int", nullable: false),
                    Points = table.Column<double>(type: "float", nullable: false),
                    Topic = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    Type = table.Column<int>(type: "int", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ExamPaperItems", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ExamPaperItems_ExamPapers_ExamPaperId",
                        column: x => x.ExamPaperId,
                        principalTable: "ExamPapers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ExamSessions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AccessCode = table.Column<string>(type: "nvarchar(12)", maxLength: 12, nullable: false),
                    ClosesAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CourseId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CreatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DurationMinutes = table.Column<int>(type: "int", nullable: false),
                    ExamPaperId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    IsCancelled = table.Column<bool>(type: "bit", nullable: false),
                    OpensAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ShowResultImmediately = table.Column<bool>(type: "bit", nullable: false),
                    Title = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ExamSessions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ExamSessions_ExamPapers_ExamPaperId",
                        column: x => x.ExamPaperId,
                        principalTable: "ExamPapers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ExamSubmissions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AnswersJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    AutoSubmitted = table.Column<bool>(type: "bit", nullable: false),
                    CorrectCount = table.Column<int>(type: "int", nullable: false),
                    ExamSessionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true),
                    Score = table.Column<double>(type: "float", nullable: false),
                    StartedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    SubmittedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    TotalCount = table.Column<int>(type: "int", nullable: false),
                    UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    VersionNo = table.Column<int>(type: "int", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ExamSubmissions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ExamSubmissions_ExamSessions_ExamSessionId",
                        column: x => x.ExamSessionId,
                        principalTable: "ExamSessions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_BankQuestions_CourseId_Status_Level",
                table: "BankQuestions",
                columns: new[] { "CourseId", "Status", "Level" });

            migrationBuilder.CreateIndex(
                name: "IX_BankQuestions_OwnerId",
                table: "BankQuestions",
                column: "OwnerId");

            migrationBuilder.CreateIndex(
                name: "IX_BankQuestions_SourceQuestionId",
                table: "BankQuestions",
                column: "SourceQuestionId");

            migrationBuilder.CreateIndex(
                name: "IX_ExamPapers_OwnerId_CreatedAt",
                table: "ExamPapers",
                columns: new[] { "OwnerId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_ExamPaperItems_ExamPaperId_OrderIndex",
                table: "ExamPaperItems",
                columns: new[] { "ExamPaperId", "OrderIndex" });

            migrationBuilder.CreateIndex(
                name: "IX_ExamSessions_AccessCode",
                table: "ExamSessions",
                column: "AccessCode");

            migrationBuilder.CreateIndex(
                name: "IX_ExamSessions_ExamPaperId",
                table: "ExamSessions",
                column: "ExamPaperId");

            migrationBuilder.CreateIndex(
                name: "IX_ExamSessions_CourseId_ClosesAt",
                table: "ExamSessions",
                columns: new[] { "CourseId", "ClosesAt" });

            migrationBuilder.CreateIndex(
                name: "IX_ExamSubmissions_UserId",
                table: "ExamSubmissions",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_ExamSubmissions_ExamSessionId_UserId",
                table: "ExamSubmissions",
                columns: new[] { "ExamSessionId", "UserId" },
                unique: true);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Thứ tự ngược với khoá ngoại: con trước, cha sau.
            migrationBuilder.DropTable(name: "ExamSubmissions");
            migrationBuilder.DropTable(name: "ExamSessions");
            migrationBuilder.DropTable(name: "ExamPaperItems");
            migrationBuilder.DropTable(name: "ExamPapers");
            migrationBuilder.DropTable(name: "BankQuestions");
        }
    }
}
