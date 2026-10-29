using Zenith.Domain.Common;
using Zenith.Domain.Enums;

namespace Zenith.Domain.Entities;

/// <summary>
/// Flashcard ôn tập.
/// 🆕 Zenith hoàn toàn — EduRAG không có flashcard.
///
/// 🔧 (2026-09-01) NÂNG CẤP SM-2 → FSRS v5 THẬT.
/// Trước đây chú thích ở đây ghi "FSRS v5" nhưng mã bên trong là SM-2 (thuật toán năm 1987).
/// Giờ 5 cột trạng thái bên dưới là trạng thái THẬT của mô hình FSRS; toàn bộ công thức nằm
/// trong FsrsScheduler.cs (hàm thuần, có unit test).
///
/// Ba cột cũ (Interval / Repetitions / EaseFactor) GIỮ LẠI, không xoá, vì:
///   • Interval vẫn là số ngày đến lần ôn kế — giao diện đang hiển thị, vẫn đúng nghĩa.
///   • Repetitions vẫn là số lần ôn liên tiếp thành công — FSRS cũng dùng khái niệm này.
///   • EaseFactor giữ để KHÔNG mất dữ liệu của thẻ cũ: khi một thẻ cũ được ôn lần đầu sau khi
///     nâng cấp, FsrsScheduler.FromLegacySm2 dùng chính EaseFactor + Interval cũ để suy ra
///     (Stability, Difficulty) tương đương, nên người học không bị reset tiến độ về 0.
///     Sau lần ôn đó EaseFactor không còn tham gia tính lịch nữa.
/// </summary>
public class Flashcard : BaseEntity
{
    public Guid UserId { get; set; }
    public Guid? DocumentId { get; set; }                            // Nguồn tài liệu, nullable
    public string Front { get; set; } = string.Empty;               // Thuật ngữ / câu hỏi
    public string Back { get; set; } = string.Empty;                // Định nghĩa / câu trả lời

    // ── Lịch ôn (dùng chung cho cả 2 thuật toán) ─────────────────────────────────────────
    public DateTime NextReviewAt { get; set; } = DateTime.UtcNow;  // Lịch ôn tiếp theo
    public int Interval { get; set; } = 1;                          // Số ngày đến lần ôn kế
    public int Repetitions { get; set; } = 0;                       // Số lần ôn liên tiếp thành công

    // ── Di sản SM-2, chỉ còn dùng để quy đổi thẻ cũ sang FSRS (xem chú thích lớp) ────────
    public double EaseFactor { get; set; } = 2.5;

    // ── 🆕 (2026-09-01) Trạng thái FSRS v5 thật ──────────────────────────────────────────

    /// <summary>
    /// S — độ bền trí nhớ, tính bằng NGÀY: sau ngần này ngày thì xác suất còn nhớ tụt về 90%.
    /// 0 = thẻ chưa từng ôn theo FSRS.
    /// </summary>
    public double Stability { get; set; } = 0;

    /// <summary>D — độ khó nội tại của thẻ, thang 1 (dễ nhất) → 10 (khó nhất). 0 = chưa xác định.</summary>
    public double Difficulty { get; set; } = 0;

    /// <summary>Trạng thái vòng đời FSRS: Mới / Đang học / Đang ôn / Học lại sau khi quên.</summary>
    public FsrsState State { get; set; } = FsrsState.New;

    /// <summary>
    /// Mốc ôn gần nhất. FSRS BẮT BUỘC phải biết mốc này: xác suất còn nhớ R phụ thuộc số ngày
    /// đã trôi qua kể từ lần ôn trước, và chính R quyết định độ bền tăng bao nhiêu.
    /// SM-2 không cần cột này — cũng vì thế SM-2 không phân biệt được ôn đúng hạn với ôn trễ.
    /// </summary>
    public DateTime? LastReviewAt { get; set; }

    /// <summary>Số lần đã QUÊN thẻ này (bấm "Quên"). Dùng để lọc ra "thẻ khó nhất" cho người học.</summary>
    public int Lapses { get; set; } = 0;

    // Navigation
    public User User { get; set; } = null!;
    public Document? Document { get; set; }
}
