using Zenith.Application.Features.Exams;
using Zenith.Domain.Entities;

namespace Zenith.Web.Models;

// 🆕 (2026-10-08, đợt 24) Mô hình cho các màn của hệ thống ra đề: ngân hàng câu hỏi, đề thi, ca thi.

/// <summary>Một "phạm vi" ngân hàng: ngân hàng riêng của người soạn (Id rỗng) hoặc ngân hàng của một khoá học.</summary>
public sealed record BankScopeOption(Guid? CourseId, string Label);

public class BankIndexViewModel
{
    public List<BankScopeOption> Scopes { get; set; } = new();
    public Guid? CourseId { get; set; }
    public string ScopeLabel { get; set; } = string.Empty;

    public List<BankQuestion> Questions { get; set; } = new();
    public int TotalMatching { get; set; }
    public int Page { get; set; } = 1;
    public int TotalPages { get; set; } = 1;

    // Bộ lọc đang áp
    public string? FilterTopic { get; set; }
    public int? FilterLevel { get; set; }
    public string? FilterStatus { get; set; }
    public string? Search { get; set; }

    public List<string> Topics { get; set; } = new();
    public int DraftCount { get; set; }
    public int ApprovedCount { get; set; }
    public int RetiredCount { get; set; }

    /// <summary>Số câu ĐÃ DUYỆT theo ô (chủ đề × mức độ) — bảng tổng quan kho. Khoá: ExamBlueprint.CellKey.</summary>
    public Dictionary<string, int> Availability { get; set; } = new();

    /// <summary>Quiz có thể nhập câu hỏi vào ngân hàng: (mã, tiêu đề, số câu).</summary>
    public List<(Guid Id, string Title, int Count)> ImportableQuizzes { get; set; } = new();

    public string QueryFor(int page)
    {
        var q = new List<string>();
        if (CourseId.HasValue) q.Add("courseId=" + CourseId.Value);
        if (!string.IsNullOrWhiteSpace(FilterTopic)) q.Add("topic=" + Uri.EscapeDataString(FilterTopic));
        if (FilterLevel.HasValue) q.Add("level=" + FilterLevel.Value);
        if (!string.IsNullOrWhiteSpace(FilterStatus)) q.Add("status=" + Uri.EscapeDataString(FilterStatus));
        if (!string.IsNullOrWhiteSpace(Search)) q.Add("q=" + Uri.EscapeDataString(Search));
        if (page > 1) q.Add("page=" + page);
        return q.Count == 0 ? "/admin/bank" : "/admin/bank?" + string.Join("&", q);
    }
}

public class BankEditViewModel
{
    public Guid? Id { get; set; }
    public Guid? CourseId { get; set; }
    public string ScopeLabel { get; set; } = string.Empty;

    public int Type { get; set; }
    public string Content { get; set; } = string.Empty;
    public List<string> Options { get; set; } = new();
    public int CorrectIndex { get; set; } = -1;
    public string CorrectAnswer { get; set; } = string.Empty;
    public string Topic { get; set; } = BankRules.DefaultTopic;
    public int Level { get; set; } = 1;
    public string? Explanation { get; set; }
    public bool FixedOptionOrder { get; set; }
    public string Status { get; set; } = BankQuestionStatus.Draft;

    public List<string> KnownTopics { get; set; } = new();
    public List<string> Errors { get; set; } = new();
}

public class ExamIndexViewModel
{
    public sealed record PaperRow(ExamPaper Paper, int QuestionCount, int SessionCount, string ScopeLabel);
    public List<PaperRow> Papers { get; set; } = new();
    public List<BankScopeOption> Scopes { get; set; } = new();
}

public class ExamNewViewModel
{
    public Guid? CourseId { get; set; }
    public string ScopeLabel { get; set; } = string.Empty;
    public List<BankScopeOption> Scopes { get; set; } = new();

    /// <summary>Các chủ đề có câu đã duyệt trong phạm vi, theo thứ tự chữ cái.</summary>
    public List<string> Topics { get; set; } = new();
    public Dictionary<string, int> Availability { get; set; } = new();
    public int ApprovedTotal { get; set; }

