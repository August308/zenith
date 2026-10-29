namespace Zenith.Domain.Enums;

/// <summary>
/// 🆕 (2026-09-01) Trạng thái của một thẻ trong vòng đời FSRS v5.
///
/// SM-2 (thuật toán cũ Zenith đang dùng) không có khái niệm này — nó chỉ có một con số
/// Repetitions, nên không phân biệt được "thẻ mới tinh" với "thẻ vừa quên phải học lại".
/// FSRS tách 4 trạng thái vì công thức tính độ bền trí nhớ khác nhau ở từng trạng thái:
/// thẻ mới thì độ bền lấy thẳng từ tham số w[0..3], thẻ đã ôn thì tính theo công thức
/// tăng trưởng, còn thẻ vừa quên thì tính theo công thức "post-lapse" riêng.
/// </summary>
public enum FsrsState
{
    /// <summary>Chưa ôn lần nào.</summary>
    New = 0,

    /// <summary>Đang trong giai đoạn học lần đầu (đã bấm rating ít nhất 1 lần).</summary>
    Learning = 1,

    /// <summary>Đã thuộc, đang trong chu kỳ ôn dài ngày.</summary>
    Review = 2,

    /// <summary>Đã từng thuộc nhưng vừa quên (bấm "Quên") — phải học lại.</summary>
    Relearning = 3
}
