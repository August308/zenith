namespace Zenith.Application.Features.Notifications;

/// <summary>
/// 🆕 (2026-09-11, đợt 9) Luật dựng danh sách THÔNG BÁO cho chuông trên thanh điều hướng.
///
/// ━━ VÌ SAO TÍNH TẠI CHỖ THAY VÌ LƯU BẢNG Notification ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Mọi thông báo ở đây đều SUY RA được từ dữ liệu đã có: số thẻ đến hạn, thử thách hôm nay,
/// trạng thái tài liệu, quiz chưa làm. Lưu thành bảng riêng thì phải giữ hai nguồn sự thật
/// khớp nhau — ôn xong thẻ mà quên xoá dòng "có 20 thẻ đến hạn" là người học bị nhắc sai.
/// Tính tại chỗ thì thông báo LUÔN đúng với trạng thái hiện tại, và không cần migration.
/// Cái giá: không có lịch sử thông báo cũ. Chấp nhận được với phạm vi đồ án; khi cần lịch sử
/// (Web Push, email) thì mới thêm bảng — đó là mục "Web Push" August đã xếp hạng.
///
/// ━━ VÌ SAO ID PHẢI ỔN ĐỊNH NHƯNG ĐỔI THEO NỘI DUNG ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Trình duyệt nhớ "đã đọc" theo Id. Id của thông báo thẻ đến hạn gắn cả NGÀY và SỐ THẺ: cùng
/// ngày cùng số thẻ thì bấm đọc rồi là hết chấm đỏ; sáng hôm sau hoặc có thêm thẻ đến hạn thì
/// ra Id mới ⇒ chấm đỏ quay lại. Id chỉ theo loại ("due") thì đọc một lần là im lặng mãi mãi;
/// Id ngẫu nhiên mỗi lần gọi thì không bao giờ đánh dấu đọc được.
///
/// Hàm thuần, thời gian truyền vào bằng tham số — theo quy ước cốt lõi của tầng Application.
/// </summary>
public static class NotificationRules
{
    /// <summary>Số thông báo tối đa trả về. Chuông dài hơn thế là thành danh sách việc, không còn là lời nhắc.</summary>
    public const int MaxItems = 8;

    /// <summary>Tài liệu vừa xử lý xong trong khoảng này mới đáng báo "đã sẵn sàng".</summary>
    public static readonly TimeSpan ReadyWindow = TimeSpan.FromHours(24);

    /// <summary>Quiz tạo quá lâu mà chưa làm thì thôi không nhắc — nhắc mãi thành tiếng ồn.</summary>
    public static readonly TimeSpan UntriedQuizWindow = TimeSpan.FromDays(7);

    // Reminder/ReminderSoon: 🆕 lịch học người dùng tự đặt — dựng bởi ReminderRules.ToNotifications.
    // 🆕 (2026-09-12, đợt 10) AdminAlert, SupportReply thêm ở CUỐI để giá trị số của các loại cũ không đổi.
    public enum Kind { Due, Challenge, DocFailed, DocReady, DocProcessing, QuizUntried, Reminder, ReminderSoon, AdminAlert, SupportReply }

    /// <param name="Priority">Nhỏ hơn = quan trọng hơn, dùng để xếp thứ tự.</param>
    public sealed record Item(string Id, Kind Kind, string Icon, string Title, string Body, string Url, DateTime AtUtc, int Priority);

    public sealed record DocInfo(Guid Id, string Title, int Status, string? Error, DateTime UpdatedAtUtc);
    public sealed record QuizInfo(Guid Id, string Title, DateTime CreatedAtUtc, bool Attempted);

    /// <summary>Mã trạng thái tài liệu — trùng giá trị enum DocumentStatus ở tầng Domain.</summary>
    public const int StatusProcessing = 1, StatusReady = 2, StatusFailed = 3;

