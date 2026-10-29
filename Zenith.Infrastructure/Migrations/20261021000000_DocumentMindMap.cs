using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Zenith.Infrastructure.Migrations
{
    /// <summary>
    /// 🆕 (2026-10-21, đợt 26) Documents.MindMapJson — sơ đồ tư duy của tài liệu, sinh một lần rồi lưu
    /// (cùng cách với StudyBriefJson ở đợt 23). Cột cho phép NULL: tài liệu cũ chưa có sơ đồ, trang
    /// sơ đồ sẽ mời người dùng bấm dựng. Viết tay theo đúng dạng EF sinh; Designer dựng từ snapshot
    /// bằng tools/kiem-tra/mig.py.
    /// </summary>
    public partial class DocumentMindMap : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "MindMapJson",
                table: "Documents",
                type: "nvarchar(max)",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(name: "MindMapJson", table: "Documents");
        }
    }
}
