using Zenith.Domain.Common;

namespace Zenith.Domain.Entities;

/// <summary>
/// 🆕 (2026-12-17, đợt 55) VÍ TOKEN của một người dùng: bộ đếm phiên 4 giờ, bộ đếm tuần và số token đã nạp.
///
/// ━━ VÌ SAO KHOÁ CHÍNH CHÍNH LÀ MÃ NGƯỜI DÙNG ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Id của ví = Id của User, không phải một Guid riêng. Hai điều có ngay mà không phải viết thêm dòng nào:
///   • Mỗi người MỘT ví do chính khoá chính bảo đảm — hai lượt AI đầu tiên chạy song song cùng tạo ví thì lượt thứ hai
///     vấp khoá chính thay vì lặng lẽ tạo ví thứ hai (và token nạp chia đôi ra hai ví).
///   • Tra ví bằng GetByIdAsync(userId) — kho chung (BaseRepository) THEO DÕI thực thể trả về từ phép tra theo khoá,
///     nên <see cref="Version"/> giữ đúng giá trị lúc đọc để EF đưa vào mệnh đề WHERE khi ghi.
///
/// ━━ VÌ SAO CÓ VERSION ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Ba yêu cầu AI chạy cùng lúc (câu trả lời + gợi ý câu hỏi tiếp + một bộ thẻ) cùng đọc ví 1.000 token rồi cùng ghi.
/// Không có token đồng thời thì lần ghi sau đè lần ghi trước và hai lượt trở thành miễn phí. Version đổi mỗi lần ghi;
/// ghi bằng Version cũ thì EF không cập nhật dòng nào ⇒ TrySaveChangesAsync trả false ⇒ đọc lại, tính lại, ghi lại.
/// </summary>
public class TokenWallet : BaseEntity
{
    /// <summary>Đọc cho dễ hiểu: mã người dùng chính là <see cref="BaseEntity.Id"/>. Không ánh xạ thành cột.</summary>
    public Guid UserId => Id;

    /// <summary>Token đã nạp còn lại. Không hết hạn, không bao giờ âm (phần vượt của lượt cuối tính vào phiên/tuần).</summary>
    public long PaidBalance { get; set; }

    /// <summary>Lúc phiên hiện tại bắt đầu (UTC) — null khi chưa từng dùng. Phiên hết hạn sau Tokens:WindowHours giờ.</summary>
    public DateTime? WindowStartedAtUtc { get; set; }
    public long WindowUsed { get; set; }

    /// <summary>Đầu tuần (00:00 thứ Hai giờ Việt Nam, lưu UTC) mà <see cref="WeekUsed"/> đang đếm.</summary>
    public DateTime? WeekStartUtc { get; set; }
    public long WeekUsed { get; set; }

    /// <summary>Tổng token đã dùng và đã nạp từ trước tới nay — cho trang quản trị, không tham gia tính toán chặn.</summary>
    public long LifetimeUsed { get; set; }
    public long LifetimePurchased { get; set; }

    /// <summary>Token đồng thời — đổi sang giá trị mới ở MỖI lần ghi.</summary>
    public Guid Version { get; set; } = Guid.NewGuid();
}
