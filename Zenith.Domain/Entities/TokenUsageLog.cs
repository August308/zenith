using Zenith.Domain.Common;

namespace Zenith.Domain.Entities;

/// <summary>
/// 🆕 (2026-12-17, đợt 55) Nhật ký MỘT lượt gọi mô hình đã tính token: bao nhiêu token, vào chức năng nào, lấy từ miễn
/// phí hay từ token nạp. <see cref="BaseEntity.CreatedAt"/> là thời điểm của lượt gọi.
///
/// Bảng riêng chứ không nhét vào UserActivityLogs: bảng đó được đếm ở nhiều nơi (chuỗi ngày học, giờ học hiệu quả,
/// hoạt động gần đây) và một câu hỏi chat sinh ra 2–3 lượt gọi mô hình — ghi vào đó là làm sai mọi con số kia.
/// </summary>
public class TokenUsageLog : BaseEntity
{
    public Guid UserId { get; set; }

    /// <summary>Mã chức năng (tên controller, hoặc "DocumentProcessing" cho việc nền) — nhãn tiếng Việt ở TokenCatalog.</summary>
    public string Feature { get; set; } = string.Empty;

    public int PromptTokens { get; set; }
    public int CompletionTokens { get; set; }
    public int TotalTokens { get; set; }

    public int FromFree { get; set; }
    public int FromPaid { get; set; }

    /// <summary>true ⇒ nhà cung cấp không báo số token (luồng bị ngắt…), con số là ước lượng theo số ký tự.</summary>
    public bool Estimated { get; set; }
}
