using Zenith.Domain.Common;

namespace Zenith.Domain.Entities;

/// <summary>
/// 🆕 (2026-09-29, đợt 20) Một THẺ trong bộ: cặp GỢI NHẮC → ĐÁP ÁN NGẮN.
///
/// ━━ VÌ SAO KHÔNG ĐẶT TÊN LÀ "Word" / "Vocabulary" ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Vì cơ chế game không giới hạn ở từ vựng. "Hiệp định Genève → 1954", "ký hiệu θ → năng lực",
/// "độ phức tạp quicksort → n log n" đều rơi vào đúng khuôn (gợi nhắc, đáp án ngắn). Đặt tên là
/// từ vựng thì mỗi loại tài liệu mới sẽ đòi thêm một bảng và một chế độ chơi riêng.
/// Xem chú thích đầu WordShooterRules để biết đầy đủ lập luận.
/// </summary>
public class WordPackItem : BaseEntity
{
    public Guid WordPackId { get; set; }
    public WordPack? WordPack { get; set; }

    /// <summary>
    /// Phần HIỆN Ở ĐỈNH màn hình — thường là nghĩa tiếng Việt hoặc câu mô tả.
    /// Ngôn ngữ không bị ràng buộc: tuỳ tài liệu người dùng gửi lên.
    /// </summary>
    public string Prompt { get; set; } = string.Empty;

    /// <summary>
    /// Phần người chơi phải GÕ. Bị ràng buộc ≤ WordShooterRules.MaxAnswerChars ký tự ngay từ lúc
    /// trích — xem lớp đó để biết vì sao đó là luật cứng chứ không phải con số cho đẹp.
    /// </summary>
    public string Answer { get; set; } = string.Empty;

    /// <summary>
    /// Gợi ý phụ, hiện khi người chơi bí ở thuyền vàng (chế độ tự nhớ đáp án). Nullable vì AI
    /// không luôn sinh được gợi ý có ích, và gợi ý dở còn tệ hơn không có.
    /// </summary>
    public string? Hint { get; set; }

    /// <summary>
    /// Thứ tự AI sinh ra. Giữ lại để bộ mở ra luôn cùng một thứ tự — người học nhớ theo vị trí,
    /// và thứ tự nhảy mỗi lần tải làm họ tưởng bộ bị đổi nội dung.
    /// Thứ tự lúc CHƠI thì trộn riêng, không sửa cột này.
    /// </summary>
    public int OrderIndex { get; set; }
}
