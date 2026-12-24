namespace Zenith.Application.Features.Dashboard;

/// <summary>
/// 🆕 (2026-10-07, đợt 23) "HÔM NAY HỌC GÌ" — dựng danh sách việc cho trang Tổng quan. Hàm thuần.
///
/// Hai chế độ, và việc chọn chế độ là điều quan trọng nhất lớp này làm:
///
/// ━━ ① NGƯỜI MỚI: BA BƯỚC ĐẦU TIÊN ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Tài khoản vừa tạo mở trang Tổng quan thấy: bầu trời trống, không thẻ đến hạn, không chủ đề
/// yếu, không lịch — tức là KHÔNG CÓ VIỆC GÌ, đúng lúc người ta cần được chỉ việc nhất. Chế độ
/// này thay danh sách rỗng bằng ba bước theo đúng vòng học của Zenith: tải tài liệu → hỏi nó
/// một câu → làm bài quiz đầu tiên. Bước nào xong thì đánh dấu, bước kế tiếp thành việc chính.
/// Xong cả ba thì chế độ này tự biến mất — không cần nút "đừng hiện nữa".
///
/// ━━ ② NGƯỜI ĐANG HỌC: MỘT PHIÊN NGẮN CÓ THỨ TỰ ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Trước đợt 23 các việc được view tự xét bằng một chuỗi @if, không có thứ tự chung và không
/// có ước lượng thời gian — người học thấy bốn việc và không biết tổng cộng mất bao lâu. Ở đây
/// các việc được xếp theo mức cần kíp (lịch đã tới giờ → thẻ đến hạn → chủ đề đang mờ → thử
/// thách ngày), mỗi việc kèm số phút, và phiên dừng ở <see cref="MaxSteps"/> việc: một phiên
/// "làm được ngay trong 20 phút" có ích hơn một danh sách đầy đủ mà nhìn đã ngại.
/// </summary>
public static class TodaySession
{
    public const int MaxSteps = 3;

    /// <summary>Số thẻ tối đa tính vào MỘT phiên. Có 200 thẻ đến hạn thì phiên hôm nay vẫn chỉ nhắm 30.</summary>
    public const int MaxCardsPerSession = 30;

    /// <summary>Giây cho một thẻ (đọc + nghĩ + chấm) — con số đo từ nhịp ôn thông thường của FSRS.</summary>
    public const int SecondsPerCard = 24;

    public const int WeakTopicMinutes = 6;
    public const int DailyChallengeMinutes = 4;
    public const int ReadingMinutes = 10;

    public enum StepKind { Onboarding, Reminder, Flashcards, WeakTopic, DailyChallenge, Reading, CreateQuiz }

    /// <param name="Done">Chỉ có nghĩa ở chế độ người mới: bước này đã hoàn thành.</param>
    /// <param name="Minutes">0 = không ước lượng (bước người mới, lịch người dùng tự đặt).</param>
    public sealed record Step(StepKind Kind, string Icon, string Title, string Detail, string Url, string Action, int Minutes, bool Done = false);

    /// <param name="IsOnboarding">true ⇒ đang ở chế độ ba bước đầu tiên.</param>
    /// <param name="DoneCount">Số bước người mới đã xong (0–3). 0 khi không ở chế độ đó.</param>
    public sealed record Plan(IReadOnlyList<Step> Steps, int TotalMinutes, bool IsOnboarding, int DoneCount)
    {
        /// <summary>Việc nên làm NGAY: bước chưa xong đầu tiên.</summary>
        public Step? Next => Steps.FirstOrDefault(s => !s.Done);
    }

