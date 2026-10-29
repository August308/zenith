using Zenith.Domain.Entities;

namespace Zenith.Application.Features.Courses;

/// <summary>
/// 🆕 (2026-09-13, đợt 12) ĐỀ THI CUỐI KHOÁ + BẢNG XẾP HẠNG của một đề.
///
/// ━━ VÌ SAO KHÔNG DÙNG LẠI GenerateMockExamCommand ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Handler đó gom kho câu hỏi theo CHỦ SỞ HỮU (mọi quiz của một người). Đề cuối khoá cần gom
/// theo KHOÁ HỌC, và phải là các quiz Admin ĐÃ DUYỆT — câu hỏi còn trong bản nháp chưa ai đọc
/// lại thì không được phép vào bài thi tính điểm. Hai phép gom khác nhau; phần khó và dễ sai
/// (chọn câu phủ đều chủ đề, cân độ khó, xáo trộn) thì dùng lại NGUYÊN VẸN MockExamRules.
///
/// Phần thuần ở đây chỉ là hai việc: tên đề và bảng xếp hạng. Cả hai đều có test.
/// </summary>
public static class CourseExamRules
{
    public const string TitlePrefix = "Đề thi cuối khoá";

    /// <summary>Số câu mặc định của đề cuối khoá — ít hơn đề thi thử cá nhân vì kho câu của một khoá nhỏ hơn.</summary>
    public const int DefaultQuestions = 20;

    /// <summary>
    /// Tên đề. Định dạng ngày theo InvariantCulture: máy chủ có thể chạy dưới văn hoá khác (máy
    /// của giảng viên, máy chủ trường), khi đó dấu ngăn ngày đổi thành "-" hoặc "." và tên đề
    /// mỗi máy một kiểu — thứ lộ ra ngay trong danh sách quiz của sinh viên.
    /// </summary>
    public static string BuildTitle(string courseTitle, DateTime nowVn)
        => $"{TitlePrefix}: {courseTitle} ({nowVn.ToString("dd/MM", System.Globalization.CultureInfo.InvariantCulture)})";

    /// <param name="Rank">1 = cao nhất. Đồng điểm thì ai nộp SỚM hơn đứng trước.</param>
    public sealed record Row(int Rank, Guid UserId, string Name, int Score, int TimeTakenSeconds, DateTime CompletedAtUtc, bool IsMe);

    /// <summary>
    /// Bảng xếp hạng một đề: mỗi người MỘT dòng, lấy lượt ĐIỂM CAO NHẤT của họ.
    ///
    /// Vì sao không xếp mọi lượt: người làm lại mười lần sẽ chiếm mười dòng đầu và bảng xếp
    /// hạng trở thành bảng đo độ kiên trì bấm chuột. Đồng điểm thì so THỜI GIAN LÀM — cùng
    /// 90 điểm mà một người làm 5 phút, một người 25 phút thì không phải cùng một kết quả.
    /// </summary>
    public static List<Row> Leaderboard(
        IReadOnlyList<QuizAttempt> attempts,
        IReadOnlyDictionary<Guid, string> names,
        Guid meId,
        int take = 10)
    {
        var tungNguoi = attempts
            .GroupBy(a => a.UserId)
            .Select(g => g
                .OrderByDescending(a => a.Score)
                .ThenBy(a => a.TimeTakenSeconds == 0 ? int.MaxValue : a.TimeTakenSeconds)
                .ThenBy(a => a.CompletedAt)
                .First())
            .OrderByDescending(a => a.Score)
            .ThenBy(a => a.TimeTakenSeconds == 0 ? int.MaxValue : a.TimeTakenSeconds)
            .ThenBy(a => a.CompletedAt)
            .Take(Math.Max(1, take))
            .ToList();

        return tungNguoi.Select((a, i) => new Row(
            i + 1, a.UserId, names.TryGetValue(a.UserId, out var t) ? t : "(đã xoá)",
            a.Score, a.TimeTakenSeconds, a.CompletedAt, a.UserId == meId)).ToList();
    }

    /// <summary>Thứ hạng của MỘT người trong toàn bộ danh sách (không bị cắt bởi take) — null nếu chưa làm.</summary>
    public static int? RankOf(IReadOnlyList<QuizAttempt> attempts, Guid userId)
    {
        var tatCa = Leaderboard(attempts, new Dictionary<Guid, string>(), userId, int.MaxValue);
        var dong = tatCa.FirstOrDefault(r => r.UserId == userId);
        return dong?.Rank;
    }
}
