using Zenith.Application.Common;
using Zenith.Application.Common.DTOs.Dashboard;
using Zenith.Application.Features.Analysis;
using Zenith.Application.Features.Analysis.Queries;
using Zenith.Application.Features.Quizzes;
using Zenith.Domain.Common;
using Zenith.Domain.Enums;
using Zenith.Domain.Interfaces;

using Zenith.Application.Features.Quizzes.Commands;

namespace Zenith.Application.Features.Dashboard.Queries;

public class GetDashboardQuery
{
    public Guid UserId { get; set; }

    /// <summary>
    /// 🆕 (2026-12-13, đợt 54) Nhóm game/động lực có bật không. Mặc định CÓ để mọi chỗ gọi cũ (và test) giữ nguyên hành
    /// vi; DashboardController đặt theo công tắc FeatureFlags.Gamification. Tắt thì:
    ///   • không có việc "Thử thách hôm nay" — phải chặn ở đây chứ không lọc trong view: thử thách chiếm một trong ba suất
    ///     của phiên học (TodaySession.MaxSteps) và cộng vào tổng số phút, lọc ở view thì phiên còn hai việc và tổng phút sai;
    ///   • 🔧 (đợt 54.1) con số "N quiz" không đếm bài thử thách — cùng luật với danh sách /quiz (DailyChallengeRules.HiddenFromLists),
    ///     nếu không Tổng quan nói "48 quiz" trong khi trang Quiz chỉ có 6 bài;
    ///   • 🔧 (đợt 54.1) không tính huy hiệu — view không vẽ chúng, tính rồi vứt là mấy truy vấn thừa trên trang mở nhiều nhất.
    /// (Đợt 54 đặt tên IncludeDailyChallenge; đổi tên vì cờ giờ điều khiển cả ba việc.)
    /// </summary>
    public bool IncludeGamification { get; set; } = true;

    /// <summary>🆕 (2026-12-24, đợt 61) Nhóm mục phụ (FeatureFlags.Extras): tắt ⇒ không lấy lịch học, không gợi ý phiên Gia sư.</summary>
    public bool IncludeExtras { get; set; } = true;
}

public class GetDashboardQueryHandler
{
    private readonly IUnitOfWork _uow;
    public GetDashboardQueryHandler(IUnitOfWork uow) { _uow = uow; }

