using Zenith.Application.Features.Courses;

namespace Zenith.Web.Models;

/// <summary>🆕 (2026-09-12, đợt 10) Một thẻ khoá học — dùng chung cho danh mục của sinh viên và danh sách của Admin.</summary>
public record CourseCardVm(Guid Id, string Title, string? Description, bool IsPublished,
    int DocumentCount, int PublishedQuizCount, int DraftQuizCount, int StudentCount, bool IsEnrolled,
    // 🆕 (2026-09-13, đợt 11) Số quiz người xem ĐÃ LÀM trong khoá — nguồn của thanh tiến độ.
    // Đặt ở đây thay vì tính trong view: view không được phép chạm cơ sở dữ liệu, và cùng con
    // số này còn dùng cho câu "Học tiếp" ở trang khoá.
    int DoneQuizCount = 0);

/// <summary>🆕 (2026-09-12, đợt 10) Trang soạn một khoá (Admin).</summary>
// 🔧 (2026-11-23, đợt 43) Ba mô hình dưới đây nhận bản ĐỌC (CourseInfo, CourseDocumentInfo, CourseQuizInfo,
// CourseStudentInfo) thay cho entity — xem CourseReadModels.cs.
public class CourseManageVm
{
    public CourseInfo Course { get; set; } = null!;
    public List<CourseDocumentInfo> Documents { get; set; } = new();
    public List<CourseQuizInfo> Quizzes { get; set; } = new();
    public List<CourseDocumentInfo> MyFreeDocuments { get; set; } = new();
    public List<CourseQuizInfo> MyFreeQuizzes { get; set; } = new();
    public List<CourseStudentInfo> Students { get; set; } = new();
}

/// <summary>🆕 (2026-09-12, đợt 10) Trang một khoá phía sinh viên.</summary>
public class CourseDetailVm
{
    public CourseInfo Course { get; set; } = null!;
    public bool IsEnrolled { get; set; }
    public bool IsAdmin { get; set; }
    public List<CourseDocumentInfo> Documents { get; set; } = new();
    public List<(CourseQuizInfo Quiz, int? BestScore, int Attempts)> Quizzes { get; set; } = new();
    public int StudentCount { get; set; }

    /// <summary>🆕 (2026-09-13, đợt 12) Đề thi cuối khoá (nếu Admin đã tạo) + bảng xếp hạng của nó.</summary>
    public CourseQuizInfo? FinalExam { get; set; }
    public List<Zenith.Application.Features.Courses.CourseExamRules.Row> Leaderboard { get; set; } = new();
    public int? MyRank { get; set; }
}

/// <summary>🆕 (2026-09-12, đợt 10) Bảng giám sát của Admin (/admin).</summary>
public class AdminMonitorVm
{
    public List<CourseInfo> Courses { get; set; } = new();
    public CourseInfo? Selected { get; set; }
    public List<QuizRow> Quizzes { get; set; } = new();
    public List<StudentRow> Students { get; set; } = new();
    public List<AlertRow> RecentAlerts { get; set; } = new();
    public int TotalStudents { get; set; }
    public int ActiveStudents { get; set; }
    public int AbsentStudents { get; set; }
    public double? CourseAverage { get; set; }

    public record QuizRow(Guid Id, string Title, bool IsPublished, int Attempts, int Students, double? AverageBest);
    public record StudentRow(Guid Id, string Name, string Email, DateTime? LastActiveUtc,
        Zenith.Application.Features.Admin.MonitorRules.Attendance Attendance, int ActiveDays7,
        int QuizzesDone, int QuizzesTotal, double? AverageBest,
        List<Zenith.Application.Common.DTOs.Analysis.TopicStatDto> WeakTopics, int UnreadAlerts);
    public record AlertRow(Guid Id, string ToName, string Title, DateTime CreatedAtUtc, DateTime? ReadAtUtc);
}
