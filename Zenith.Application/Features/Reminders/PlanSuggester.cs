namespace Zenith.Application.Features.Reminders;

/// <summary>
/// 🆕 (2026-09-13, đợt 12) GỢI Ý LỊCH ÔN TỰ ĐỘNG.
///
/// ━━ VÌ SAO CẦN ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Hệ thống đã biết ba thứ mà người học không tự nhớ nổi: thẻ nào tới hạn theo đường quên
/// (FSRS), chủ đề nào đang yếu (WeaknessEngine) và người này học vào khung giờ nào thì vào
/// nhất (GetBestStudyHourAsync). Nhưng trang Lịch học lại bắt họ tự nghĩ ra tất cả rồi gõ
/// tay từng dòng. Ba dữ liệu đó nằm im trong cơ sở dữ liệu suốt bao lâu nay chính là vì
/// chưa ai nối chúng lại thành một câu đề xuất cụ thể.
///
/// ━━ NGUYÊN TẮC: GỢI Ý, KHÔNG TỰ ĐẶT ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Hàm này chỉ SINH RA đề nghị; người học bấm mới lưu thành lịch thật. Tự ý đặt lịch hộ là
/// cách nhanh nhất để chuông trở thành thứ bị tắt vĩnh viễn — và khi đó cả tính năng nhắc
/// học mất tác dụng, không riêng phần gợi ý.
/// </summary>
public static class PlanSuggester
{
    /// <summary>Giờ mặc định khi chưa đủ dữ liệu để biết người này học lúc nào (20h tối).</summary>
    public const int DefaultHour = 20;

    /// <summary>Tối đa 3 đề nghị. Nhiều hơn thì người học phải ĐỌC một danh sách nữa để chọn — đúng thứ cần tránh.</summary>
    public const int MaxSuggestions = 3;

    /// <summary>Ngưỡng "chủ đề còn yếu", khớp với nhãn "Cần ôn" của TopicStatDto.</summary>
    public const double WeakThreshold = 70;

    /// <summary>
    /// Một chủ đề yếu, kèm ĐỦ dữ liệu để kết luận theo luật của dự án.
    ///
    /// 🔧 (2026-09-28, đợt 18) THÊM UpperBound + IsConfident.
    ///
    /// Bản cũ chỉ mang tỉ lệ và số câu, nên mọi nơi dùng record này BỊ THIẾT KẾ BUỘC phải kết
    /// luận "yếu" bằng tỉ lệ thô — vi phạm luật quan trọng của dự án (kết luận dùng cận trên +
    /// IsConfident, xem TopicStatDto). Không phải người viết cẩu thả: hình dạng dữ liệu không
    /// cho họ đường nào khác.
    ///
    /// Triệu chứng nhìn thấy được trước khi vá: sinh viên trả lời 2 câu Đúng/Sai, sai cả hai ⇒
    /// tỉ lệ thô 0%. Trang Phân tích hiện "Chưa rõ" (xám), nhưng lịch ôn ngược từ ngày thi lại
    /// xếp chủ đề đó lên đầu và nhắc "Bạn mới đúng 0% ở chủ đề này".
    ///
    /// AccuracyPercent giữ nguyên tên nhưng từ nay nhận AdjustedPercent (đã trừ may rủi) — cùng
    /// con số với màn hình. Giữ tên để không phải sửa mọi chỗ đọc, và vì ý nghĩa "tỉ lệ để hiển
    /// thị" không đổi.
    /// </summary>
    public sealed record WeakTopic(string Topic, double AccuracyPercent, int TotalQuestions,
        double UpperBound, bool IsConfident);

    /// <param name="Repeat">0 = một lần, 1 = hằng ngày — khớp ReminderRules.Repeat.</param>
    public sealed record Suggestion(string Kind, string Title, string Url, DateTime WhenLocal, int Repeat, string Reason);

