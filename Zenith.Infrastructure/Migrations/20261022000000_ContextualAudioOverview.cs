using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Zenith.Infrastructure.Migrations
{
    /// <summary>
    /// 🆕 (2026-10-22, đợt 27) Hai cột cho phép NULL:
    ///   • DocumentChunks.Context — câu ngữ cảnh của Contextual Retrieval (xem DocumentChunk.Context).
    ///     Đoạn cũ để NULL vẫn tìm được như trước; bấm "Xử lý lại" tài liệu để có ngữ cảnh.
    ///   • Documents.AudioOverviewJson — kịch bản "Tổng quan âm thanh" (xem Document.AudioOverviewJson).
    /// Viết tay theo đúng dạng EF sinh; Designer dựng từ snapshot bằng tools/kiem-tra/mig.py.
    /// </summary>
    public partial class ContextualAudioOverview : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Context",
                table: "DocumentChunks",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "AudioOverviewJson",
                table: "Documents",
                type: "nvarchar(max)",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(name: "Context", table: "DocumentChunks");
            migrationBuilder.DropColumn(name: "AudioOverviewJson", table: "Documents");
        }
    }
}
