using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Zenith.Infrastructure.Migrations
{
    /// <summary>
    /// 🆕 (2026-09-12, đợt 10 — giai đoạn 1) Cột Users.Role (0 = Sinh viên, 1 = Admin).
    ///
    /// NOT NULL + defaultValue 0: mọi tài khoản hiện có thành Sinh viên — đúng ý muốn, và SQL
    /// Server từ chối thêm cột NOT NULL không có giá trị mặc định vào bảng đã có dữ liệu.
    /// Tài khoản Admin đầu tiên do AdminSeeder nâng quyền lúc khởi động, không nằm trong migration:
    /// migration chạy trên MỌI máy, còn email Admin là cấu hình riêng của từng máy.
    /// ⚠️ Viết tay (hộp cát không có dotnet ef) — Designer và snapshot cập nhật cùng lúc.
    /// </summary>
    public partial class UserRoles : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "Role",
                table: "Users",
                type: "int",
                nullable: false,
                defaultValue: 0);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(name: "Role", table: "Users");
        }
    }
}
