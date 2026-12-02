using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Zenith.Infrastructure.Migrations
{
    /// <summary>
    /// 🆕 (2026-11-30, đợt 46) Lớp bằng chứng học của phân tích điểm yếu:
    ///   • Questions.SourceQuestionId — bản sao (làm lại câu sai, thử thách hằng ngày, thi thử, đề lớp) trỏ về câu GỐC,
    ///     để lần gặp lại không bị đếm như một bằng chứng hiểu biết mới. Không khoá ngoại: câu gốc có thể bị xoá cùng quiz
    ///     của nó mà bản sao vẫn phải còn. Có chỉ mục vì lớp bằng chứng tra theo cột này.
    ///   • Questions.DistractorNotesJson — nhãn hiểu nhầm của từng phương án sai do AI gắn lúc sinh câu.
    ///   • QuizAttempts.ConfidenceJson — người học tự báo "chắc / phân vân" từng câu.
    /// Cả ba đều NULL được: dữ liệu cũ không cần chuyển đổi (lớp bằng chứng tự ghép bản sao cũ theo nội dung).
    /// </summary>
    public partial class Dot46BangChungHoc : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ConfidenceJson",
                table: "QuizAttempts",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DistractorNotesJson",
                table: "Questions",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "SourceQuestionId",
                table: "Questions",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Questions_SourceQuestionId",
                table: "Questions",
                column: "SourceQuestionId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Questions_SourceQuestionId",
                table: "Questions");

            migrationBuilder.DropColumn(
                name: "ConfidenceJson",
                table: "QuizAttempts");

            migrationBuilder.DropColumn(
                name: "DistractorNotesJson",
                table: "Questions");

            migrationBuilder.DropColumn(
                name: "SourceQuestionId",
                table: "Questions");
        }
    }
}
