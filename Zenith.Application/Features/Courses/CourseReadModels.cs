using Zenith.Domain.Entities;

namespace Zenith.Application.Features.Courses;

// 🆕 (2026-11-23, đợt 43) Bản ĐỌC của khoá học / tài liệu / quiz / học viên cho các trang khoá học và giám sát.
// View trước đây nhận thẳng entity — Quiz kéo theo Questions (đáp án đúng), User kéo theo PasswordHash và RefreshToken.
// Các record dưới đây chỉ chứa đúng trường các trang đó in ra; tên giữ như entity để view không phải đổi.

public sealed record CourseInfo(Guid Id, string Title, string? Description, bool IsPublished)
{
    public static CourseInfo From(Course c) => new(c.Id, c.Title, c.Description, c.IsPublished);
}

public sealed record CourseDocumentInfo(Guid Id, string Title, string FileType, int TotalChunks)
{
    public static CourseDocumentInfo From(Document d) => new(d.Id, d.Title, d.FileType, d.TotalChunks);
}

public sealed record CourseQuizInfo(Guid Id, string Title, int TotalQuestions, bool IsPublished, int? TimeLimitSeconds)
{
    public static CourseQuizInfo From(Quiz q) => new(q.Id, q.Title, q.TotalQuestions, q.IsPublished, q.TimeLimitSeconds);
}

public sealed record CourseStudentInfo(Guid Id, string FullName, string Email)
{
    public static CourseStudentInfo From(User u) => new(u.Id, u.FullName, u.Email);
}

/// <summary>Một câu ở trang DUYỆT quiz của khoá (Admin) — người duyệt cần thấy đáp án và lời giải để sửa.</summary>
public sealed record QuizReviewQuestion(Guid Id, int OrderIndex, Domain.Enums.QuestionType Type, string Content, string OptionsJson,
    string CorrectAnswer, string? Explanation, string Topic, int DifficultyLevel)
{
    public static QuizReviewQuestion From(Question q) => new(q.Id, q.OrderIndex, q.Type, q.Content, q.OptionsJson,
        q.CorrectAnswer, q.Explanation, q.Topic, q.DifficultyLevel);
}

/// <summary>Trang duyệt quiz của khoá — thay cho entity Quiz + ViewBag.Course (ép kiểu entity trong view).</summary>
public sealed record QuizReviewPage(Guid Id, string Title, bool IsPublished, CourseInfo Course, List<QuizReviewQuestion> Questions)
{
    public static QuizReviewPage From(Quiz q, Course c) => new(q.Id, q.Title, q.IsPublished, CourseInfo.From(c),
        q.Questions.Select(QuizReviewQuestion.From).ToList());
}
