using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Zenith.Infrastructure.Migrations
{
    /// <summary>
    /// 🆕 (2026-09-07, đợt 7) Chỉ mục ghép (UserId, Timestamp) trên UserActivityLogs.
    ///
    /// ━━ CÁCH CHẠY ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
    ///   cd Zenith.Web
    ///   dotnet ef database update --project ../Zenith.Infrastructure --startup-project .
    ///
    /// ━━ VÌ SAO ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
    /// Xem UserActivityLogConfiguration để biết đầy đủ. Tóm tắt: bốn truy vấn nặng nhất trên
    /// bảng này đều lọc theo UserId rồi lọc/sắp theo Timestamp, và hai trong số đó nằm trên
    /// đường dựng Bảng điều khiển. Chỉ mục một cột sẵn có buộc SQL Server đọc hết mọi dòng
    /// của người dùng rồi mới sắp; bảng thì phình theo từng lượt chat và từng thẻ ôn.
    ///
    /// ━━ AN TOÀN DỮ LIỆU ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
    /// CHỈ thêm một chỉ mục. Không đụng tới cột, bảng hay dữ liệu nào — chạy trên cơ sở dữ
    /// liệu đang có là hoàn toàn an toàn, và quay lui cũng vậy.
    ///
    /// ⚠️ Không dùng suppressTransaction ở đây (khác migration toàn văn của đợt 6):
    /// CREATE INDEX thường CHẠY ĐƯỢC trong giao dịch, nên giữ nguyên hành vi mặc định của EF
    /// để migration này vẫn cuộn ngược được nếu có sự cố giữa chừng.
    /// </summary>
    public partial class ActivityLogIndex : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_UserActivityLogs_UserId_Timestamp",
                table: "UserActivityLogs",
                columns: new[] { "UserId", "Timestamp" });
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_UserActivityLogs_UserId_Timestamp",
                table: "UserActivityLogs");
        }
    }
}