    public sealed record Input(
        int TotalDocuments, int ReadyDocuments,
        bool HasAskedAi, int TotalAttempts,
        int DueCards,
        string? WeakTopic, double WeakPercent, bool WeakIsDim, int WeakDaysSince,
        bool HasDailyChallenge, string? DailyChallengeUrl,
        bool ReminderDue, string? ReminderTitle, string? ReminderUrl,
        Guid? LatestReadyDocumentId, string? LatestReadyDocumentTitle,
        // 🆕 (2026-12-24, đợt 61) Nhóm mục phụ (Features:Extras) có bật không. Tắt ⇒ không có việc "Đến giờ học" (trang Lịch học đã
        // ẩn) và chủ đề yếu dẫn về trang Điểm yếu thay vì phiên Gia sư. Mặc định CÓ để chỗ gọi cũ giữ nguyên hành vi.
        bool IncludeExtras = true);

    public static int CardMinutes(int dueCards)
    {
        var soThe = Math.Clamp(dueCards, 0, MaxCardsPerSession);
        return soThe == 0 ? 0 : Math.Max(1, (int)Math.Ceiling(soThe * SecondsPerCard / 60.0));
    }

    /// <summary>
    /// Người mới = chưa đi hết MỘT vòng học (có tài liệu sẵn sàng, đã hỏi AI, đã làm quiz).
    /// Xét theo việc ĐÃ LÀM chứ không theo tuổi tài khoản: người đăng ký từ tháng trước mà chưa
    /// tải gì lên vẫn cần đúng ba bước này.
    /// </summary>
    public static bool NeedsOnboarding(Input x) => x.ReadyDocuments == 0 || !x.HasAskedAi || x.TotalAttempts == 0;

    public static Plan Build(Input x)
    {
        if (NeedsOnboarding(x)) return BuildOnboarding(x);

        var viec = new List<Step>();

        if (x.IncludeExtras && x.ReminderDue && !string.IsNullOrWhiteSpace(x.ReminderTitle))
            viec.Add(new Step(StepKind.Reminder, "⏰", "Đến giờ học: " + x.ReminderTitle!.Trim(),
                "Lịch bạn tự đặt", SafeUrl(x.ReminderUrl, "/reminder"), "Vào học", 0));

        if (x.DueCards > 0)
        {
            var soThe = Math.Min(x.DueCards, MaxCardsPerSession);
            var conLai = x.DueCards - soThe;
            // 🔧 (2026-12-02, đợt 47) Rút gọn chữ — August: câu không giúp dùng ứng dụng thì bỏ (đọc như văn AI).
            var ghiChuThe = conLai > 0 ? $"Còn {conLai} thẻ cho phiên sau" : "";   // 🔧 (đợt 61) bỏ "Thẻ đến hạn hôm nay" — lặp lại đúng tiêu đề
            viec.Add(new Step(StepKind.Flashcards, "🗂", $"Ôn {soThe} thẻ đến hạn", ghiChuThe, "/flashcard/review", "Bắt đầu", CardMinutes(x.DueCards)));
        }

        if (x.WeakIsDim && !string.IsNullOrWhiteSpace(x.WeakTopic))
        {
            var ghiChuYeu = $"Đang đúng {Math.Round(x.WeakPercent)}%" + (x.WeakDaysSince > 0 ? $" · {x.WeakDaysSince} ngày chưa đụng" : "");
            // 🔧 (2026-10-21, đợt 26) Dẫn thẳng vào GIA SƯ AI với đúng chủ đề này, thay vì /analysis.
            // Trang Điểm yếu chỉ CHO BIẾT chỗ yếu rồi để người học tự tìm cách ôn; gia sư thì giảng lại
            // từ tài liệu, kiểm tra và tạo thẻ — đúng việc "luyện lại" mà dòng này hứa.
            var chuDeYeu = x.WeakTopic!.Trim();
            // 🔧 (2026-12-24, đợt 61) Gia sư là mục phụ: khi ẩn thì dẫn về trang Điểm yếu, nơi mở ca chữa cho đúng chủ đề này
            // (vòng chữa đã có đủ giảng lại → tự giải thích → kiểm câu mới, nên không mất việc "luyện lại").
            viec.Add(x.IncludeExtras
                ? new Step(StepKind.WeakTopic, "🎓", $"Học lại “{chuDeYeu}” với gia sư", ghiChuYeu,
                    "/tutor?topic=" + Uri.EscapeDataString(chuDeYeu), "Học", WeakTopicMinutes)
                : new Step(StepKind.WeakTopic, "🎯", $"Chữa điểm yếu “{chuDeYeu}”", ghiChuYeu, "/analysis", "Xem", WeakTopicMinutes));
        }

        if (x.HasDailyChallenge)
            viec.Add(new Step(StepKind.DailyChallenge, "⚡", "Thử thách hôm nay",
                "5 câu · trước 12 giờ trưa được ×2 XP", SafeUrl(x.DailyChallengeUrl, "/quiz"), "Làm", DailyChallengeMinutes));

        // Không còn việc "đến hạn" nào ⇒ đề nghị MỘT việc tự chọn, để trang không bao giờ nói
        // "hôm nay không có gì" với người vừa mở ứng dụng để học.
        if (viec.Count == 0)
        {
            if (x.LatestReadyDocumentId is Guid ma)
                viec.Add(new Step(StepKind.Reading, "📖", "Đọc tiếp: " + (x.LatestReadyDocumentTitle ?? "tài liệu mới nhất").Trim(),
                    "", "/document/study/" + ma, "Mở", ReadingMinutes));
            viec.Add(new Step(StepKind.CreateQuiz, "✍️", "Tạo một bài quiz mới",
                "", "/quiz/create", "Tạo", 0));
        }

        var phien = viec.Take(MaxSteps).ToList();
        return new Plan(phien, phien.Sum(s => s.Minutes), IsOnboarding: false, DoneCount: 0);
    }

