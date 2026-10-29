using System.Text.Json;
using Microsoft.Extensions.Logging;
using Zenith.Application.Common;
using Zenith.Application.Common.DTOs.Analysis;
using Zenith.Application.Features.Analysis;
using Zenith.Domain.Entities;
using Zenith.Domain.Enums;
using Zenith.Domain.Interfaces;

namespace Zenith.Application.Features.Analysis.Queries;

public class GetWeaknessReportQuery { public Guid UserId { get; set; } }

public class GetWeaknessReportQueryHandler
{
    /// <summary>
    /// 🆕 (2026-09-01) Khoảng cách tối thiểu giữa hai lần ghi snapshot từ thao tác XEM TRANG.
    /// Xem giải thích ở STEP 5 trong HandleAsync.
    /// </summary>
    public const int SnapshotMinIntervalHours = 6;

    private readonly IUnitOfWork _uow;
    private readonly ILogger<GetWeaknessReportQueryHandler> _logger;
    public GetWeaknessReportQueryHandler(IUnitOfWork uow, ILogger<GetWeaknessReportQueryHandler> logger)
    { _uow = uow; _logger = logger; }

    /// <summary>
    /// WeaknessEngine — ♻️ AIService.GenerateRecommendation EduRAG nâng cấp N-topic.
    /// 🔧 (2026-08-25) Implement đầy đủ — trước đây throw NotImplementedException, chỉ có
    /// comment mô tả. Toàn bộ 8 pattern + risk score + suggestions nằm trong BuildReport
    /// (static, thuần tính toán, không I/O) để WeaknessSnapshotJob dùng lại được mà không
    /// phải tự lặp logic.
    /// </summary>
    public async Task<Result<WeaknessReportDto>> HandleAsync(GetWeaknessReportQuery query, CancellationToken ct = default)
    {
        var attempts = await _uow.Quizzes.GetAllAttemptsByUserAsync(query.UserId, ct);

        // 🆕 (2026-08-29) NF-P-06 — SRS đặt mốc 500ms cho 50 lượt làm bài
        WeaknessReportDto report;
        using (PerfTimer.Start(_logger, "NF-P-06 WeaknessAnalysis", 500))
        {
            report = BuildReport(attempts);
        }

        // 🆕 (2026-08-25) STEP 4.5 — 2 chỉ số cần I/O riêng (UserActivityLog), nên KHÔNG đưa vào
        // BuildReport (hàm thuần, WeaknessSnapshotJob dùng lại cho batch hàng đêm — không nên
        // gánh thêm query DB ở đó). Tham khảo AIRefreshService của EduRAG (best-hour +
        // engagement-based risk), nhưng ActivityLogRepository của Zenith đã có sẵn 2 method
        // (GetBestStudyHourAsync/CountRecentAsync) từ trước — chỉ là chưa ai gọi tới.
        report.BestStudyHour = await _uow.ActivityLogs.GetBestStudyHourAsync(query.UserId, ct);

        if (attempts.Count > 0 && (DateTime.UtcNow - attempts[0].CompletedAt).TotalDays > 7)
        {
            var recentActivity7d = await _uow.ActivityLogs.CountRecentAsync(query.UserId, 7, ct);
            if (recentActivity7d == 0)
            {
                report.PatternsDetected.Add("LowRecentActivity");
                report.RiskScore = Math.Clamp(report.RiskScore + 10, 0, 100);
                report.RiskLevel = report.RiskScore >= 65 ? RiskLevel.High : report.RiskScore >= 35 ? RiskLevel.Medium : RiskLevel.Safe;
                report.Suggestions.Insert(0, new SuggestionDto
                {
                    Priority = 65, Emoji = "👋", PatternName = "LowRecentActivity",
                    Title = "Đã hơn 1 tuần bạn chưa quay lại học",
                    Action = "Duy trì thói quen học đều đặn giúp ghi nhớ tốt hơn nhiều so với học dồn. Dành 10-15 phút hôm nay để ôn lại flashcard hoặc làm 1 quiz ngắn nhé."
                });
                report.Suggestions = report.Suggestions.Take(2).ToList(); // giữ đúng quy tắc top-2 gợi ý
            }
        }

        // STEP 5 — Lưu WeaknessSnapshot (lịch sử để vẽ biểu đồ xu hướng theo thời gian)
        //
        // 🔧 (2026-09-01) THÊM ĐIỀU KIỆN CHỐNG GHI DÀY. Trước đây mỗi lần MỞ TRANG Phân tích là
        // ghi thêm một snapshot. Khi chưa ai đọc bảng này thì đó chỉ là rác âm thầm; nhưng giờ
        // biểu đồ xu hướng đọc chính bảng này, nên hành vi cũ sinh ra lỗi thật: mở trang 10 lần
        // trong một buổi chiều là 10 điểm chồng lên nhau ở cùng một ngày, còn bảng thì phình
        // theo số lần xem chứ không theo tiến độ học.
        //
        // Ngưỡng 6 giờ: đủ thưa để không phình, vẫn đủ dày để một buổi học có tiến bộ rõ rệt
        // được ghi nhận trong ngày. Job chạy 2 giờ sáng vẫn ghi bình thường vì lúc đó chắc chắn
        // đã quá 6 giờ kể từ lần xem gần nhất.
        var latest = await _uow.WeaknessSnapshots.GetLatestAsync(query.UserId, ct);
        var duGianCach = latest == null || (DateTime.UtcNow - latest.SnapshotDate).TotalHours >= SnapshotMinIntervalHours;

        if (duGianCach)
        {
            await _uow.WeaknessSnapshots.AddAsync(BuildSnapshot(query.UserId, report), ct);
            await _uow.SaveChangesAsync(ct);
        }

        return Result<WeaknessReportDto>.Success(report);
    }

