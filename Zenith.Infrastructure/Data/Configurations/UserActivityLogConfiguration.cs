using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Zenith.Domain.Entities;

namespace Zenith.Infrastructure.Data.Configurations;

/// <summary>
/// 🆕 (2026-09-07, đợt 7) Chỉ mục (UserId, Timestamp) cho bảng nhật ký hoạt động.
///
/// ━━ VÌ SAO CẦN, DÙ ĐÃ CÓ CHỈ MỤC TRÊN UserId ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// EF tự tạo chỉ mục một cột trên khoá ngoại UserId. Nhưng cả BỐN truy vấn nặng nhất trên
/// bảng này đều lọc theo UserId RỒI so sánh hoặc sắp xếp theo Timestamp:
///   • GetRecentAsync        — WHERE UserId = @u ORDER BY Timestamp DESC
///   • GetDailyActivityAsync — WHERE UserId = @u AND Timestamp >= @s
///   • CountRecentAsync      — WHERE UserId = @u AND Timestamp >= @s
///   • GetBestStudyHourAsync — WHERE UserId = @u
/// Với chỉ mục một cột, SQL Server tìm được đúng người dùng nhưng phải ĐỌC HẾT các dòng của
/// người đó rồi mới lọc/sắp — và bảng này phình theo từng lượt chat, từng thẻ ôn, từng bài
/// nộp. Thêm Timestamp vào chỉ mục biến phần đó thành một phép tìm theo khoảng, và phép
/// ORDER BY ... DESC biến mất khỏi kế hoạch vì dữ liệu đã sẵn thứ tự.
///
/// Hai truy vấn đầu nằm trên đường dựng Bảng điều khiển — trang ĐẦU TIÊN người dùng thấy
/// sau khi đăng nhập. Đó là lý do chỉ mục này đáng một migration riêng.
///
/// 🔧 (2026-10-25, đợt 29) SỬA MỘT CÂU NÓI SAI ở đây. Bản cũ viết "KHÔNG bỏ chỉ mục UserId cũ: EF vẫn
/// cần nó cho ràng buộc khoá ngoại". Sai: khi đã có một chỉ mục BẮT ĐẦU bằng cột khoá ngoại, EF coi chỉ
/// mục đó là đủ cho khoá ngoại và KHÔNG tạo chỉ mục một cột nữa. Snapshot viết tay vẫn giữ IX_..._UserId
/// suốt từ đợt 7, nên `dotnet ef migrations has-pending-model-changes` (chạy thật lần đầu ngày 25/10) báo
/// mô hình lệch snapshot. Chỉ mục một cột đó cũng THỪA thật: mọi truy vấn "WHERE UserId = @u" đều dùng được
/// chỉ mục (UserId, Timestamp) vì UserId là cột đầu; giữ nó chỉ làm mỗi lần ghi nhật ký tốn thêm một chỉ
/// mục. Migration 20261025…_DropRedundantActivityLogIndex (do `dotnet ef` sinh, không viết tay) gỡ nó.
///
/// ━━ CHỈ MỤC NÀY KHÔNG LÀM ĐƯỢC GÌ (🔧 2026-09-07, vòng rà đợt 7) ━━━━━━━━━━━━━━━━━━━━━
/// Bản chú thích đầu nói quá. Ghi lại cho đúng, vì hội đồng sẽ hỏi và một lời khẳng định
/// sai về hiệu năng còn tệ hơn không nói gì:
///
///   ① Phép lọc theo TIỀN TỐ hành động (Action LIKE 'SubmitQuiz%' OR …, xem
///      PredicateStartsWith) KHÔNG dùng được chỉ mục này. Action đang là nvarchar(max) nên
///      SQL Server không cho đưa vào khoá chỉ mục; mọi dòng của người dùng vẫn phải đọc lên
///      rồi so chuỗi. Chỉ mục chỉ thu hẹp được tới "các dòng của ĐÚNG người này".
///   ② Với StudyStreak, tham số mốc thời gian là DateTime.MinValue (cố ý — chuỗi ngày DÀI
///      NHẤT phải xét cả lịch sử, xem StudyStreak.Build), nên vế Timestamp không chặn
///      khoảng nào. Cái còn lại là thứ tự sẵn có, giúp bỏ được phép sắp xếp.
///
/// Muốn ① thật sự hưởng lợi thì phải đặt HasMaxLength cho Action rồi thêm nó vào phần
/// INCLUDE của chỉ mục. Đó là một thay đổi KIỂU CỘT trên bảng đã có dữ liệu, cần một
/// migration riêng có kiểm độ dài trước khi ALTER — cố ý để lại cho giai đoạn sau chứ không
/// nhét vào cùng migration thêm chỉ mục này.
/// </summary>
public class UserActivityLogConfiguration : IEntityTypeConfiguration<UserActivityLog>
{
    public void Configure(EntityTypeBuilder<UserActivityLog> builder)
    {
        builder.HasIndex(x => new { x.UserId, x.Timestamp });
    }
}
