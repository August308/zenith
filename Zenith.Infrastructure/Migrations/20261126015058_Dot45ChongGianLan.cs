using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Zenith.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class Dot45ChongGianLan : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "RetryOfAttemptId",
                table: "Quizzes",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "AdaptiveAnswersJson",
                table: "QuizStarts",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ServedQuestionId",
                table: "QuizStarts",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Quizzes_UserId_RetryOfAttemptId",
                table: "Quizzes",
                columns: new[] { "UserId", "RetryOfAttemptId" },
                unique: true,
                filter: "[RetryOfAttemptId] IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Quizzes_UserId_RetryOfAttemptId",
                table: "Quizzes");

            migrationBuilder.DropColumn(
                name: "RetryOfAttemptId",
                table: "Quizzes");

            migrationBuilder.DropColumn(
                name: "AdaptiveAnswersJson",
                table: "QuizStarts");

            migrationBuilder.DropColumn(
                name: "ServedQuestionId",
                table: "QuizStarts");
        }
    }
}
