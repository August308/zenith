using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Zenith.Infrastructure.Migrations
{
    /// <summary>
    /// 🆕 (2026-09-02, đợt 4) Migration cho việc CÁ NHÂN HOÁ THAM SỐ FSRS.
    ///
    /// ━━ CÁCH CHẠY ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
    ///   cd Zenith.Web
    ///   dotnet ef database update --project ../Zenith.Infrastructure --startup-project .
    ///
    /// ━━ NỘI DUNG: HAI CỘT, ĐỀU NULL ĐƯỢC ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
    /// 19 tham số mặc định của FSRS là trung bình huấn luyện trên log ôn tập của CỘNG ĐỒNG.
    /// Trí nhớ mỗi người một khác, nên sau khi có đủ lịch sử, FsrsTrainingJob (chạy 3 giờ sáng
    /// Chủ nhật) học lại bộ số riêng cho từng người và ghi vào đây.
    ///
    ///   • FsrsParametersJson      — mảng 19 số dạng JSON. NULL = chưa học được ⇒ dùng bộ mặc
    ///                               định. Xem FsrsPersonalization.Parse.
    ///   • FsrsParametersUpdatedAt — lần cập nhật gần nhất, để biết bộ số đã cũ chưa.
    ///
    /// ━━ VÌ SAO LƯU JSON THAY VÌ 19 CỘT ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
    /// Không bao giờ cần truy vấn, lọc hay sắp xếp theo một tham số riêng lẻ — chúng luôn được
    /// đọc và ghi TRỌN BỘ. 19 cột chỉ làm bảng Users phình ra và khiến mọi thay đổi sau này về
    /// số lượng tham số (FSRS-6 có thể khác 19) trở thành một migration đổi lược đồ.
    ///
    /// ━━ AN TOÀN DỮ LIỆU ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
    /// Chỉ THÊM cột, không xoá và không đổi kiểu cột nào đang có. Cả hai cột đều nullable nên
    /// mọi bản ghi Users hiện có vẫn hợp lệ ngay sau khi chạy, và hành vi hệ thống không đổi
    /// một chút nào cho tới khi job huấn luyện thực sự học được bộ tham số cho ai đó.
    ///
    /// Down() xoá đúng hai cột vừa thêm — quay lui được sạch sẽ.
    ///
    /// ━━ GHI CHÚ: BỐN TÍNH NĂNG KHÁC CỦA ĐỢT 4 KHÔNG CẦN LƯỢC ĐỒ MỚI ━━━━━━━━━━━━━━━━━━
    /// Trích dẫn nội tuyến dùng lại SourceChunksJson đã có; câu hỏi gợi ý không lưu gì; dạng
    /// câu điền khuyết dùng giá trị enum QuestionType đã có sẵn từ trước (FillInBlank = 2);
    /// trình đọc tài liệu đọc thẳng DocumentChunk; mô tả hình được lưu như một DocumentChunk
    /// bình thường, phân biệt bằng tiền tố "[Hình ở trang N]" trong chính nội dung. Đó là lý
    /// do cả đợt chỉ có đúng một migration với hai cột.
    /// </summary>
    public partial class FsrsPersonalization : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "FsrsParametersJson",
                table: "Users",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "FsrsParametersUpdatedAt",
                table: "Users",
                type: "datetime2",
                nullable: true);

            // ── Không thêm chỉ mục nào ───────────────────────────────────────────────────
            // FsrsTrainingJob lọc người dùng qua bảng UserActivityLog (theo tiền tố Action),
            // rồi đọc từng người theo khoá chính của Users. Hai cột mới chỉ được đọc/ghi theo
            // Id, không bao giờ nằm trong mệnh đề lọc — thêm chỉ mục cho chúng là tốn chỗ và
            // làm chậm mọi lần ghi mà không giúp gì.
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(name: "FsrsParametersUpdatedAt", table: "Users");
            migrationBuilder.DropColumn(name: "FsrsParametersJson",      table: "Users");
        }
    }
}