    private static Plan BuildOnboarding(Input x)
    {
        var coTaiLieu = x.ReadyDocuments > 0;
        var dangXuLy = !coTaiLieu && x.TotalDocuments > 0;
        var daLamQuiz = x.TotalAttempts > 0;

        var buoc = new List<Step>
        {
            new(StepKind.Onboarding, "📄", "Tải lên tài liệu đầu tiên",
                coTaiLieu ? "Đã có tài liệu sẵn sàng"
                : dangXuLy ? "Tài liệu đang được xử lý — thường mất dưới một phút"
                : "PDF, DOCX hoặc PPTX",
                "/document", dangXuLy ? "Xem tiến độ" : "Tải lên", 0, Done: coTaiLieu),

            new(StepKind.Onboarding, "💬", "Hỏi tài liệu một câu",
                x.HasAskedAi ? "Bạn đã hỏi câu đầu tiên"
                : coTaiLieu ? "Câu trả lời kèm đoạn nguồn trong tài liệu"
                : "Mở được sau khi có tài liệu",
                x.LatestReadyDocumentId is Guid ma ? "/document/study/" + ma : "/chat", "Hỏi thử", 0, Done: x.HasAskedAi),

            new(StepKind.Onboarding, "📝", "Làm bài quiz đầu tiên",
                daLamQuiz ? "Bạn đã làm bài đầu tiên"
                : coTaiLieu ? "Có kết quả là xem được điểm yếu"
                : "Mở được sau khi có tài liệu",
                "/quiz/create", "Tạo quiz", 0, Done: daLamQuiz)
        };

        return new Plan(buoc, 0, IsOnboarding: true, DoneCount: buoc.Count(s => s.Done));
    }

    /// <summary>
    /// Chỉ nhận đường dẫn NỘI BỘ. Url của lịch học là dữ liệu người dùng nhập gián tiếp; một giá
    /// trị kiểu "//ke-xau.example" trong thẻ a là liên kết sang tên miền khác.
    /// </summary>
    private static string SafeUrl(string? url, string fallback)
        => !string.IsNullOrWhiteSpace(url) && url.StartsWith('/') && !url.StartsWith("//") && !url.StartsWith("/\\")
            ? url
            : fallback;
}