    /// <summary>
    /// Dựng danh sách đề nghị.
    ///
    /// Cách chọn GIỜ: lấy khung giờ người này hay học; nếu hôm nay đã trôi qua giờ đó thì đẩy
    /// sang ngày mai. Đặt một lời nhắc vào thời điểm đã qua là báo ngay lập tức khi vừa lưu —
    /// người dùng đọc ra "hệ thống hỏng", không đọc ra "đã tới giờ".
    ///
    /// Cách chọn NGÀY: mỗi chủ đề yếu lùi thêm một ngày so với cái trước. Dồn ba việc vào cùng
    /// một tối là kê một buổi học ba tiếng mà không ai làm; giãn ra cũng chính là cách ôn
    /// ngắt quãng vốn là nền tảng của FSRS.
    /// </summary>
    public static List<Suggestion> Build(
        int dueCards,
        IReadOnlyList<WeakTopic>? weakTopics,
        int? bestStudyHourVn,
        DateTime nowVn,
        int activeReminders,
        IReadOnlyCollection<string>? existingTitles = null)
    {
        var ra = new List<Suggestion>();
        // Hộp thư lịch đã đầy: đề nghị thêm chỉ dẫn tới thông báo lỗi khi bấm. Im lặng là đúng.
        if (activeReminders >= ReminderRules.MaxActivePerUser) return ra;

        var gio = bestStudyHourVn is >= 0 and <= 23 ? bestStudyHourVn.Value : DefaultHour;
        var moc = new DateTime(nowVn.Year, nowVn.Month, nowVn.Day, gio, 0, 0);
        if (moc <= nowVn.AddMinutes(10)) moc = moc.AddDays(1);   // 10 phút đệm: đừng đặt lịch réo ngay lúc vừa bấm

        var daCo = new HashSet<string>(existingTitles ?? Array.Empty<string>(), StringComparer.OrdinalIgnoreCase);
        // 🔧 (2026-09-15) Kẹp theo số chỗ CÒN LẠI, không chỉ theo MaxSuggestions. Người đang có 29
        // lịch (trần là 30) mà nhận 3 đề nghị thì hai đề nghị sau bấm vào sẽ bị ReminderRules từ
        // chối — đề nghị mà bấm không được còn tệ hơn là không đề nghị.
        var conCho = Math.Min(MaxSuggestions, ReminderRules.MaxActivePerUser - activeReminders);
        void Them(Suggestion s) { if (ra.Count < conCho && daCo.Add(s.Title)) ra.Add(s); }

        if (dueCards > 0)
            Them(new Suggestion("flashcards", $"Ôn {dueCards} thẻ đến hạn", "/flashcard/review", moc, 1,
                "Thẻ tới hạn theo đường quên FSRS — ôn đúng hôm nay thì lần sau giãn cách dài hơn."));

        // 🔧 (2026-09-28, đợt 18) Kết luận bằng CẬN TRÊN + IsConfident, đúng luật dự án.
        var yeu = (weakTopics ?? Array.Empty<WeakTopic>())
            .Where(t => t.IsConfident && t.UpperBound < WeakThreshold)
            .OrderBy(t => t.UpperBound)
            .ToList();

        var lui = 0;
        foreach (var t in yeu)
        {
            if (ra.Count >= MaxSuggestions) break;
            lui++;
            Them(new Suggestion("custom", $"Ôn lại: {t.Topic}", "/analysis", moc.AddDays(lui), 0,
                // 🔧 (2026-09-28, đợt 18) "Mức nắm" chứ không "đúng X% câu hỏi": con số này đã
                // trừ may rủi nên nói "đúng X%" là khẳng định sai về việc người học đã làm gì.
                // Cùng lý do với StudyPlanBuilder.Reason — xem chú thích ở đó.
                $"Mức nắm chủ đề này của bạn khoảng {t.AccuracyPercent:0}% ({t.TotalQuestions} câu đã làm)."));
        }

        // Không có gì tới hạn và không chủ đề nào yếu: vẫn đề nghị MỘT buổi ôn nhẹ để giữ nhịp,
        // nhưng chỉ khi người học chưa có lịch nào — có lịch rồi mà còn giục là phiền.
        if (ra.Count == 0 && activeReminders == 0)
            Them(new Suggestion("custom", "Buổi ôn giữ nhịp", "/dashboard", moc, 2,
                "Chưa có gì tới hạn. Một buổi ôn ngắn mỗi tuần đủ để giữ những gì đã học."));

        return ra;
    }
}
