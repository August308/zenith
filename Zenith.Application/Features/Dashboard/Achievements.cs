namespace Zenith.Application.Features.Dashboard;

/// <summary>
/// 🆕 (2026-09-13, đợt 12) HUY HIỆU — mốc thành tích của người học.
///
/// ━━ VÌ SAO KHÔNG LƯU BẢNG "HuyHieuDaDat" ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Mọi huy hiệu ở đây đều SUY RA ĐƯỢC từ dữ liệu đã có (số lượt làm bài, chuỗi ngày, XP, số
/// tài liệu…). Lưu thêm một bảng nghĩa là có hai nguồn sự thật, và chúng sẽ lệch nhau ngay
/// lần đầu ai đó xoá một quiz: bảng nói "đã đạt", dữ liệu nói "chưa". Tính lại mỗi lần hiển
/// thị thì huy hiệu luôn khớp với thực tế, và thêm/sửa một mốc chỉ là sửa một dòng ở đây —
/// không cần migration, không cần chạy lại cho người cũ.
///
/// Cái giá phải trả: huy hiệu có thể MẤT nếu dữ liệu nền giảm (xoá bớt tài liệu). Chấp nhận
/// được — và trung thực hơn là giữ một tấm huy hiệu cho thành tích không còn tồn tại.
///
/// ━━ VÌ SAO MỖI HUY HIỆU ĐỀU CÓ TIẾN ĐỘ ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Một tấm huy hiệu xám không nói gì ngoài "bạn chưa có". Có thêm "7/10 bài" thì nó thành
/// mục tiêu nhìn thấy được — đó mới là lý do trò chơi hoá có tác dụng.
/// </summary>
public static class Achievements
{
    /// <param name="Progress">Số hiện tại trên đường tới mốc.</param>
    /// <param name="Target">Mốc cần đạt. Đạt rồi thì Progress ≥ Target.</param>
    public sealed record Badge(string Id, string Icon, string Name, string Description, int Progress, int Target)
    {
        public bool Earned => Progress >= Target;
        public int Percent => Target <= 0 ? 100 : Math.Clamp((int)Math.Round(100.0 * Progress / Target), 0, 100);
    }

    /// <summary>Số liệu đầu vào — tất cả đều lấy được từ những truy vấn Bảng điều khiển vốn đã chạy.</summary>
    public sealed record Stats(
        int Documents, int Quizzes, int Attempts, int Flashcards,
        int CurrentStreak, int LongestStreak, int ActiveDays,
        int Xp, int BestScore, int PerfectScores, int CoursesEnrolled, int CoursesCompleted);

    /// <summary>
    /// Danh sách huy hiệu, ĐÃ ĐẠT trước rồi tới cái GẦN ĐẠT NHẤT.
    ///
    /// Thứ tự này có chủ ý: phần đầu là phần thưởng (nhìn thấy mình đã làm được gì), phần
    /// ngay sau là mục tiêu khả thi nhất — thứ đáng làm tiếp. Xếp theo thứ tự khai báo thì
    /// người mới luôn thấy một hàng xám dài, đúng cách làm người ta bỏ cuộc.
    /// </summary>
    public static List<Badge> Build(Stats s)
    {
        var ds = new List<Badge>
        {
            new("first-doc",   "📄", "Viên gạch đầu",     "Tải lên tài liệu đầu tiên", s.Documents, 1),
            new("librarian",   "📚", "Thủ thư",           "Có 10 tài liệu trong kho", s.Documents, 10),
            new("first-quiz",  "📝", "Bài kiểm tra đầu",  "Hoàn thành 1 bài quiz", s.Attempts, 1),
            new("quiz-10",     "🎯", "Chăm luyện",        "Hoàn thành 10 lượt quiz", s.Attempts, 10),
            new("quiz-50",     "🏆", "Thợ săn điểm",      "Hoàn thành 50 lượt quiz", s.Attempts, 50),
            new("perfect",     "💯", "Trọn vẹn",          "Đạt 100 điểm một bài quiz", s.PerfectScores, 1),
            new("perfect-5",   "✨", "Không tì vết",      "Đạt 100 điểm ở 5 bài khác nhau", s.PerfectScores, 5),
            new("streak-3",    "🔥", "Ba ngày liền",      "Học 3 ngày liên tiếp", s.LongestStreak, 3),
            new("streak-7",    "🔥", "Tuần kỷ luật",      "Học 7 ngày liên tiếp", s.LongestStreak, 7),
            new("streak-30",   "🌟", "Một tháng bền bỉ",  "Học 30 ngày liên tiếp", s.LongestStreak, 30),
            new("cards-100",   "🗂", "Kho thẻ",           "Có 100 flashcard", s.Flashcards, 100),
            new("active-30",   "📅", "Ba mươi ngày học",  "Có 30 ngày khác nhau đã học", s.ActiveDays, 30),
            new("xp-1000",     "⚡", "Nghìn điểm",        "Tích luỹ 1.000 XP", s.Xp, 1000),
            new("course-join", "🎓", "Nhập học",          "Ghi danh một khoá học", s.CoursesEnrolled, 1),
            new("course-done", "🎖", "Tốt nghiệp",        "Hoàn thành mọi quiz của một khoá", s.CoursesCompleted, 1),
        };

        return ds
            .OrderByDescending(b => b.Earned)
            .ThenByDescending(b => b.Earned ? 0 : b.Percent)
            .ThenBy(b => b.Target)
            .ToList();
    }

    /// <summary>Huy hiệu để khoe trên Bảng điều khiển: vài cái đã đạt gần nhất + đúng MỘT mục tiêu kế tiếp.</summary>
    public static List<Badge> Highlight(IReadOnlyList<Badge> tatCa, int soDaDat = 3)
    {
        var daDat = tatCa.Where(b => b.Earned).Take(soDaDat).ToList();
        var keTiep = tatCa.FirstOrDefault(b => !b.Earned);
        if (keTiep != null) daDat.Add(keTiep);
        return daDat;
    }
}
