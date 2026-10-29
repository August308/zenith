using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Zenith.Infrastructure.Migrations
{
    /// <summary>
    /// 🆕 (2026-10-07, đợt 23) Một migration cho cả đợt 23 — ba bảng mới và hai cột mới.
    ///
    ///   • EvalQuestions, EvalRuns — bộ đánh giá RAG (câu hỏi có nhãn + các lượt chạy đo).
    ///   • QuizStarts              — mốc "bắt đầu làm bài" ghi ở MÁY CHỦ, để thời gian làm bài và
    ///                               đồng hồ đề thi thử không còn do trình duyệt tự khai.
    ///   • Documents.StudyBriefJson — bản tóm lược để học (ý chính, thuật ngữ, câu hỏi gợi ý),
    ///                               sinh một lần rồi lưu.
    ///   • ChatSessions.CourseId    — phiên hỏi đáp trên cả một khoá học.
    ///
    /// Mọi thứ đều THÊM và cho phép null / có giá trị mặc định: chạy trên cơ sở dữ liệu đang có
    /// dữ liệu không đụng tới dòng cũ nào.
    ///
    /// ━━ VỀ KHOÁ NGOẠI ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
    /// Chỉ hai bảng đánh giá có khoá ngoại, và chỉ tới Documents (xoá tài liệu thì xoá luôn câu
    /// hỏi và lượt chạy của nó). Các cột UserId, QuizId của QuizStarts / EvalRuns và cột CourseId
    /// của ChatSessions là cột trần có chủ ý: mỗi cột đó mà thành khoá ngoại xoá dây chuyền thì
    /// tạo ra đường xoá thứ hai tới cùng một bảng (User → Document → EvalRun và User → EvalRun),
    /// và SQL Server từ chối tạo bảng với lỗi "may cause cycles or multiple cascade paths".
    /// </summary>
    public partial class EvalExamClockStudyBrief : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "StudyBriefJson",
                table: "Documents",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "CourseId",
                table: "ChatSessions",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "EvalQuestions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DocumentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Question = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    ExpectedAnswer = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: false),
                    ExpectedChunkIndex = table.Column<int>(type: "int", nullable: false),
                    IsSynthetic = table.Column<bool>(type: "bit", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EvalQuestions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_EvalQuestions_Documents_DocumentId",
                        column: x => x.DocumentId,
                        principalTable: "Documents",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "EvalRuns",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DocumentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Status = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    TotalQuestions = table.Column<int>(type: "int", nullable: false),
                    DoneQuestions = table.Column<int>(type: "int", nullable: false),
                    ResultJson = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    ErrorMessage = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    FinishedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EvalRuns", x => x.Id);
                    table.ForeignKey(
                        name: "FK_EvalRuns_Documents_DocumentId",
                        column: x => x.DocumentId,
                        principalTable: "Documents",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "QuizStarts",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    QuizId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StartedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ConsumedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_QuizStarts", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_EvalQuestions_DocumentId_ExpectedChunkIndex",
                table: "EvalQuestions",
                columns: new[] { "DocumentId", "ExpectedChunkIndex" });

            migrationBuilder.CreateIndex(
                name: "IX_EvalRuns_DocumentId_CreatedAt",
                table: "EvalRuns",
                columns: new[] { "DocumentId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_QuizStarts_UserId_QuizId_ConsumedAt",
                table: "QuizStarts",
                columns: new[] { "UserId", "QuizId", "ConsumedAt" });
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(name: "EvalQuestions");
            migrationBuilder.DropTable(name: "EvalRuns");
            migrationBuilder.DropTable(name: "QuizStarts");

            migrationBuilder.DropColumn(name: "CourseId", table: "ChatSessions");
            migrationBuilder.DropColumn(name: "StudyBriefJson", table: "Documents");
        }
    }
}
