using Zenith.Domain.Common;

namespace Zenith.Domain.Entities;

/// <summary>
/// 🆕 (2026-09-11, đợt 9) LỊCH HỌC người học tự đặt cho một bài học cụ thể.
///
/// ━━ VÌ SAO KHÔNG KHOÁ NGOẠI TỚI TÀI LIỆU / QUIZ ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Một lịch có thể trỏ tới tài liệu, quiz, phiên ôn thẻ, hoặc chỉ là việc tự ghi ("ôn chương 3
/// trước giờ kiểm tra"). Bốn loại đích mà dùng bốn cột khoá ngoại nullable thì bảng đầy cột
/// rỗng, và xoá một quiz sẽ hoặc xoá luôn lịch (CASCADE — người học mất lời nhắc mà không
/// biết) hoặc chặn việc xoá quiz (RESTRICT). Lưu <see cref="TargetKind"/> + <see cref="TargetId"/>
/// + <see cref="Url"/> dựng sẵn thì lịch vẫn sống khi đích bị xoá; bấm vào chỉ ra trang báo
/// "không tìm thấy" như mọi liên kết cũ — một hỏng hóc nhìn thấy được, không phải mất dữ liệu.
///
/// ━━ VÌ SAO LƯU GIỜ UTC ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Người học nhập giờ Việt Nam, nhưng máy chủ có thể chạy ở múi giờ khác (bài học Linux ở
/// VietnamTime). Lưu UTC rồi đổi ở rìa (lúc nhận form, lúc hiển thị) là cách duy nhất để
/// so sánh "đã tới giờ chưa" không bao giờ lệch 7 tiếng.
/// </summary>
public class StudyReminder : BaseEntity
{
    public Guid UserId { get; set; }

    /// <summary>Tên bài học hiển thị trong thông báo, ví dụ "Ôn Cơ sở dữ liệu".</summary>
    public string Title { get; set; } = string.Empty;

    /// <summary>"document" | "quiz" | "flashcards" | "custom" — xem ReminderRules.Kinds.</summary>
    public string TargetKind { get; set; } = "custom";

    public Guid? TargetId { get; set; }

    /// <summary>Đường dẫn nội bộ dựng sẵn lúc tạo (luôn bắt đầu bằng "/").</summary>
    public string Url { get; set; } = "/dashboard";

    /// <summary>Lần học kế tiếp, giờ UTC.</summary>
    public DateTime DueAtUtc { get; set; }

    /// <summary>0 = một lần, 1 = hằng ngày, 2 = hằng tuần — xem ReminderRules.Repeat.</summary>
    public int Repeat { get; set; }

    public string? Note { get; set; }

    /// <summary>Khi lịch MỘT LẦN đã học xong. Lịch lặp không bao giờ "xong" — nó dời sang lần sau.</summary>
    public DateTime? DoneAtUtc { get; set; }

    public User User { get; set; } = null!;
}
