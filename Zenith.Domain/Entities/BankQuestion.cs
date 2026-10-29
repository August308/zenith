using Zenith.Domain.Common;
using Zenith.Domain.Enums;

namespace Zenith.Domain.Entities;

/// <summary>
/// 🆕 (2026-10-08, đợt 24) MỘT CÂU HỎI TRONG NGÂN HÀNG — sống độc lập với mọi bài quiz và mọi đề thi.
///
/// ━━ VÌ SAO KHÔNG DÙNG LUÔN BẢNG Questions ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// <see cref="Question"/> thuộc về đúng một <see cref="Quiz"/> (khoá ngoại bắt buộc, xoá theo quiz) và
/// mang các cột của việc luyện tập: thứ tự trong bài, độ khó hiệu chuẩn. Ra đề cần thứ ngược lại:
/// một kho câu hỏi được duyệt, phân theo CHỦ ĐỀ và MỨC ĐỘ NHẬN THỨC, dùng lại qua nhiều đề.
/// Câu hỏi của quiz đi vào ngân hàng bằng cách SAO CHÉP (BankRules.FromQuizQuestion), không dùng chung
/// dòng — sửa một câu trong ngân hàng không được làm đổi bài luyện tập mà sinh viên đã làm.
///
/// ━━ KHÁC VỚI Question Ở HAI CHỖ ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
///   • Phương án lưu KHÔNG kèm nhãn "A. ", "B. ": nhãn do từng mã đề gán sau khi hoán vị.
///   • <see cref="Level"/> là thang 1–4 (nhận biết · thông hiểu · vận dụng · vận dụng cao) dùng cho ma
///     trận đề, không phải thang 1–3 của quiz thích ứng.
/// </summary>
public class BankQuestion : BaseEntity
{
    public Guid OwnerId { get; set; }

    /// <summary>Ngân hàng của khoá học nào. NULL = ngân hàng riêng của người soạn. Không khoá ngoại (cùng lý do với Documents.CourseId).</summary>
    public Guid? CourseId { get; set; }

    /// <summary>Chủ đề / chương — một trong hai trục của ma trận đề.</summary>
    public string Topic { get; set; } = "Chung";

    /// <summary>Mức độ nhận thức 1–4 — trục còn lại của ma trận đề. Xem BankRules.LevelLabel.</summary>
    public int Level { get; set; } = 1;

    public QuestionType Type { get; set; } = QuestionType.MultipleChoice;
    public string Content { get; set; } = string.Empty;

    /// <summary>JSON mảng chuỗi, KHÔNG kèm nhãn chữ cái. Rỗng với câu điền khuyết.</summary>
    public string OptionsJson { get; set; } = "[]";

    /// <summary>Trắc nghiệm / đúng–sai: nguyên văn phương án đúng. Điền khuyết: các đáp án chấp nhận, ngăn bằng '|'.</summary>
    public string CorrectAnswer { get; set; } = string.Empty;

    public string? Explanation { get; set; }

    /// <summary>
    /// Không hoán vị phương án của câu này khi trộn đề. Bắt buộc với câu có phương án kiểu
    /// "Cả A và B đều đúng" — đảo thứ tự là phương án đó trỏ sai chỗ.
    /// </summary>
    public bool FixedOptionOrder { get; set; }

    /// <summary>Draft · Approved · Retired — xem <see cref="BankQuestionStatus"/>. Chỉ câu Approved được rút vào đề.</summary>
    public string Status { get; set; } = BankQuestionStatus.Draft;

    /// <summary>Câu này được sao từ câu hỏi quiz nào (để không nhập trùng). Không khoá ngoại.</summary>
    public Guid? SourceQuestionId { get; set; }
}

/// <summary>Trạng thái của một câu trong ngân hàng. Chuỗi thay cho enum để đọc được ngay trong CSDL.</summary>
public static class BankQuestionStatus
{
    public const string Draft    = "Draft";      // mới nhập / mới sao từ quiz — chưa ai duyệt
    public const string Approved = "Approved";   // đã duyệt — được rút vào đề
    public const string Retired  = "Retired";    // ngừng dùng (câu hỏng sau phân tích) — giữ lại vì đề cũ đã chụp nó

    public static bool IsKnown(string? status) => status == Draft || status == Approved || status == Retired;
}