    /// <summary>
    /// Dựng WeaknessSnapshot entity từ report đã tính — tách riêng để WeaknessSnapshotJob
    /// (batch hàng ngày, ♻️ AIRefreshService pattern EduRAG) dùng lại được, không lặp code.
    /// </summary>
    public static WeaknessSnapshot BuildSnapshot(Guid userId, WeaknessReportDto report) => new()
    {
        UserId = userId,
        SnapshotDate = DateTime.UtcNow,
        // 🆕 (2026-09-20, đợt 17) Đóng dấu thang đo. Xem WeaknessSnapshot.ScaleVersion để biết
        // vì sao: thiếu dấu này thì ảnh chụp thang thô và thang hiệu chỉnh nằm lẫn, không phân
        // biệt được, và biểu đồ xu hướng vẽ hai loại số lên cùng một trục.
        ScaleVersion = WeaknessSnapshotScale.Current,
        // 🔧 (2026-09-19, đợt 16) GHI TỈ LỆ ĐÃ HIỆU CHỈNH, không ghi tỉ lệ thô.
        //
        // Ảnh chụp này là thứ DUY NHẤT dùng để so "kỳ trước": biểu đồ xu hướng đọc nó, và kế
        // hoạch ôn tập lấy nó làm PreviousAccuracyPercent rồi trừ đi con số hiện tại. Từ đợt
        // này hai nơi kia đều dùng tỉ lệ đã trừ may rủi, nên nếu ảnh chụp vẫn ghi tỉ lệ thô thì
        // phép trừ là "đã hiệu chỉnh trừ thô" — luôn âm (trừ may rủi kéo xuống 25 điểm với câu
        // bốn phương án, 50 điểm với câu Đúng/Sai). Hệ quả: MỌI chủ đề bị gắn nhãn "đang tụt"
        // và cộng thêm điểm ưu tiên, tức là cả bảng xếp hạng ôn tập sai.
        //
        // Ảnh chụp cũ (ghi tỉ lệ thô) sẽ gây lệch đúng MỘT lần so sánh rồi tự hết, vì ảnh sau
        // đã cùng thang đo.
        WeakTopicsJson = JsonSerializer.Serialize(report.TopicStats.Where(t => t.IsConfident && t.UpperBound < 70)
            .Select(t => new { topic = t.Topic, accuracyPct = t.AdjustedPercent })),
        TopicScoresJson = JsonSerializer.Serialize(report.TopicStats.ToDictionary(t => t.Topic, t => t.AdjustedPercent)),
        RiskScore = report.RiskScore,
        RiskLevel = report.RiskLevel,
        SuggestionsJson = JsonSerializer.Serialize(report.Suggestions),
        PatternsDetectedJson = JsonSerializer.Serialize(report.PatternsDetected)
    };