    public static List<Item> Build(
        int dueCards,
        Guid? challengeQuizId,
        bool challengeDone,
        IReadOnlyList<DocInfo>? docs,
        IReadOnlyList<QuizInfo>? quizzes,
        DateTime nowUtc,
        DateTime todayVn,
        IReadOnlyList<Item>? extra = null)
    {
        var ra = new List<Item>();
        var ngay = todayVn.ToString("yyyyMMdd", System.Globalization.CultureInfo.InvariantCulture);

        if (dueCards > 0)
            ra.Add(new Item($"due:{ngay}:{dueCards}", Kind.Due, "🗂",
                $"{dueCards} thẻ đến hạn ôn",
                "Ôn ngay khi trí nhớ chạm mốc 90% — để quá hạn thì lần ôn sau khó hơn.",
                "/flashcard/review", nowUtc, 0));

        if (challengeQuizId is Guid q && !challengeDone)
            ra.Add(new Item($"challenge:{q}", Kind.Challenge, "🎯",
                "Thử thách hôm nay đang chờ",
                "5 câu chọn từ chủ đề bạn yếu nhất. Nộp trước 12h trưa được nhân đôi XP.",
                $"/quiz/take/{q}", nowUtc, 1));

        foreach (var d in docs ?? Array.Empty<DocInfo>())
        {
            var ten = string.IsNullOrWhiteSpace(d.Title) ? "Tài liệu" : d.Title.Trim();
            switch (d.Status)
            {
                case StatusFailed:
                    // Nêu LÝ DO khi có: "xử lý lỗi" trơn là thứ ảnh chụp màn hình cũ đang hiện
                    // và người dùng không biết phải làm gì tiếp.
                    ra.Add(new Item($"docfail:{d.Id}", Kind.DocFailed, "⚠️",
                        $"\"{ten}\" xử lý không thành công",
                        string.IsNullOrWhiteSpace(d.Error) ? "Hãy xoá và tải lại tệp, hoặc thử bản PDF có chữ chọn được." : CatNgan(d.Error!, 120),
                        "/document", d.UpdatedAtUtc, 2));
                    break;
                case StatusProcessing:
                    ra.Add(new Item($"docproc:{d.Id}", Kind.DocProcessing, "⏳",
                        $"Đang xử lý \"{ten}\"",
                        "Zenith đang đọc và lập chỉ mục. Bạn sẽ được báo khi xong.",
                        "/document", d.UpdatedAtUtc, 4));
                    break;
                case StatusReady when nowUtc - d.UpdatedAtUtc <= ReadyWindow && nowUtc >= d.UpdatedAtUtc:
                    ra.Add(new Item($"docready:{d.Id}", Kind.DocReady, "✅",
                        $"\"{ten}\" đã sẵn sàng",
                        "Hỏi đáp có trích dẫn, tạo quiz hoặc flashcard từ tài liệu này.",
                        $"/chat?documentId={d.Id}", d.UpdatedAtUtc, 3));
                    break;
            }
        }

        foreach (var z in quizzes ?? Array.Empty<QuizInfo>())
        {
            if (z.Attempted) continue;
            if (challengeQuizId is Guid c && c == z.Id) continue;   // đã có thông báo thử thách riêng
            // 🔧 (2026-12-13, đợt 54.1) Thử thách của NHỮNG NGÀY TRƯỚC cũng không phải "quiz chưa làm": nó đã hết hiệu lực
            // (không còn nhân đôi XP, không còn trên Tổng quan). Dòng trên chỉ bỏ được bài của HÔM NAY — bài các ngày trước
            // hiện thành tới bảy mục "Quiz “🎯 Thử thách ngày dd/MM” chưa làm", và khi nhóm game tắt (Id hôm nay = null)
            // thì cả bài hôm nay cũng lọt vào.
            if (Zenith.Application.Features.Quizzes.DailyChallengeRules.IsChallengeTitle(z.Title)) continue;
            if (nowUtc - z.CreatedAtUtc > UntriedQuizWindow) continue;
            ra.Add(new Item($"quiz:{z.Id}", Kind.QuizUntried, "📝",
                $"Quiz \"{z.Title}\" chưa làm",
                "Làm ngay khi còn nhớ tài liệu — kết quả lần đầu là thứ đo đúng nhất.",
                $"/quiz/take/{z.Id}", z.CreatedAtUtc, 5));
        }

        // Gộp thông báo từ nguồn khác (lịch học) TRƯỚC khi xếp và cắt MaxItems, để "đến giờ
        // học" không bao giờ bị cắt mất chỉ vì có nhiều tài liệu lỗi.
        if (extra != null) ra.AddRange(extra);

        return ra.OrderBy(i => i.Priority).ThenByDescending(i => i.AtUtc).Take(MaxItems).ToList();
    }

    private static string CatNgan(string s, int max)
        => s.Length <= max ? s : s[..(max - 1)].TrimEnd() + "…";
}
