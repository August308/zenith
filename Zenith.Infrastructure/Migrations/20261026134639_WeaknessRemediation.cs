using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Zenith.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class WeaknessRemediation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "CognitiveLevel",
                table: "Questions",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "WeaknessCases",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Topic = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    DocumentId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Factor = table.Column<int>(type: "int", nullable: false),
                    Stage = table.Column<int>(type: "int", nullable: false),
                    EvidenceJson = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    PoolQuizId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    LessonText = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    LessonAttempt = table.Column<int>(type: "int", nullable: false),
                    ExplanationText = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: true),
                    ExplanationScore = table.Column<int>(type: "int", nullable: true),
                    ExplanationFeedback = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    CheckRound = table.Column<int>(type: "int", nullable: false),
                    NextCheckAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    PendingCheckJson = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    LastCheckAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    MasteredAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    RelapseCount = table.Column<int>(type: "int", nullable: false),
                    RoteFlag = table.Column<bool>(type: "bit", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WeaknessCases", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_WeaknessCases_UserId_NextCheckAt",
                table: "WeaknessCases",
                columns: new[] { "UserId", "NextCheckAt" });

            migrationBuilder.CreateIndex(
                name: "IX_WeaknessCases_UserId_Stage",
                table: "WeaknessCases",
                columns: new[] { "UserId", "Stage" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "WeaknessCases");

            migrationBuilder.DropColumn(
                name: "CognitiveLevel",
                table: "Questions");
        }
    }
}