    /// <summary>
    /// 🆕 (2026-09-18, đợt 15) Xác suất ĐOÁN BỪA TRÚNG của một câu.
    ///
    /// Đây là thứ bản cũ bỏ qua hoàn toàn, và nó làm sai lệch mọi kết luận: trắc nghiệm bốn
    /// phương án thì nhắm mắt chọn cũng được 25%, câu Đúng/Sai được 50%. Ngưỡng "chưa có nền"
    /// đặt ở 40% nghĩa là người không biết gì làm bài Đúng/Sai vẫn được tô XANH.
    ///
    /// Đếm phương án từ OptionsJson chứ không giả định luôn có bốn: quiz sinh bằng AI thỉnh
    /// thoảng ra ba phương án, và câu Đúng/Sai chỉ có hai.
    /// </summary>
    /// <summary>
    /// Xác suất ĐOÁN TRÚNG của một câu. Công khai (đợt 16) để kế hoạch ôn tập dùng CHUNG một
    /// luật — chép tay sang nơi khác là cách chắc chắn để hai màn hình nói hai con số.
    /// </summary>
    public static double MayRuiCuaCau(Question q)
    {
        if (q.Type == QuestionType.FillInBlank) return 0;
        if (q.Type == QuestionType.TrueFalse) return 0.5;

        var soPhuongAn = 0;
        try
        {
            if (!string.IsNullOrWhiteSpace(q.OptionsJson))
                soPhuongAn = JsonSerializer.Deserialize<List<string>>(q.OptionsJson)?.Count ?? 0;
        }
        catch (JsonException) { soPhuongAn = 0; }

        // Không đọc được danh sách phương án ⇒ lùi về giả định bốn phương án, đúng với đại đa
        // số câu do AI sinh. Trả 0 ở đây sẽ ngấm ngầm tắt hẳn việc trừ may rủi.
        return MasteryEstimate.ChanceFromOptionCount(soPhuongAn >= 2 ? soPhuongAn : 4);
    }

