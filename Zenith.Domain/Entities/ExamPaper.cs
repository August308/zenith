using Zenith.Domain.Common;
using Zenith.Domain.Enums;

namespace Zenith.Domain.Entities;

/// <summary>
/// 🆕 (2026-10-08, đợt 24) ĐỀ GỐC — một đề thi đã rút xong câu hỏi từ ngân hàng theo ma trận.
///
/// ━━ MÃ ĐỀ KHÔNG CÓ BẢNG RIÊNG ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Mỗi mã đề (101, 102…) là một HOÁN VỊ của đề gốc, và hoán vị đó được suy ra TẤT ĐỊNH từ
/// (<see cref="Seed"/>, số thứ tự mã đề) — xem ExamShuffler. Không lưu thứ tự từng mã vào CSDL vì:
///   • không có gì để lệch: bảng đáp án in hôm nay và bài chấm tuần sau tính từ cùng một công thức;
///   • đổi số mã đề từ 4 lên 8 không phải ghi thêm dòng nào, và 4 mã đầu giữ nguyên.
/// Cái giá: KHÔNG được đổi thuật toán hoán vị sau khi đã có đề in ra — ExamShuffler ghi rõ điều này.
/// </summary>
public class ExamPaper : BaseEntity
{
    public Guid OwnerId { get; set; }
    public Guid? CourseId { get; set; }

    public string Title { get; set; } = string.Empty;

    /// <summary>Tên môn / học phần in ở đầu đề. Tuỳ chọn.</summary>
    public string? Subject { get; set; }

    public int DurationMinutes { get; set; } = 45;

    /// <summary>Ma trận đã dùng để rút đề (JSON của các dòng ExamBlueprint.Row) — giữ lại để in bảng đặc tả và để rút lại.</summary>
    public string BlueprintJson { get; set; } = "[]";

    /// <summary>Hạt giống của mọi phép ngẫu nhiên trên đề này: rút câu và hoán vị mã đề.</summary>
    public long Seed { get; set; }

    public int VersionCount { get; set; } = 4;
    public bool ShuffleQuestions { get; set; } = true;
    public bool ShuffleOptions { get; set; } = true;

    public ICollection<ExamPaperItem> Items { get; set; } = new List<ExamPaperItem>();
}

/// <summary>
/// 🆕 (2026-10-08, đợt 24) MỘT CÂU TRONG ĐỀ — là BẢN CHỤP của câu hỏi ngân hàng tại lúc rút đề.
///
/// Chép toàn bộ nội dung thay vì trỏ sang BankQuestion: đề đã in, đã thi thì phải đứng yên. Nếu chỉ
/// giữ khoá ngoại, một lần sửa lỗi chính tả trong ngân hàng sẽ làm bảng đáp án cũ và bài làm cũ nói
/// về một câu hỏi khác với câu sinh viên đã đọc — và phân tích sau thi mất nghĩa.
/// <see cref="BankQuestionId"/> chỉ để truy ngược "câu này từ đâu ra" (đánh dấu câu hỏng trong ngân
/// hàng sau khi phân tích); không khoá ngoại, câu gốc bị xoá thì đề vẫn nguyên.
/// </summary>
public class ExamPaperItem : BaseEntity
{
    public Guid ExamPaperId { get; set; }
    public ExamPaper? ExamPaper { get; set; }

    public int OrderIndex { get; set; }
    public Guid? BankQuestionId { get; set; }

    public string Topic { get; set; } = "Chung";
    public int Level { get; set; } = 1;
    public QuestionType Type { get; set; } = QuestionType.MultipleChoice;
    public string Content { get; set; } = string.Empty;
    public string OptionsJson { get; set; } = "[]";
    public string CorrectAnswer { get; set; } = string.Empty;
    public string? Explanation { get; set; }
    public bool FixedOptionOrder { get; set; }

    /// <summary>Điểm thô của câu trước khi quy về thang 10 — xem ExamGrading.</summary>
    public double Points { get; set; } = 1;
}