    // 🆕 (đợt 24 — soát lỗi) Giá trị ĐÃ NHẬP, để khi tạo đề bị từ chối (kho thiếu câu, tên quá ngắn…)
    // trang hiện lại đúng ma trận người dùng vừa điền. Bản đầu chuyển hướng về trang trống: điền 40 ô
    // rồi mất sạch vì một ô xin quá 1 câu.
    public string? Title { get; set; }
    public string? Subject { get; set; }
    public int DurationMinutes { get; set; } = 45;
    public int VersionCount { get; set; } = 4;
    public bool ShuffleQuestions { get; set; } = true;
    public bool ShuffleOptions { get; set; } = true;
    /// <summary>ExamBlueprint.CellKey → số câu đã nhập.</summary>
    public Dictionary<string, int> Counts { get; set; } = new();
    /// <summary>Điểm mỗi câu theo mức 1…4.</summary>
    public double[] Points { get; set; } = new double[] { 1, 1, 1, 1 };
    public string? Error { get; set; }
}

public class ExamDetailViewModel
{
    public ExamPaper Paper { get; set; } = null!;
    public string ScopeLabel { get; set; } = string.Empty;
    public List<ExamPaperItem> Items { get; set; } = new();
    public List<ExamBlueprint.Row> Blueprint { get; set; } = new();
    public Dictionary<int, double> LevelShare { get; set; } = new();
    public List<string> VersionCodes { get; set; } = new();

    public sealed record SessionRow(ExamSession Session, ExamSessionRules.SessionState State, int Started, int Submitted);
    public List<SessionRow> Sessions { get; set; } = new();

    /// <summary>Đã có người làm bài ⇒ không được đổi câu hỏi, cách trộn, hay giảm số mã đề.</summary>
    public bool IsLocked { get; set; }
    public List<BankScopeOption> Scopes { get; set; } = new();
    public DateTime NowLocal { get; set; }
}

public class ExamPrintViewModel
{
    public List<ExamPrintModel.PrintPaper> Papers { get; set; } = new();
    public List<ExamPrintModel.KeyRow> Key { get; set; } = new();
    public bool ShowKey { get; set; }
    public Guid PaperId { get; set; }
}

public class ExamSessionViewModel
{
    public ExamSession Session { get; set; } = null!;
    public ExamPaper Paper { get; set; } = null!;
    public ExamSessionRules.SessionState State { get; set; }
    public string? CourseTitle { get; set; }

    public sealed record SubmissionRow(ExamSubmission Submission, string FullName, string Email, string Code);
    public List<SubmissionRow> Rows { get; set; } = new();
    public int QuestionCount { get; set; }
}

public class ExamAnalysisViewModel
{
    public ExamSession Session { get; set; } = null!;
    public ExamPaper Paper { get; set; } = null!;
    public ItemAnalysis.Report Report { get; set; } = null!;
    public List<ExamPaperItem> Items { get; set; } = new();

    /// <summary>Câu ngân hàng nào (theo mã) đã bị ngừng dùng — để nút "Ngừng dùng" không hiện lại.</summary>
    public HashSet<Guid> RetiredBankIds { get; set; } = new();
}

// ── phía sinh viên ──────────────────────────────────────────────────────────────────────────────

public class ExamStudentIndexViewModel
{
    public sealed record Row(ExamSession Session, ExamSessionRules.SessionState State, string? CourseTitle, ExamSubmission? Mine);
    public List<Row> Sessions { get; set; } = new();
}

public class ExamLobbyViewModel
{
    public ExamSession Session { get; set; } = null!;
    public ExamSessionRules.SessionState State { get; set; }
    public string? CourseTitle { get; set; }
    public int QuestionCount { get; set; }
    public ExamSubmission? Mine { get; set; }
}

public class ExamTakeViewModel
{
    public ExamSubmission Submission { get; set; } = null!;
    public ExamSession Session { get; set; } = null!;
    public ExamPrintModel.PrintPaper Paper { get; set; } = null!;
    public Dictionary<Guid, string> Answers { get; set; } = new();
    public int RemainingSeconds { get; set; }
}

public class ExamResultViewModel
{
    public ExamSubmission Submission { get; set; } = null!;
    public ExamSession Session { get; set; } = null!;
    public bool CanSeeResult { get; set; }
    public ExamPrintModel.PrintPaper? Paper { get; set; }
    public Dictionary<Guid, ExamGrading.ItemResult> ByItem { get; set; } = new();
    public Dictionary<Guid, string?> Explanations { get; set; } = new();
}