    /// <summary>
    /// Tính toán thuần từ danh sách QuizAttempt (đã sắp xếp CompletedAt GIẢM DẦN — khớp
    /// IQuizRepository.GetAllAttemptsByUserAsync) — không đụng DB, dùng lại được cho cả
    /// GetWeaknessReportQueryHandler (interactive) và WeaknessSnapshotJob (batch hàng ngày).
    /// </summary>
    public static WeaknessReportDto BuildReport(IReadOnlyList<QuizAttempt> attemptsDesc)
    {
        var report = new WeaknessReportDto { GeneratedAt = DateTime.UtcNow };
        if (attemptsDesc.Count == 0) return report; // Chưa làm quiz nào → Safe/rỗng mặc định

        var attemptsAsc = attemptsDesc.OrderBy(a => a.CompletedAt).ToList();

        // ── STEP 0 — 🆕 (2026-09-18, đợt 15) GOM TÊN CHỦ ĐỀ TRƯỚC KHI ĐẾM ─────────────────
        //
        // Topic là chuỗi tự do do mô hình đặt, mỗi lần sinh quiz một kiểu. Đếm theo chuỗi thô
        // thì "Chuẩn hoá" / "Chuẩn hoá dữ liệu" / "Chuẩn hóa" thành ba chủ đề, mỗi cái một mẫu
        // số bé tí — và vì báo cáo luôn lấy chủ đề ĐIỂM THẤP NHẤT làm "yếu nhất", việc vỡ vụn
        // không làm nhiễu đối xứng mà kéo kết luận lệch hẳn về phía "bạn yếu".
        // Xem TopicCanonicalizer.
        var bangChuDe = TopicCanonicalizer.BuildMap(
            attemptsAsc.SelectMany(a => a.Quiz.Questions).Select(q => q.Topic));

        // ── STEP 1 — N-Topic Analysis (🆕 thay 2-topic cứng của EduRAG) ──────────────────
        var topicCorrect = new Dictionary<string, int>();
        var topicTotal = new Dictionary<string, int>();
        var topicLastSeen = new Dictionary<string, DateTime>();

        // 🆕 Chứng cứ thô cho ước lượng có khoảng tin cậy: mỗi lần trả lời kèm ngày và mức may rủi.
        var chungCu = new Dictionary<string, List<MasteryEstimate.Response>>();

        // 🆕 Chứng cứ cho mô hình Rasch: (độ khó câu, đúng/sai). Độ khó lấy từ số liệu hiệu
        // chuẩn thật nếu có, không thì lùi về nhãn của AI — xem AbilityEstimator.DifficultyOf.
        var chungCuIrt = new Dictionary<string, List<Zenith.Application.Features.Quizzes.AbilityEstimator.Response>>();
        // Mốc thời gian là BÂY GIỜ, không phải lượt làm gần nhất: lấy lượt gần nhất làm mốc thì
        // một người bỏ học hai tháng vẫn thấy dữ liệu của mình "tươi nguyên" — đúng cái bẫy mà
        // trọng số thời gian sinh ra để tránh.
        var mocBayGio = DateTime.UtcNow;

        foreach (var attempt in attemptsAsc)
        {
            Dictionary<Guid, string> answers;
            try
            {
                answers = string.IsNullOrWhiteSpace(attempt.AnswersJson)
                    ? new Dictionary<Guid, string>()
                    : (JsonSerializer.Deserialize<Dictionary<Guid, string>>(attempt.AnswersJson) ?? new Dictionary<Guid, string>());
            }
            catch { answers = new Dictionary<Guid, string>(); }

            // Guard null cho Quiz/Questions, khớp với DistractorAnalysis và ExplainMisconceptions:
            // hôm nay kho luôn Include(Quiz.Questions) nên không thể null, nhưng chỉ cần thêm một
            // bộ lọc mềm-xoá cho Quiz là cả trang Phân tích ném NullReference trong khi hai
            // endpoint kia vẫn chạy — một kiểu hỏng lệch rất khó lần.
            foreach (var q in attempt.Quiz?.Questions ?? new List<Zenith.Domain.Entities.Question>())
            {
                var topic = TopicCanonicalizer.Canonical(bangChuDe, q.Topic);

                // 🔧 (2026-09-02, đợt 3) BỎ QUA câu chưa từng được hỏi trong bài THÍCH ỨNG.
                // Trước đây mọi câu trong Quiz.Questions đều được tính, kể cả những câu nằm
                // trong kho dự trữ mà người học không hề nhìn thấy — mỗi bài thích ứng vì thế
                // đóng góp thêm vài "câu sai" không có thật, kéo tụt độ chính xác chủ đề và
                // đẩy điểm rủi ro lên. Đây là nơi THỨ BA cùng một luật bị sót (hai nơi kia đã
                // sửa khi làm chế độ thích ứng), nên nay luật nằm ở AttemptScoring dùng chung.
                // 🔧 (2026-09-19, đợt 16) ShouldDiagnose chứ không phải ShouldCount: câu chưa kịp
                // làm vì HẾT GIỜ không được tính là "không biết". Xem AttemptScoring.ShouldDiagnose.
                var wasAnswered = answers.TryGetValue(q.Id, out var selected);
                if (!AttemptScoring.ShouldDiagnose(attempt.Quiz?.IsAdaptive ?? false, wasAnswered, attempt.RanOutOfTime))
                    continue;

                // 🔧 (2026-09-02, đợt 4) Cùng luật chấm với lúc nộp bài (AnswerMatcher).
                // Nếu chỗ này còn so sánh chuỗi thô thì mọi câu điền khuyết gõ khác hoa/thường
                // đều bị tính SAI ở đây, và biểu đồ radar báo người học yếu hơn thực tế.
                bool correct = Zenith.Application.Features.Quizzes.AnswerMatcher
                    .IsCorrect(q.Type, selected, q.CorrectAnswer);

                topicTotal[topic] = topicTotal.GetValueOrDefault(topic) + 1;
                if (correct) topicCorrect[topic] = topicCorrect.GetValueOrDefault(topic) + 1;
                topicLastSeen[topic] = attempt.CompletedAt; // duyệt theo thứ tự tăng dần → ghi đè = lần gần nhất

                // 🆕 Ghi lại chứng cứ có ngày tháng và mức may rủi của CHÍNH câu đó: câu bốn
                // phương án đoán bừa trúng 25%, câu Đúng/Sai trúng 50%, điền khuyết 0%.
                if (!chungCu.TryGetValue(topic, out var ds)) chungCu[topic] = ds = new List<MasteryEstimate.Response>();
                ds.Add(new MasteryEstimate.Response(
                    correct,
                    Math.Max(0, (mocBayGio - attempt.CompletedAt).TotalDays),
                    MayRuiCuaCau(q)));

                if (!chungCuIrt.TryGetValue(topic, out var dsIrt))
                    chungCuIrt[topic] = dsIrt = new List<Zenith.Application.Features.Quizzes.AbilityEstimator.Response>();
                dsIrt.Add(new Zenith.Application.Features.Quizzes.AbilityEstimator.Response(
                    Zenith.Application.Features.Quizzes.AbilityEstimator.DifficultyOf(q), correct));
            }
        }

        report.TopicStats = topicTotal.Select(kv =>
        {
            var uocLuong = MasteryEstimate.For(chungCu.GetValueOrDefault(kv.Key));

            // θ và sai số của nó. Quy θ về "% dự đoán trên câu độ khó trung bình" (b = 0) để
            // giao diện có một con số đọc được — logit là ngôn ngữ của mô hình, không phải của
            // người học.
            var (theta, saiSo) = Zenith.Application.Features.Quizzes.AbilityEstimator
                .EstimateWithError(chungCuIrt.GetValueOrDefault(kv.Key) ?? new());
            var duDoan = Zenith.Application.Features.Quizzes.ItemCalibration.Probability(theta, 0.0) * 100;

            return new TopicStatDto
            {
                Topic = kv.Key,
                TotalQuestions = kv.Value,
                CorrectCount = topicCorrect.GetValueOrDefault(kv.Key),
                AccuracyPercent = kv.Value > 0 ? Math.Round((double)topicCorrect.GetValueOrDefault(kv.Key) / kv.Value * 100, 1) : 0,
                AdjustedPercent = uocLuong.Adjusted,
                LowerBound = uocLuong.Lower,
                UpperBound = uocLuong.Upper,
                EffectiveCount = uocLuong.EffectiveCount,
                IsConfident = uocLuong.IsConfident,
                Confidence = MasteryEstimate.ConfidenceLabel(uocLuong),
                AbilityTheta = Math.Round(theta, 3),
                AbilityError = Math.Round(saiSo, 3),
                PredictedPercent = Math.Round(duDoan, 1)
            };
        }).OrderBy(t => t.Topic).ToList();

        // ── STEP 2 — 8 Detection Patterns (♻️ EduRAG.AIService, priority theo README) ────
        var now = DateTime.UtcNow;
        var patterns = new List<(string Name, int Priority, SuggestionDto Suggestion, int RiskPoints)>();

        // ① IsSuspectedGuessing (100): 2 lần gần nhất đều TimeTaken<45s VÀ score<60
        var last2 = attemptsDesc.Take(2).ToList();
        if (last2.Count == 2 && last2.All(a => a.TimeTakenSeconds < 45 && a.Score < 60))
        {
            patterns.Add(("IsSuspectedGuessing", 100, new SuggestionDto
            {
                Priority = 100, Emoji = "🎯", PatternName = "IsSuspectedGuessing",
                Title = "Có vẻ bạn đang đoán đáp án",
                Action = "2 bài quiz gần nhất bạn làm rất nhanh (dưới 45 giây/bài) nhưng điểm chưa cao. Hãy đọc kỹ câu hỏi và từng đáp án trước khi chọn — tốc độ không quan trọng bằng độ chính xác."
            }, 20));
        }

        // ② FailStreak (90): 3 lần gần nhất liên tiếp đều score<50
        var last3 = attemptsDesc.Take(3).ToList();
        if (last3.Count == 3 && last3.All(a => a.Score < 50))
        {
            patterns.Add(("FailStreak", 90, new SuggestionDto
            {
                Priority = 90, Emoji = "🔥", PatternName = "FailStreak",
                Title = "3 bài liên tiếp dưới điểm trung bình",
                Action = "Bạn vừa trượt 3 bài quiz liên tiếp (dưới 50 điểm). Tạm dừng làm quiz mới, quay lại đọc tài liệu gốc hoặc ôn flashcard trước khi thử lại nhé."
            }, 25));
        }

        // ③ VeryWeakTopic (85) / ⑦ WeakTopic (60)
        //
        // 🔧 (2026-09-18, đợt 15) Xét trên CẬN TRÊN của khoảng tin cậy, và chỉ với chủ đề đã đủ
        // chứng cứ. Bản cũ lọc "≥ 2 câu" rồi so tỉ lệ thô, nên sai đúng hai câu là người học
        // nhận chữ đỏ "chủ đề này ĐANG RẤT YẾU (0%)" kèm lời khuyên đọc lại cả tài liệu — trong
        // khi một người thật sự đúng 70% vẫn rơi vào 0/2 với xác suất 9%. Lời cảnh báo nổ liên
        // tục với người chẳng yếu gì cả là cách nhanh nhất để họ thôi tin cả tính năng.
        // Sắp xếp theo cận trên (bi quan nhất trước) thay vì theo tỉ lệ thô.
        var worstTopic = report.TopicStats
            .Where(t => t.IsConfident)
            .OrderBy(t => t.UpperBound)
            .ThenBy(t => t.AdjustedPercent)
            .FirstOrDefault();

        if (worstTopic != null && worstTopic.UpperBound < 40)
        {
            patterns.Add(("VeryWeakTopic", 85, new SuggestionDto
            {
                Priority = 85, Emoji = "🚨", PatternName = "VeryWeakTopic",
                Title = $"Chủ đề \"{worstTopic.Topic}\" đang rất yếu ({worstTopic.AdjustedPercent:F0}%)",
                Action = $"Sau khi trừ phần may rủi, bạn chỉ đúng khoảng {worstTopic.LowerBound:F0}–{worstTopic.UpperBound:F0}% câu về \"{worstTopic.Topic}\" ({worstTopic.TotalQuestions} câu). Nên ưu tiên ôn lại chủ đề này trước — tạo thêm flashcard hoặc đọc lại tài liệu gốc phần này."
            }, 20));
        }
        else if (worstTopic != null && worstTopic.UpperBound < 70)
        {
            patterns.Add(("WeakTopic", 60, new SuggestionDto
            {
                Priority = 60, Emoji = "📉", PatternName = "WeakTopic",
                Title = $"Chủ đề \"{worstTopic.Topic}\" cần ôn thêm ({worstTopic.AdjustedPercent:F0}%)",
                Action = $"Chủ đề \"{worstTopic.Topic}\" đang ở khoảng {worstTopic.LowerBound:F0}–{worstTopic.UpperBound:F0}% trên {worstTopic.TotalQuestions} câu. Làm thêm 1 quiz ngắn hoặc ôn flashcard về chủ đề này sẽ giúp cải thiện."
            }, 10));
        }

        // ④ DetectScoreTrend (80 nếu giảm / 30 nếu tăng): avg(3 gần nhất) so avg(3 liền trước)
        if (attemptsDesc.Count >= 6)
        {
            var recent3 = attemptsDesc.Take(3).Average(a => a.Score);
            var prev3 = attemptsDesc.Skip(3).Take(3).Average(a => a.Score);
            var delta = recent3 - prev3;

            // 🔧 (2026-09-18) Ngưỡng ±1 ĐIỂM trên thang 100 là nhiễu chứ không phải xu hướng:
            // trung bình 3 bài đi từ 84 xuống 83 từng đủ để hệ thống tuyên bố "điểm đang giảm"
            // và cộng 15 điểm rủi ro. Bài 10 câu thì mỗi câu đã là 10 điểm, nên chênh lệch dưới
            // một câu (≈ 3.3 điểm trên trung bình 3 bài) không nói lên điều gì.
            const double NguongXuHuong = 5.0;
            if (delta <= -NguongXuHuong)
            {
                patterns.Add(("DetectScoreTrend", 80, new SuggestionDto
                {
                    Priority = 80, Emoji = "📉", PatternName = "DetectScoreTrend",
                    Title = "Điểm số đang có xu hướng giảm",
                    Action = $"3 bài gần nhất trung bình {recent3:F0} điểm, thấp hơn 3 bài trước đó ({prev3:F0} điểm). Xem lại phần nào đang khó và dành thêm thời gian ôn tập phần đó."
                }, 15));
            }
            else if (delta >= NguongXuHuong)
            {
                patterns.Add(("DetectScoreTrend", 30, new SuggestionDto
                {
                    Priority = 30, Emoji = "📈", PatternName = "DetectScoreTrend",
                    Title = "Điểm số đang cải thiện tốt!",
                    Action = $"3 bài gần nhất trung bình {recent3:F0} điểm, cao hơn 3 bài trước đó ({prev3:F0} điểm). Tiếp tục duy trì nhịp độ ôn tập này nhé!"
                }, -10));
            }
        }

        // ⑤ IsPlateauing (75): 5 lần gần nhất, variance<1.5, avg trong [50,80)
        if (attemptsDesc.Count >= 5)
        {
            var last5 = attemptsDesc.Take(5).Select(a => (double)a.Score).ToList();
            var avg5 = last5.Average();
            var variance = last5.Sum(s => (s - avg5) * (s - avg5)) / last5.Count;
            // 🔧 (2026-09-18) Ngưỡng cũ variance < 1.5 nghĩa là độ lệch chuẩn < 1.22 điểm. Bài
            // 10 câu chỉ cho điểm bội số của 10, nên phương sai hoặc bằng 0 hoặc ≥ 16 — luật cũ
            // gần như chỉ chạy khi cả năm bài TRÙNG ĐIỂM y hệt, tức là gần như không bao giờ.
            // 60 tương đương độ lệch chuẩn ≈ 7.7 điểm: thật sự đang đi ngang.
            if (variance < 60 && avg5 >= 50 && avg5 < 80)
            {
                patterns.Add(("IsPlateauing", 75, new SuggestionDto
                {
                    Priority = 75, Emoji = "〰️", PatternName = "IsPlateauing",
                    Title = "Điểm số đang chững lại",
                    Action = $"5 bài gần nhất đều quanh mức {avg5:F0} điểm, không tăng cũng không giảm. Thử đổi cách ôn — học chủ đề mới hoặc tăng độ khó câu hỏi — để phá vỡ trạng thái chững."
                }, 10));
            }
        }

        // ⑥ IsBursting (70): ≥4 bài trong 8h gần nhất, tuần trước đó trung bình ≤1 bài/ngày
        var last8hStart = now.AddHours(-8);
        var countLast8h = attemptsDesc.Count(a => a.CompletedAt >= last8hStart);
        var countPriorWeek = attemptsDesc.Count(a => a.CompletedAt < last8hStart && a.CompletedAt >= last8hStart.AddDays(-7));
        if (countLast8h >= 4 && countPriorWeek <= 7)
        {
            patterns.Add(("IsBursting", 70, new SuggestionDto
            {
                Priority = 70, Emoji = "⚡", PatternName = "IsBursting",
                Title = "Bạn đang học dồn dập",
                Action = $"Bạn vừa làm {countLast8h} bài quiz chỉ trong 8 giờ — nhiều hơn hẳn nhịp độ bình thường gần đây. Học dồn dễ giảm khả năng ghi nhớ lâu dài, hãy nghỉ giải lao giữa các bài."
            }, 10));
        }

        // ⑧ ForgottenKnowledge (45): topic từng học tốt (≥70%) nhưng >7 ngày chưa ôn lại
        var forgotten = report.TopicStats
            // 🔧 (2026-09-18) Xét trên ĐIỂM ƯỚC LƯỢNG đã trừ may rủi, và đòi đủ chứng cứ.
            // Không dùng cận dưới ở đây: 9/10 câu trắc nghiệm có cận dưới chỉ ~46%, trong khi rõ
            // ràng người học từng làm tốt chủ đề đó. Đây là lời nhắc ôn lại, không phải một tuyên
            // bố về trình độ, nên mức đòi hỏi bằng chứng thấp hơn là hợp lý.
            .Where(t => t.IsConfident && t.AdjustedPercent >= 70
                        && topicLastSeen.TryGetValue(t.Topic, out var last) && (now - last).TotalDays > 7)
            .OrderByDescending(t => now - topicLastSeen[t.Topic])
            .FirstOrDefault();
        if (forgotten != null)
        {
            var daysAgo = (int)(now - topicLastSeen[forgotten.Topic]).TotalDays;
            patterns.Add(("ForgottenKnowledge", 45, new SuggestionDto
            {
                Priority = 45, Emoji = "🧠", PatternName = "ForgottenKnowledge",
                Title = $"Đã lâu không ôn \"{forgotten.Topic}\"",
                Action = $"Bạn từng làm tốt chủ đề \"{forgotten.Topic}\" ({forgotten.AdjustedPercent:F0}%) nhưng đã {daysAgo} ngày chưa ôn lại. Kiến thức dễ quên theo thời gian — ôn lại 1 lượt flashcard để củng cố."
            }, 10));
        }

        // ⑨ TopicImbalance (55): chênh lệch giữa chủ đề tốt nhất và kém nhất > 30 điểm phần trăm.
        // 🆕 (2026-08-29) Đây là pattern thứ 8 mà SRS mục 5.2.1 liệt kê nhưng trước giờ CHƯA cài —
        // 7 pattern kia đã có, riêng cái này bị bỏ sót. Ý nghĩa khác VeryWeakTopic/WeakTopic:
        // hai cái đó nhìn từng chủ đề riêng lẻ so với ngưỡng tuyệt đối, còn cái này nhìn ĐỘ LỆCH
        // giữa các chủ đề — học lệch (giỏi hẳn mảng này, hổng hẳn mảng kia) là vấn đề riêng, có
        // thể xảy ra ngay cả khi mọi chủ đề đều trên 70%.
        // Chỉ xét chủ đề có ≥2 câu để 1 câu ăn may không tạo ra chênh lệch giả.
        var reliableTopics = report.TopicStats.Where(t => t.TotalQuestions >= 2).ToList();
        if (reliableTopics.Count >= 2)
        {
            var best  = reliableTopics.OrderByDescending(t => t.AccuracyPercent).First();
            var worst = reliableTopics.OrderBy(t => t.AccuracyPercent).First();
            var gap   = best.AccuracyPercent - worst.AccuracyPercent;

            if (gap > 30)
            {
                patterns.Add(("TopicImbalance", 55, new SuggestionDto
                {
                    Priority = 55, Emoji = "⚖️", PatternName = "TopicImbalance",
                    Title = $"Bạn đang học lệch giữa các chủ đề ({gap:F0}% chênh lệch)",
                    Action = $"Chủ đề \"{best.Topic}\" bạn đạt {best.AccuracyPercent:F0}% nhưng \"{worst.Topic}\" chỉ {worst.AccuracyPercent:F0}%. Dành thời gian cho \"{worst.Topic}\" để kiến thức đồng đều hơn — thi cử thường hỏi trải đều mọi chủ đề."
                }, 10));
            }
        }

        // ── STEP 3 — Risk Score (♻️ EduRAG AIRefreshService: cộng điểm từng yếu tố, clamp 0–100) ──
        var riskScore = Math.Clamp(patterns.Sum(p => p.RiskPoints), 0, 100);
        report.RiskScore = riskScore;
        report.RiskLevel = riskScore >= 65 ? RiskLevel.High : riskScore >= 35 ? RiskLevel.Medium : RiskLevel.Safe;
        report.PatternsDetected = patterns.Select(p => p.Name).ToList();

        // ── STEP 4 — Top 2 Suggestions (sort Priority desc) ──────────────────────────────
        report.Suggestions = patterns.OrderByDescending(p => p.Priority).Take(2).Select(p => p.Suggestion).ToList();

        return report;
    }
}
