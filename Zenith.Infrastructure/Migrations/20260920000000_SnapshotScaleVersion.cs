using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Zenith.Infrastructure.Migrations
{
    /// <summary>
    /// 🆕 (2026-09-20, đợt 17) Một cột để biết ảnh chụp điểm yếu được tính theo THANG ĐO nào.
    ///
    /// ━━ VÌ SAO CẦN ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
    /// Trước đợt 16, WeaknessSnapshots.TopicScoresJson chứa TỈ LỆ ĐÚNG THÔ. Từ đợt 16 nó chứa
    /// tỉ lệ ĐÃ TRỪ MAY RỦI và có trọng số thời gian. Hai loại số chênh nhau 25–50 điểm, nằm
    /// lẫn trong cùng một bảng, và nhìn vào JSON thì không có cách nào phân biệt.
    ///
    /// Triệu chứng nhìn thấy trên màn hình nếu không có cột này: trên trang Phân tích, biểu đồ
    /// xu hướng có một cú rơi thẳng đứng đúng vào ngày đổi cách tính (trông như người học sa
    /// sút thật), và cùng một chủ đề hiện hai con số khác nhau ở biểu đồ với danh sách ngay
    /// bên dưới. Kế hoạch ôn tập thì tệ hơn mà lại lặng lẽ: nó lấy ảnh chụp trừ đi tỉ lệ hiện
    /// tại để biết tiến bộ hay tụt, nên trừ hai thang khác nhau làm MỌI chủ đề thành "đang
    /// tụt" — sai toàn bộ thứ tự ưu tiên ôn tập mà không lỗi nào nổ ra.
    ///
    /// ━━ AN TOÀN DỮ LIỆU ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
    /// defaultValue: 0 nghĩa là mọi hàng CŨ tự nhận nhãn "thang thô" — đúng điều ta biết chắc
    /// về chúng, và không phải chạy thêm lệnh cập nhật nào. Ảnh chụp ghi sau khi chạy migration
    /// này sẽ mang giá trị 2 do mã đặt (xem WeaknessSnapshotScale.Current).
    ///
    /// Đã loại phương án quy đổi ảnh cũ sang thang mới ngay trong migration: muốn trừ may rủi
    /// phải biết mỗi chủ đề gồm những câu nào và mỗi câu mấy phương án, mà ảnh chụp chỉ lưu
    /// đúng một con số mỗi chủ đề. Mọi phép quy đổi đều phải bịa ra số phương án trung bình —
    /// tức là ghi dữ liệu bịa vào cơ sở dữ liệu, không thể hoàn tác.
    ///
    /// ⚠️ Viết TAY (hộp cát không chạy được dotnet ef); Designer và snapshot sửa cùng lúc.
    /// </summary>
    public partial class SnapshotScaleVersion : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "ScaleVersion",
                table: "WeaknessSnapshots",
                type: "int",
                nullable: false,
                defaultValue: 0);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(name: "ScaleVersion", table: "WeaknessSnapshots");
        }
    }
}
