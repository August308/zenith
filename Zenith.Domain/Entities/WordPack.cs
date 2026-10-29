using Zenith.Domain.Common;

namespace Zenith.Domain.Entities;

/// <summary>
/// 🆕 (2026-09-29, đợt 20) Một BỘ THẺ để chơi game "Bắn Chữ".
///
/// ━━ VÌ SAO LÀ MỘT BẢNG RIÊNG, KHÔNG DÙNG LẠI Flashcard ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Nhìn thoáng thì thẻ chơi game giống flashcard: đều là cặp (mặt trước, mặt sau). Nhưng hai
/// thứ này có ĐIỀU KIỆN SỐNG khác nhau:
///   • Flashcard thuộc về LỊCH ÔN của một người — nó mang Stability/Difficulty/NextReviewAt, và
///     xoá một flashcard là xoá tiến độ ôn tập.
///   • Thẻ chơi game phải có đáp án NGẮN (≤ 20 ký tự, xem WordShooterRules.MaxAnswerChars) để
///     gõ kịp lúc vật thể đang rơi. Phần lớn flashcard KHÔNG thoả điều kiện đó — mặt sau của
///     flashcard thường là một định nghĩa dài.
///
/// Nếu nhồi cả hai vào bảng Flashcards thì mỗi truy vấn lịch ôn phải thêm điều kiện "không phải
/// thẻ game", và mỗi lần sinh bộ game sẽ bơm hàng chục dòng rác vào lịch ôn của người học —
/// triệu chứng nhìn thấy: mở trang Flashcard thấy 60 thẻ lạ đến hạn mà mình chưa từng tạo.
///
/// Đã loại phương án "thêm cột IsGameCard vào Flashcard" đúng vì lý do đó.
///
/// ━━ NGƯỢC LẠI THÌ NỐI VỚI FSRS Ở ĐÂU ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Cuối ván, thẻ bắn trượt được người chơi CHỌN để ôn lại sẽ tạo/ghi nhận một Flashcard thật
/// qua đường FSRS đang có. Nghĩa là bảng này là nguồn NỘI DUNG CHƠI, còn lịch ôn vẫn chỉ có
/// MỘT nguồn sự thật duy nhất là bảng Flashcards. Hai hệ thống ôn tập song song sẽ lệch nhau
/// trong vòng một tuần và không có cách nào biết bên nào đúng.
/// </summary>
public class WordPack : BaseEntity
{
    public Guid UserId { get; set; }

    /// <summary>Tài liệu nguồn. Nullable để sau này còn chỗ cho bộ nhập tay hoặc bộ mẫu.</summary>
    public Guid? DocumentId { get; set; }

    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// Yêu cầu người dùng gõ khi nhờ AI sinh bộ (ví dụ "chỉ thuật ngữ mạng máy tính").
    ///
    /// Lưu lại chứ không bỏ đi, vì nó là lời giải thích duy nhất cho câu hỏi "vì sao bộ này có
    /// những thẻ như vậy" khi người học mở lại bộ sau hai tuần.
    /// </summary>
    public string? Request { get; set; }

    /// <summary>
    /// Số thẻ AI sinh ra TRƯỚC khi lọc. Giữ lại để nói thật với người dùng: "trích được 12 thẻ
    /// chơi được trên 40 khái niệm". Không có con số này thì bộ 12 thẻ trông như AI làm việc kém,
    /// trong khi thật ra 28 thẻ kia bị loại vì đáp án quá dài để chơi.
    /// </summary>
    public int RawCount { get; set; }

    /// <summary>Bộ bị ẩn thay vì xoá cứng, để ván chơi cũ còn chỗ trỏ về.</summary>
    public bool IsActive { get; set; } = true;

    public ICollection<WordPackItem> Items { get; set; } = new List<WordPackItem>();
}
