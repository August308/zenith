namespace Zenith.Web.Models;

/// <summary>🆕 (2026-09-11, đợt 9) Dữ liệu cho trang Lịch học (Views/Reminder/Index.cshtml).</summary>
public class ReminderPageViewModel
{
    /// <param name="DueLocal">Đã đổi sang giờ Việt Nam — view KHÔNG tự đổi múi giờ lần nữa.</param>
    public sealed record Row(Guid Id, string Title, string Kind, string Url, DateTime DueLocal, int Repeat, string? Note, bool IsDue);

    public List<Row> Reminders { get; set; } = new();
    public List<(Guid Id, string Title)> Documents { get; set; } = new();
    public List<(Guid Id, string Title)> Quizzes { get; set; } = new();
    public string PrefillKind { get; set; } = "flashcards";
    public Guid? PrefillTargetId { get; set; }
    public DateTime SuggestedLocal { get; set; }

    /// <summary>🆕 (2026-09-13, đợt 12) Đề nghị lịch ôn do hệ thống dựng — xem PlanSuggester.</summary>
    public List<Zenith.Application.Features.Reminders.PlanSuggester.Suggestion> Suggestions { get; set; } = new();
}

/// <summary>
/// 🆕 (2026-09-15, đợt 14) Dữ liệu cho trang Lịch ôn thi (Views/Reminder/Exam.cshtml).
/// </summary>
public class ExamPlanViewModel
{
    /// <summary>Ngày thi người dùng đã nhập (giờ VN). Null = chưa xem trước lần nào.</summary>
    public DateTime? ExamDate { get; set; }

    /// <summary>Quiz dùng cho các buổi luyện đề. Null ⇒ buổi luyện đề trỏ về trang quiz chung.</summary>
    public Guid? QuizId { get; set; }

    public List<(Guid Id, string Title)> Quizzes { get; set; } = new();

    /// <summary>Kết quả xếp lịch. Null khi mới mở trang (chưa bấm Xem trước).</summary>
    public Zenith.Application.Features.Reminders.ExamCountdown.Plan? Plan { get; set; }

    /// <summary>Số lời nhắc đang chờ — hiện cho người dùng biết còn bao nhiêu chỗ.</summary>
    public int ActiveReminders { get; set; }
}

/// <summary>🆕 (2026-09-11, đợt 9) Form tạo lịch học. Giờ nhận ở dạng giờ Việt Nam (ô datetime-local).</summary>
public class ReminderFormModel
{
    public string? Kind { get; set; }
    public Guid? TargetId { get; set; }
    public string? Title { get; set; }
    public DateTime DueLocal { get; set; }
    public int Repeat { get; set; }
    public string? Note { get; set; }
}