    public async Task<Result<DashboardDto>> HandleAsync(GetDashboardQuery query, CancellationToken ct = default)
    {
        var userId = query.UserId;

        var docs     = await _uow.Documents.GetByUserIdAsync(userId, ct);
        var quizzes  = await _uow.Quizzes.GetByUserIdAsync(userId, ct);
        // 🆕 (đợt 54.1) Những quiz người học THẤY ở trang /quiz — dùng cho con số đếm và lối "Làm quiz". Danh sách đầy đủ
        // vẫn dùng để dịch tên trong "Hoạt động gần đây": lượt làm thử thách hôm trước là việc học có thật, giữ nguyên tên.
        var quizHienThi = quizzes.Where(q => !DailyChallengeRules.HiddenFromLists(query.IncludeGamification, q.Title)).ToList();
        var fcDue    = await _uow.Flashcards.CountDueAsync(userId, ct);
        var fcAll    = await _uow.Flashcards.GetByUserIdAsync(userId, null, ct);
        var user     = await _uow.Users.GetByIdAsync(userId, ct);
        var attempts = await _uow.Quizzes.GetAllAttemptsByUserAsync(userId, ct);
        // 🔧 (2026-09-07, đợt 7) GetRecentAsync thay cho FindAsync + Take(5) trong bộ nhớ.
        //
        // Bản cũ kéo TOÀN BỘ nhật ký của người dùng về rồi mới cắt lấy năm dòng. Với người
        // dùng lâu năm đó là hàng chục nghìn thực thể được dựng lên rồi vứt đi, ngay trên
        // trang đầu tiên sau khi đăng nhập. Nay TOP 5 chạy dưới SQL.
        // 🔧 (2026-11-11, đợt 40) Chỉ hoạt động HỌC (cùng danh sách trắng với bản đồ nhiệt): trước đó mỗi lần đăng nhập
        // là một dòng "Đăng nhập", và người vừa vào app ba lần thấy mục "Gần đây" gần như chỉ toàn dòng đó.
        var logs     = await _uow.ActivityLogs.GetRecentAsync(userId, 6, StudyStreak.StudyActionPrefixes, ct);

        // 🆕 (2026-09-07, đợt 7) Dữ liệu bản đồ nhiệt — gom theo ngày ngay dưới SQL.
        //
        // 🔧 CỬA SỔ TOÀN THỜI GIAN, KHÔNG CẮT 18 TUẦN. Bản đầu chỉ lấy 19 tuần gần nhất, và
        // điều đó âm thầm phá KỶ LỤC chuỗi ngày: một chuỗi 40 ngày hồi học kỳ trước sẽ trôi
        // ra khỏi cửa sổ và con số "kỷ lục" tự giảm dần mà người dùng không hiểu vì sao —
        // đúng điều chú thích của StudyStreak nói là muốn tránh, nhưng nơi gọi lại làm ngược.
        //
        // Chi phí: truy vấn trả về MỘT DÒNG MỖI NGÀY CÓ HỌC, không phải mỗi lượt học. Người
        // dùng chăm chỉ suốt hai năm cũng chỉ khoảng 700 dòng; StudyStreak tự bỏ qua những
        // ngày nằm ngoài lưới khi dựng ô.
        var theoNgay = await _uow.ActivityLogs.GetDailyActivityAsync(
            userId, DateTime.MinValue, StudyStreak.StudyActionPrefixes, ct);

        // 🔧 (2026-09-11, đợt 9) Dịch mã hành động thành câu đọc được (ActivityText) — bản cũ
        // in thẳng "UploadDoc:9962f7c4-…" ra Dashboard.
        var tenTaiLieu = docs.ToDictionary(d => d.Id, d => d.Title);
        var tenQuiz = quizzes.ToDictionary(q => q.Id, q => q.Title);
        var recent = logs.Select(l =>
                         {
                             var dong = ActivityText.Describe(l.Action, tenTaiLieu, tenQuiz);
                             return new RecentActivityDto { Icon = dong.Icon, Action = l.Action, Description = dong.Text, Timestamp = l.Timestamp };
                         }).ToList();

        // "Hôm nay" theo GIỜ VIỆT NAM. Dùng DateTime.UtcNow.Date ở đây thì trong khoảng
        // 00:00–07:00 giờ Việt Nam, hệ thống vẫn coi là ngày hôm trước — chuỗi ngày sẽ hiện
        // sai đúng vào lúc người dậy sớm ôn bài mở ứng dụng. Xem VietnamTime.
        var streak = StudyStreak.Build(
            theoNgay.Select(t => new StudyStreak.DailyCount(t.DateVn, t.Count)).ToList(),
            VietnamTime.Now.Date);

        double? lastScore = attempts.FirstOrDefault()?.Score;

        // 🔧 (2026-08-25) FIX BUG (B): WeaknessRiskLevel trước đây không bao giờ được gán (luôn
        // null) dù phép tính giống hệt đã chạy tốt ở AnalysisController/GetWeaknessReportQuery —
        // tái dùng thẳng BuildReport (thuần tính toán, không I/O) thay vì lặp code hoặc gọi lại DB.
        var riskLevel = attempts.Count > 0 ? GetWeaknessReportQueryHandler.BuildReport(attempts).RiskLevel : (RiskLevel?)null;
        var riskLabel = riskLevel switch
        {
            RiskLevel.High   => "Cao",
            RiskLevel.Medium => "Trung bình",
            RiskLevel.Safe   => "An toàn",
            _                => null
        };

        // 🔧 (2026-08-25) FIX BUG (B): HasDailyChallenge trước đây hardcode false — nút "Daily
        // Challenge" không bao giờ hiện. Giờ tính thật: có tài liệu sẵn sàng VÀ hôm nay chưa làm
        // quiz nào (khuyến khích ôn tập mỗi ngày). URL trỏ đúng chỗ tuỳ đã có quiz hay chưa —
        // QuizController.Index()/Create() đều là action thật, không còn route ảo "?challenge=true".
        var readyDocs = docs.Count(d => d.Status == Zenith.Domain.Enums.DocumentStatus.Ready);
        // 🔧 (2026-10-07, đợt 23) "Hôm nay" tính theo giờ VIỆT NAM. Bản cũ so .Date của hai mốc
        // UTC, nên với người học thì "ngày" đổi lúc 7 giờ sáng: làm một bài lúc 6 giờ sáng thì tới
        // 7 giờ thử thách hằng ngày hiện lại như chưa làm gì, còn làm lúc 23 giờ thì sáng hôm sau
        // (trước 7 giờ) vẫn bị coi là đã làm rồi.
        var homNayVn = VietnamTime.Now.Date;
        var doneToday = attempts.Any(a => VietnamTime.FromUtc(a.CompletedAt).Date == homNayVn);

        // 🆕 (2026-08-29) F-LH-13: nếu DailyDigestJob (cron 8h) đã chuẩn bị sẵn bộ 5 câu cho hôm
        // nay thì trỏ thẳng vào bài đó, thay vì chỉ đá sang danh sách quiz chung chung như trước.
        // Chưa có (job chưa chạy, hoặc user mới) thì vẫn giữ hành vi cũ — không bao giờ để nút
        // dẫn tới trang lỗi.
        var challengeQuizId = query.IncludeGamification
            ? await GenerateDailyChallengeCommandHandler.FindActiveChallengeQuizIdAsync(_uow, query.UserId, ct)
            : null;
        var challengeDone = challengeQuizId.HasValue
            && attempts.Any(a => a.QuizId == challengeQuizId.Value);

        // 🔧 (2026-12-13, đợt 54) Nhóm game tắt ⇒ không có việc "Thử thách hôm nay", kể cả nhánh dự phòng trỏ về /quiz.
        var hasDailyChallenge = query.IncludeGamification
            && (challengeQuizId.HasValue ? !challengeDone : (readyDocs > 0 && !doneToday));

        // 🆕 (2026-09-11, đợt 9) Bản đồ sao. Gom từng câu trả lời theo ĐÚNG luật đang dùng ở
        // WeaknessEngine (AttemptScoring.ShouldCount + AnswerMatcher) — hai màn hình cùng nói về
        // "chủ đề nào yếu" mà tính khác nhau thì sớm muộn chúng mâu thuẫn trước mặt người học.
        var traLoi = new List<SkyMap.Response>();
        foreach (var luot in attempts)
        {
            Dictionary<Guid, string> dapAn;
            try { dapAn = string.IsNullOrWhiteSpace(luot.AnswersJson) ? new Dictionary<Guid, string>() : (System.Text.Json.JsonSerializer.Deserialize<Dictionary<Guid, string>>(luot.AnswersJson) ?? new Dictionary<Guid, string>()); }
            catch (System.Text.Json.JsonException) { dapAn = new(); }
            foreach (var cau in luot.Quiz.Questions)
            {
                var daTraLoi = dapAn.TryGetValue(cau.Id, out var chon);
                if (!AttemptScoring.ShouldCount(luot.Quiz.IsAdaptive, daTraLoi)) continue;
                traLoi.Add(new SkyMap.Response(cau.Topic, luot.Quiz.DocumentId,
                    AnswerMatcher.IsCorrect(cau.Type, chon, cau.CorrectAnswer), luot.CompletedAt));
            }
        }
        var sao = SkyMap.Build(traLoi, tenTaiLieu, DateTime.UtcNow);
        var yeuNhat = sao.Where(s => !s.Tentative).OrderBy(s => s.Brightness).FirstOrDefault();

        var lichGanNhat = query.IncludeExtras
            ? (await _uow.StudyReminders.GetActiveByUserAsync(userId, ct)).FirstOrDefault()
            : null;

        var xp = user?.XpPoints ?? 0;

        // 🆕 (2026-09-13, đợt 12) Huy hiệu. AchievementsLoader gom lại vài truy vấn nhẹ; chấp
        // nhận vài lượt đọc trùng với khối trên để hai trang (Bảng điều khiển, Hồ sơ) dùng
        // chung MỘT nguồn số liệu — lệch nhau giữa hai trang khó chịu hơn nhiều so với chi phí.
        // 🔧 (2026-12-13, đợt 54.1) Nhóm game tắt ⇒ không tính (view cũng không vẽ) — xem IncludeGamification.
        var huyHieu = query.IncludeGamification
            ? Achievements.Highlight(Achievements.Build(
                await AchievementsLoader.FromAsync(_uow, userId, docs.Count, quizzes.Count, attempts, fcAll.Count, xp, streak, ct)))
            : new List<Achievements.Badge>();

        // 🆕 (2026-10-07, đợt 23) "Hôm nay học gì" — mọi quyết định nằm ở TodaySession (thuần, có
        // test); ở đây chỉ gom dữ kiện. Thêm đúng MỘT truy vấn: đã từng hỏi AI chưa.
        var daHoiAi = await _uow.Chats.AnyAsync(s => s.UserId == userId && s.TotalMessages > 0, ct);
        var taiLieuMoiNhat = docs
            .Where(d => d.Status == Zenith.Domain.Enums.DocumentStatus.Ready)
            .OrderByDescending(d => d.CreatedAt)
            .FirstOrDefault();
        var urlThuThach = challengeQuizId.HasValue
            ? "/quiz/take/" + challengeQuizId.Value
            : (quizHienThi.Count > 0 ? "/quiz" : "/quiz/create");
        var lichDaToiGio = lichGanNhat != null && lichGanNhat.DueAtUtc <= DateTime.UtcNow;

        var homNay = TodaySession.Build(new TodaySession.Input(
            TotalDocuments: docs.Count,
            ReadyDocuments: readyDocs,
            HasAskedAi: daHoiAi,
            TotalAttempts: attempts.Count,
            DueCards: fcDue,
            WeakTopic: yeuNhat?.Topic,
            WeakPercent: yeuNhat?.MasteryPercent ?? 0,
            WeakIsDim: yeuNhat?.IsDim ?? false,
            WeakDaysSince: yeuNhat?.DaysSince ?? 0,
            HasDailyChallenge: hasDailyChallenge,
            DailyChallengeUrl: urlThuThach,
            ReminderDue: lichDaToiGio,
            ReminderTitle: lichGanNhat?.Title,
            ReminderUrl: lichGanNhat?.Url,
            LatestReadyDocumentId: taiLieuMoiNhat?.Id,
            LatestReadyDocumentTitle: taiLieuMoiNhat?.Title,
            IncludeExtras: query.IncludeExtras));

        return Result<DashboardDto>.Success(new DashboardDto
        {
            TotalDocuments     = docs.Count,
            ReadyDocuments     = readyDocs,
            TotalQuizzes       = quizHienThi.Count,   // 🔧 (đợt 54.1) cùng luật với danh sách /quiz
            TotalAttempts      = attempts.Count,
            FlashcardsDueToday = fcDue,
            TotalFlashcards    = fcAll.Count,
            TotalXp            = xp,
            // 🔧 (2026-08-25) FIX BUG: user.Level đứng yên từ lúc đăng ký, không theo kịp XpPoints
            // — tính lại từ XpPoints thay vì đọc thẳng cột Level (xem LevelCalculator.cs).
            Level              = LevelCalculator.CalculateLevel(xp),
            XpIntoLevel        = LevelCalculator.XpIntoCurrentLevel(xp),
            XpForNextLevel     = LevelCalculator.XpNeededForNextLevel(),
            LatestQuizScore    = lastScore,
            WeaknessRiskLevel  = riskLabel,
            HasDailyChallenge  = hasDailyChallenge,
            DailyChallengeUrl  = urlThuThach,
            RecentActivities   = recent,
            Streak             = streak,
            Badges             = huyHieu,
            Today              = homNay,
            Stars              = sao,
            WeakestStar        = yeuNhat,
            NextReminder       = lichGanNhat is null ? null : new NextReminderDto
            {
                Id = lichGanNhat.Id, Title = lichGanNhat.Title, Url = lichGanNhat.Url,
                DueLocal = VietnamTime.FromUtc(lichGanNhat.DueAtUtc), IsDue = lichGanNhat.DueAtUtc <= DateTime.UtcNow
            }
        });
    }

    // 🔧 (2026-09-11, đợt 9) Đã xoá GetIcon: biểu tượng giờ do ActivityText.Describe chọn cùng lúc với câu mô tả.

}
