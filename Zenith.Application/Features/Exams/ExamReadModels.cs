using Zenith.Domain.Entities;
using Zenith.Domain.Enums;

namespace Zenith.Application.Features.Exams;

// 🆕 (2026-11-23, đợt 43) Bản ĐỌC của đề thi / ca thi / bài làm cho view.
//
// View trước đây nhận thẳng entity (ExamPaper, ExamSession, ExamSubmission, ExamPaperItem). Hai rủi ro cụ thể:
//  • ExamSession.AccessCode — mã vào thi — nằm sẵn trong Model của các trang SINH VIÊN (sảnh chờ, danh sách ca);
//  • ExamSubmission.AnswersJson và RowVersion đi theo mọi trang có bài làm.
// Hôm nay không view nào in chúng ra, nhưng an toàn đang dựa vào việc không ai viết sai một dòng Razor. Tách bản
// đọc thì "trang này được thấy gì" nằm ngay ở kiểu dữ liệu. Tên trường giữ như entity để view không phải đổi.

/// <summary>Đề thi (trang quản trị).</summary>
public sealed record ExamPaperInfo(Guid Id, Guid OwnerId, Guid? CourseId, string Title, string? Subject, int DurationMinutes,
    int VersionCount, bool ShuffleQuestions, bool ShuffleOptions, DateTime CreatedAt)
{
    public static ExamPaperInfo From(ExamPaper p) => new(p.Id, p.OwnerId, p.CourseId, p.Title, p.Subject, p.DurationMinutes,
        p.VersionCount, p.ShuffleQuestions, p.ShuffleOptions, p.CreatedAt);
}

/// <summary>Một câu của đề gốc (trang quản trị — giảng viên được thấy đáp án).</summary>
public sealed record ExamItemInfo(Guid Id, int OrderIndex, Guid? BankQuestionId, string Topic, int Level, QuestionType Type,
    string Content, string OptionsJson, string CorrectAnswer, string? Explanation, bool FixedOptionOrder, double Points)
{
    public static ExamItemInfo From(ExamPaperItem i) => new(i.Id, i.OrderIndex, i.BankQuestionId, i.Topic, i.Level, i.Type,
        i.Content, i.OptionsJson, i.CorrectAnswer, i.Explanation, i.FixedOptionOrder, i.Points);
}

/// <summary>Ca thi phía SINH VIÊN — cố ý KHÔNG có mã vào thi.</summary>
public sealed record ExamSessionInfo(Guid Id, string Title, DateTime OpensAt, DateTime ClosesAt, int DurationMinutes,
    bool ShowResultImmediately, bool IsCancelled)
{
    public static ExamSessionInfo From(ExamSession s) => new(s.Id, s.Title, s.OpensAt, s.ClosesAt, s.DurationMinutes,
        s.ShowResultImmediately, s.IsCancelled);
}

/// <summary>Ca thi phía GIẢNG VIÊN — có mã vào thi để đọc cho phòng thi.</summary>
public sealed record ExamSessionAdminInfo(Guid Id, Guid ExamPaperId, Guid? CourseId, string Title, string AccessCode,
    DateTime OpensAt, DateTime ClosesAt, int DurationMinutes, bool ShowResultImmediately, bool IsCancelled)
{
    public static ExamSessionAdminInfo From(ExamSession s) => new(s.Id, s.ExamPaperId, s.CourseId, s.Title, s.AccessCode,
        s.OpensAt, s.ClosesAt, s.DurationMinutes, s.ShowResultImmediately, s.IsCancelled);
}

/// <summary>Bài làm — không mang câu trả lời thô (AnswersJson) hay dấu phiên bản dòng.</summary>
public sealed record ExamSubmissionInfo(Guid Id, int VersionNo, DateTime StartedAt, DateTime? SubmittedAt, double Score,
    int CorrectCount, int TotalCount, bool AutoSubmitted)
{
    public static ExamSubmissionInfo From(ExamSubmission b) => new(b.Id, b.VersionNo, b.StartedAt, b.SubmittedAt, b.Score,
        b.CorrectCount, b.TotalCount, b.AutoSubmitted);
}

/// <summary>Câu trong ngân hàng (trang quản trị ngân hàng — giảng viên được thấy đáp án).</summary>
public sealed record BankQuestionInfo(Guid Id, string Topic, int Level, QuestionType Type, string Content, string OptionsJson,
    string CorrectAnswer, bool FixedOptionOrder, string Status, Guid? SourceQuestionId)
{
    public static BankQuestionInfo From(BankQuestion q) => new(q.Id, q.Topic, q.Level, q.Type, q.Content, q.OptionsJson,
        q.CorrectAnswer, q.FixedOptionOrder, q.Status, q.SourceQuestionId);
}
