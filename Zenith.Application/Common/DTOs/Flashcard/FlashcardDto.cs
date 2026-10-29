using Zenith.Domain.Enums;

namespace Zenith.Application.Common.DTOs.Flashcard;

public class FlashcardDto
{
    public Guid Id { get; set; }
    public string Front { get; set; } = string.Empty;
    public string Back { get; set; } = string.Empty;
    public DateTime NextReviewAt { get; set; }
    public int Interval { get; set; }
    public double EaseFactor { get; set; }
    public int Repetitions { get; set; }
    public string? DocumentTitle { get; set; }
    /// <summary>
    /// Thẻ đã tới hạn ôn chưa — GIÁ TRỊ ĐƯỢC ĐẶT từ ngoài, không tự tính.
    ///
    /// 🔧 (2026-09-28, đợt 18) Trước đây là `=> NextReviewAt &lt;= DateTime.UtcNow`, tức mỗi lần
    /// đọc thuộc tính là một lần gọi đồng hồ mới. Hai vấn đề:
    ///
    ///  ① Vi phạm luật quan trọng nhất của dự án: quyết định nghiệp vụ không được tự lấy thời
    ///     gian bên trong. GetFlashcardsQuery đã cố tình chốt MỘT mốc `now` cho cả danh sách với
    ///     đúng lý do này, mà thuộc tính này đi vòng qua nó.
    ///  ② Hệ quả thật, dù hiếm: trang Danh sách thẻ đọc thuộc tính này ở hai chỗ — đếm số thẻ cần
    ///     ôn ở đầu trang, rồi gắn nhãn cho từng thẻ. Một thẻ có hạn ôn rơi đúng khoảng giữa hai
    ///     lần đọc sẽ được đếm là "chưa tới hạn" nhưng lại mang nhãn "⏰ Cần ôn" — con số ở đầu
    ///     trang không khớp với số nhãn bên dưới, và không có cách nào tra ra vì sao.
    /// </summary>
    public bool IsDueToday { get; set; }

    // ── 🆕 (2026-09-01) Trạng thái FSRS v5 để hiển thị cho người học ─────────────────────

    /// <summary>Độ bền trí nhớ, tính bằng ngày.</summary>
    public double Stability { get; set; }

    /// <summary>Độ khó nội tại của thẻ, thang 1–10.</summary>
    public double Difficulty { get; set; }

    public FsrsState State { get; set; } = FsrsState.New;
    public DateTime? LastReviewAt { get; set; }
    public int Lapses { get; set; }

    /// <summary>
    /// Xác suất còn nhớ NGAY LÚC truy vấn, giá trị 0–1. Đây là con số mà SM-2 không tính được —
    /// giao diện dùng để hiện "Bạn còn nhớ khoảng 72%".
    /// </summary>
    public double Retrievability { get; set; }

    /// <summary>
    /// Khoảng cách (ngày) mà từng nút trong 4 nút sẽ dẫn tới, theo thứ tự Quên/Khó/Nhớ/Dễ.
    /// Cho phép hiện thẳng "1 ngày · 3 ngày · 8 ngày · 21 ngày" lên nút TRƯỚC khi bấm — thay
    /// cho mấy nhãn "×1.2 / ×EF" vô nghĩa với người học ở bản SM-2 cũ.
    /// </summary>
    public int[] PreviewIntervals { get; set; } = new[] { 1, 1, 1, 1 };

    /// <summary>Nhãn tiếng Việt của trạng thái, để view không phải viết switch-case.</summary>
    public string StateLabel => State switch
    {
        FsrsState.New        => "Thẻ mới",
        FsrsState.Learning   => "Đang học",
        FsrsState.Review     => "Đang ôn",
        FsrsState.Relearning => "Học lại",
        _                    => "Thẻ mới"
    };
}

public class GenerateFlashcardsDto
{
    public Guid DocumentId { get; set; }
    public int Count { get; set; } = 10;   // Số flashcard muốn tạo
}

public class RateFlashcardDto
{
    public Guid FlashcardId { get; set; }
    public int Rating { get; set; }  // 1=Again, 2=Hard, 3=Good, 4=Easy (FSRS v5)
}
