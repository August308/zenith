using System.Runtime.CompilerServices;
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
                report.RiskLevel = RiskLevelOf(report.RiskScore);
                report.Suggestions.Insert(0, new SuggestionDto
                {
                    Priority = 65, Emoji = "👋", PatternName = "LowRecentActivity",
                    Title = "Đã hơn 1 tuần bạn chưa quay lại học",
                    Action = "Duy trì thói quen học đều đặn giúp ghi nhớ tốt hơn nhiều so với học dồn. Dành 10-15 phút hôm nay để ôn lại flashcard hoặc làm 1 quiz ngắn nhé."
                });
                report.Suggestions = report.Suggestions.Take(2).ToList(); // giữ đúng quy tắc top-2 gợi ý
            }
        }

        // STEP 5 — 🔧 (2026-11-25, đợt 45) ĐÃ BỎ việc lưu WeaknessSnapshot ở đây.
        //
        // Truy vấn này chạy trong GET /analysis. Ghi CSDL trong một GET sai ở hai chỗ: trình duyệt được phép tự gọi lại
        // GET (tải trước, khôi phục tab, bấm F5), và hai tab mở cùng lúc cùng qua phép kiểm "đã quá 6 giờ chưa" rồi cùng
        // ghi ⇒ hai điểm chồng nhau trên biểu đồ xu hướng (kiểm-rồi-ghi không khoá). Ảnh điểm yếu chỉ ĐỔI khi có lượt làm
        // bài mới, nên nay được ghi đúng lúc đó — SubmitQuizCommandHandler gọi RecordSnapshotIfDueAsync sau khi lưu lượt
        // làm — cộng với WeaknessSnapshotJob lúc 2 giờ sáng như cũ. Trang Phân tích giờ chỉ ĐỌC.
        return Result<WeaknessReportDto>.Success(report);
    }

    /// <summary>
    /// 🆕 (2026-11-25, đợt 45) Ghi một ảnh điểm yếu nếu đã đủ <see cref="SnapshotMinIntervalHours"/> giờ kể từ ảnh gần nhất.
    /// Gọi SAU khi một lượt làm bài đã được lưu (SubmitQuizCommandHandler) — đó là lúc duy nhất ảnh có thể khác ảnh trước.
    ///
    /// Luật 6 giờ giữ nguyên từ đợt 2026-09-01: đủ thưa để bảng không phình theo số lần nộp, đủ dày để một buổi học tiến
    /// bộ rõ được ghi nhận trong ngày. Kiểm ảnh gần nhất TRƯỚC (một câu SQL rẻ) rồi mới nạp lượt làm bài — phần lớn lần
    /// nộp dừng ở bước kiểm đó. Không nạp hoạt động 7 ngày gần nhất như HandleAsync: người vừa nộp bài thì chắc chắn
    /// không thuộc mẫu "lâu không quay lại".
    /// </summary>
    public static async Task RecordSnapshotIfDueAsync(IUnitOfWork uow, Guid userId, CancellationToken ct = default)
    {
        var latest = await uow.WeaknessSnapshots.GetLatestAsync(userId, ct);
        if (latest != null && (DateTime.UtcNow - latest.SnapshotDate).TotalHours < SnapshotMinIntervalHours) return;

        var attempts = await uow.Quizzes.GetAllAttemptsByUserAsync(userId, ct);
        if (attempts.Count == 0) return;
        await uow.WeaknessSnapshots.AddAsync(BuildSnapshot(userId, BuildReport(attempts)), ct);
        await uow.SaveChangesAsync(ct);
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
        // 🔧 (đợt 46) "Yếu" = NeedsWork — cùng định nghĩa với hồ sơ điểm yếu (trước: cận trên < 70, chặt hơn hồ sơ).
        WeakTopicsJson = JsonSerializer.Serialize(report.TopicStats.Where(t => t.NeedsWork)
            .Select(t => new { topic = t.Topic, accuracyPct = t.AdjustedPercent })),
        // 🔧 (2026-12-10, đợt 51) Chỉ lưu chủ đề ĐỦ chứng cứ. Ảnh chụp là mốc so sánh của biểu đồ xu hướng, mũi tên ↑↓ ở kế
        // hoạch ôn tập và báo cáo tuần — lưu cả "100% từ 2 câu" thì lần sau biểu đồ báo "tụt nhiều nhất: −44%" cho một chủ
        // đề chưa từng đo được. Radar cũng không vẽ những chủ đề đó (đợt 51).
        TopicScoresJson = JsonSerializer.Serialize(report.TopicStats.Where(t => t.IsConfident).ToDictionary(t => t.Topic, t => t.AdjustedPercent)),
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
        // 🔧 (đợt 46) Một luật duy nhất cho xác suất đoán trúng — LearningEvidence.ChanceOf. Không đọc được danh sách phương
        // án ⇒ lùi về giả định bốn phương án, đúng với đại đa số câu do AI sinh (trả 0 sẽ ngấm ngầm tắt việc trừ may rủi).
        => LearningEvidence.ChanceOf(q.Type, LearningEvidence.DocPhuongAn(q.OptionsJson).Count);

    // ── 🆕 (2026-11-30, đợt 46) Nhớ báo cáo theo đối tượng danh sách lượt làm bài ─────────────────────────────────────
    //
    // Một lần mở trang Phân tích gọi BuildReport ở ba, bốn nơi (báo cáo, gốc rễ tiên quyết trong hồ sơ, kế hoạch học, lời
    // nhắc) với CÙNG một danh sách (RequestReadCache) — trước đây mỗi nơi dựng lại từ đầu. Nay dựng một lần, và mỗi nơi
    // nhận BẢN SAO cấp trên (danh sách mới) vì HandleAsync còn chèn gợi ý "lâu không quay lại" vào báo cáo của nó. Chữ ký
    // nội dung + hạn 5 phút: danh sách bị sửa tại chỗ, hoặc được giữ lâu ở đâu đó, không trả về báo cáo cũ.
    private sealed record ReportMemo(long Signature, DateTime At, WeaknessReportDto Report);
    private static readonly ConditionalWeakTable<object, ReportMemo> NhoBaoCao = new();
    public const int ReportMemoMinutes = 5;

    /// <summary>Ngưỡng mức rủi ro — một chỗ duy nhất (HandleAsync cũng dùng khi cộng điểm "lâu không quay lại").</summary>
    public static RiskLevel RiskLevelOf(double score) => score >= 65 ? RiskLevel.High : score >= 35 ? RiskLevel.Medium : RiskLevel.Safe;

    /// <summary>
    /// Tính toán thuần từ danh sách QuizAttempt (đã sắp xếp CompletedAt GIẢM DẦN — khớp
    /// IQuizRepository.GetAllAttemptsByUserAsync) — không đụng DB, dùng lại được cho cả
    /// GetWeaknessReportQueryHandler (interactive) và WeaknessSnapshotJob (batch hàng ngày).
    /// 🔧 (đợt 46) Có nhớ theo danh sách — xem NhoBaoCao.
    /// </summary>
    public static WeaknessReportDto BuildReport(IReadOnlyList<QuizAttempt> attemptsDesc)
    {
        var bay = DateTime.UtcNow;
        if (attemptsDesc is null || attemptsDesc.Count == 0) return new WeaknessReportDto { GeneratedAt = bay };
        var ky = LearningEvidence.SignatureOf(attemptsDesc);
        if (NhoBaoCao.TryGetValue(attemptsDesc, out var m) && m.Signature == ky && (bay - m.At).TotalMinutes < ReportMemoMinutes)
            return BanSao(m.Report);
        var r = BuildReport(attemptsDesc, bay);
        NhoBaoCao.AddOrUpdate(attemptsDesc, new ReportMemo(ky, bay, r));
        return BanSao(r);
    }

    private static WeaknessReportDto BanSao(WeaknessReportDto r) => new()
    {
        TopicStats = r.TopicStats.ToList(),
        Suggestions = r.Suggestions.ToList(),
        RiskScore = r.RiskScore,
        RiskLevel = r.RiskLevel,
        PatternsDetected = r.PatternsDetected.ToList(),
        GeneratedAt = r.GeneratedAt,
        BestStudyHour = r.BestStudyHour,
        Evidence = r.Evidence,
        Guessing = r.Guessing,
        Forecast = r.Forecast,
    };

    /// <summary>
    /// Bản thuần có "bây giờ" là tham số (test, mô phỏng, đánh giá mô hình).
    ///
    /// 🔧 (2026-11-30, đợt 46) Đọc từ LỚP BẰNG CHỨNG (LearningEvidence) thay vì tự duyệt AnswersJson:
    ///   • Mức nắm, IRT chỉ dùng LẦN ĐẦU gặp mỗi câu gốc. Nộp lại cả bài ngay sau khi xem đáp án, hay làm lại bản sao
    ///     câu sai, không còn làm chủ đề "hết yếu" chỉ sau một cú bấm.
    ///   • Câu trả lời nhanh hơn thời gian đọc đề, hoặc đúng mà tự báo "phân vân", được tính nửa sức nặng.
    ///   • Chuỗi điểm (trượt liên tiếp, xu hướng, chững) chỉ xét lượt ĐẦU của bài thường — bỏ bài làm lại, lần nộp lại,
    ///     lượt kiểm của vòng chữa.
    ///   • "Đoán bừa" theo kiểm định nhị thức trên câu nhanh-hơn-đọc-đề (GuessAnalysis), không còn "dưới 45 giây cả bài".
    ///   • "Đã lâu không ôn" theo mô hình trí nhớ FSRS (TopicMemory), không còn "quá 7 ngày".
    /// </summary>
    public static WeaknessReportDto BuildReport(IReadOnlyList<QuizAttempt> attemptsDesc, DateTime nowUtc)
    {
        var report = new WeaknessReportDto { GeneratedAt = nowUtc };
        if (attemptsDesc is null || attemptsDesc.Count == 0) return report; // Chưa làm quiz nào → Safe/rỗng mặc định

        // ── STEP 0 — Bằng chứng (gom tên chủ đề, câu gốc, lần gặp) — xem LearningEvidence ───────────────────────────
        // Gom tên chủ đề (TopicCanonicalizer, đợt 15), bỏ câu chưa được hỏi trong bài thích ứng (đợt 3), không tính câu
        // chưa kịp làm vì hết giờ (đợt 16), chấm bằng AnswerMatcher (đợt 4) — bốn luật cũ nay nằm trong LearningEvidence.
        var bc = LearningEvidence.For(attemptsDesc);
        var chuoi = bc.AttemptsDesc.Where(a => a.CountsForScoreChain).ToList();
        report.Evidence = new EvidenceSummaryDto
        {
            FirstExposures = bc.Items.Count(i => i.IsFirstExposure),
            DelayedRepeats = bc.Items.Count(i => i.IsDelayedRepeat),
            SameDayRepeats = bc.Items.Count(i => i.IsSameDayRepeat),
            TotalAttempts = bc.AttemptsDesc.Count,
            ChainAttempts = chuoi.Count,
        };

        // ── STEP 1 — N-Topic Analysis (🆕 thay 2-topic cứng của EduRAG) ──────────────────
        // Mốc thời gian là BÂY GIỜ, không phải lượt làm gần nhất: lấy lượt gần nhất làm mốc thì
        // một người bỏ học hai tháng vẫn thấy dữ liệu của mình "tươi nguyên" — đúng cái bẫy mà
        // trọng số thời gian sinh ra để tránh.
        var theoChuDe = bc.Items.GroupBy(i => i.Topic).ToDictionary(g => g.Key, g => g.ToList());
        report.TopicStats = theoChuDe.Select(kv => TopicStat(kv.Key, kv.Value, nowUtc)).OrderBy(t => t.Topic).ToList();

        // ── STEP 2 — Detection Patterns (♻️ EduRAG.AIService, priority theo README) ────
        var now = nowUtc;
        var patterns = new List<(string Name, int Priority, SuggestionDto Suggestion, int RiskPoints)>();

        // ① IsSuspectedGuessing (100)
        // 🔧 (đợt 46) Luật cũ "2 bài gần nhất đều dưới 45 giây VÀ dưới 60 điểm" gắn nhãn theo thời gian CẢ BÀI, bất kể bài
        // 5 hay 20 câu, và bỏ qua mức may rủi. Nay: các câu trả lời nhanh hơn thời gian đọc đề trong 3 lượt gần nhất, và
        // tỉ lệ đúng của CHÍNH những câu đó không phân biệt được với chọn ngẫu nhiên (kiểm định nhị thức). Người giỏi làm
        // nhanh mà đúng nhiều thì ngược lại — được ghi nhận là thành thạo.
        // Chỉ xét câu gặp LẦN ĐẦU: làm lại câu vừa xem đáp án thì nhanh mà đúng là chuyện đương nhiên — tính vào đây sẽ
        // khen nhầm "thành thạo" người vừa bấm "Làm lại câu sai".
        var gan = bc.AttemptsDesc.Take(3).Select(a => a.AttemptId).ToHashSet();
        var doan = GuessAnalysis.Analyze(bc.Items.Where(i => gan.Contains(i.AttemptId) && i.IsFirstExposure && i.IsRapid)
            .Select(i => (i.Correct, i.Chance)));
        if (doan.Rapid > 0)
            report.Guessing = new GuessSummaryDto
            {
                RapidAnswers = doan.Rapid, RapidCorrect = doan.RapidCorrect, ChancePercent = Math.Round(doan.MeanChance * 100, 0),
                LooksLikeGuessing = doan.LooksLikeGuessing, LooksFluent = doan.LooksFluent,
            };
        if (doan.LooksLikeGuessing)
        {
            patterns.Add(("IsSuspectedGuessing", 100, new SuggestionDto
            {
                Priority = 100, Emoji = "🎯", PatternName = "IsSuspectedGuessing",
                Title = "Có vẻ bạn đang chọn đáp án khi chưa đọc hết đề",
                Action = $"{doan.Rapid} câu gần đây bạn trả lời nhanh hơn cả thời gian đọc đề, và chỉ đúng {doan.RapidCorrect}/{doan.Rapid} — sát mức chọn ngẫu nhiên ({doan.MeanChance * 100:0}%). Đọc hết đề và các phương án trước khi chọn; những câu này đang được tính nhẹ đi trong phân tích nên không kéo điểm của bạn xuống."
            }, 20));
        }
        else if (doan.LooksFluent)
        {
            patterns.Add(("FastAndAccurate", 20, new SuggestionDto
            {
                Priority = 20, Emoji = "⚡", PatternName = "FastAndAccurate",
                Title = "Nhanh mà vẫn chính xác",
                Action = $"{doan.RapidCorrect}/{doan.Rapid} câu bạn trả lời rất nhanh đều đúng — phần đó bạn đã thành thạo. Thử đề khó hơn hoặc chủ đề mới để tiến tiếp."
            }, -5));
        }

        // ② FailStreak (90): 3 lượt gần nhất (của chuỗi điểm) liên tiếp đều score<50
        var last3 = chuoi.Take(3).ToList();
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

        if (worstTopic != null && worstTopic.UpperBound < MasteryEstimate.WeakThreshold)
        {
            patterns.Add(("VeryWeakTopic", 85, new SuggestionDto
            {
                Priority = 85, Emoji = "🚨", PatternName = "VeryWeakTopic",
                Title = $"Chủ đề \"{worstTopic.Topic}\" đang rất yếu ({worstTopic.AdjustedPercent:F0}%)",
                Action = $"Sau khi trừ phần may rủi, bạn chỉ đúng khoảng {worstTopic.LowerBound:F0}–{worstTopic.UpperBound:F0}% câu về \"{worstTopic.Topic}\" ({worstTopic.TotalQuestions} câu lần đầu gặp). Nên ưu tiên ôn lại chủ đề này trước — tạo thêm flashcard hoặc đọc lại tài liệu gốc phần này."
            }, 20));
        }
        else if (worstTopic != null && worstTopic.UpperBound < MasteryEstimate.MasteryThreshold)
        {
            patterns.Add(("WeakTopic", 60, new SuggestionDto
            {
                Priority = 60, Emoji = "📉", PatternName = "WeakTopic",
                Title = $"Chủ đề \"{worstTopic.Topic}\" cần ôn thêm ({worstTopic.AdjustedPercent:F0}%)",
                Action = $"Chủ đề \"{worstTopic.Topic}\" đang ở khoảng {worstTopic.LowerBound:F0}–{worstTopic.UpperBound:F0}% trên {worstTopic.TotalQuestions} câu lần đầu gặp. Làm thêm 1 quiz ngắn hoặc ôn flashcard về chủ đề này sẽ giúp cải thiện."
            }, 10));
        }
        else
        {
            // 🆕 (đợt 46) "Chưa chắc": ước lượng dưới 70% nhưng khoảng vắt qua ngưỡng — bản cũ gọi là "Khá" màu xanh và im
            // lặng. Đây không phải lời cảnh báo mà là một việc cụ thể: vài câu MỚI là đủ chốt.
            var chuaChac = report.TopicStats.Where(t => t.Level == "Chưa chắc").OrderBy(t => t.AdjustedPercent).FirstOrDefault();
            if (chuaChac != null)
                patterns.Add(("UncertainTopic", 50, new SuggestionDto
                {
                    Priority = 50, Emoji = "❓", PatternName = "UncertainTopic",
                    Title = $"Chủ đề \"{chuaChac.Topic}\" chưa chắc (~{chuaChac.AdjustedPercent:F0}%)",
                    Action = $"Ước lượng khoảng {chuaChac.AdjustedPercent:F0}% nhưng khoảng tin cậy còn rộng ({chuaChac.LowerBound:F0}–{chuaChac.UpperBound:F0}%). Làm thêm khoảng 5 câu MỚI về \"{chuaChac.Topic}\" để chốt — làm lại câu cũ không giúp xác nhận, vì đó là đo trí nhớ đáp án."
                }, 5));
        }

        // ④ DetectScoreTrend (80 nếu giảm / 30 nếu tăng): avg(3 gần nhất) so avg(3 liền trước) — trên chuỗi điểm
        if (chuoi.Count >= 6)
        {
            var recent3 = chuoi.Take(3).Average(a => a.Score);
            var prev3 = chuoi.Skip(3).Take(3).Average(a => a.Score);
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

        // ⑤ IsPlateauing (75): 5 lượt gần nhất của chuỗi điểm, đi ngang trong [50,80)
        if (chuoi.Count >= 5)
        {
            var last5 = chuoi.Take(5).Select(a => (double)a.Score).ToList();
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

        // ⑥ IsBursting (70): ≥4 bài trong 8h gần nhất, tuần trước đó trung bình ≤1 bài/ngày — hành vi, nên đếm MỌI lượt
        var last8hStart = now.AddHours(-8);
        var countLast8h = bc.AttemptsDesc.Count(a => a.AtUtc >= last8hStart);
        var countPriorWeek = bc.AttemptsDesc.Count(a => a.AtUtc < last8hStart && a.AtUtc >= last8hStart.AddDays(-7));
        if (countLast8h >= 4 && countPriorWeek <= 7)
        {
            patterns.Add(("IsBursting", 70, new SuggestionDto
            {
                Priority = 70, Emoji = "⚡", PatternName = "IsBursting",
                Title = "Bạn đang học dồn dập",
                Action = $"Bạn vừa làm {countLast8h} bài quiz chỉ trong 8 giờ — nhiều hơn hẳn nhịp độ bình thường gần đây. Học dồn dễ giảm khả năng ghi nhớ lâu dài, hãy nghỉ giải lao giữa các bài."
            }, 10));
        }

        // ⑧ ForgottenKnowledge (45): chủ đề từng làm tốt mà mô hình trí nhớ dự báo đã phai
        // 🔧 (đợt 46) Luật cũ "≥ 70% và quá 7 ngày" nhắc MỌI chủ đề sau đúng một tuần — kể cả chủ đề đã ôn giãn cách năm
        // lần, trí nhớ còn bền hàng tháng. Nay hỏi FSRS: với lịch sử ôn này, hôm nay còn nhớ bao nhiêu (< 75% ⇒ nhắc).
        // "Từng làm tốt" xét trên tỉ lệ đã trừ may rủi KHÔNG giảm theo thời gian (đây là chuyện quá khứ), đòi ≥ 3 câu.
        var forgotten = report.TopicStats
            .Where(t => t.RetentionPercent is double r && r < ForgetRetentionPercent && t.TotalQuestions >= 3
                        && TungLamTot(theoChuDe[t.Topic]))
            .OrderBy(t => t.RetentionPercent)
            .FirstOrDefault();
        if (forgotten != null)
        {
            var daysAgo = forgotten.LastSeenUtc is DateTime l ? (int)(now - l).TotalDays : 0;
            patterns.Add(("ForgottenKnowledge", 45, new SuggestionDto
            {
                Priority = 45, Emoji = "🧠", PatternName = "ForgottenKnowledge",
                Title = $"\"{forgotten.Topic}\" đang phai dần",
                Action = $"Bạn từng làm tốt chủ đề \"{forgotten.Topic}\", nhưng sau {daysAgo} ngày không gặp lại, mô hình trí nhớ ước bạn chỉ còn nhớ khoảng {forgotten.RetentionPercent:0}%. Ôn một lượt ngắn ngay bây giờ giữ được lâu hơn nhiều so với đợi quên hẳn rồi học lại."
            }, 10));
        }

        // ⑨ TopicImbalance (55): chênh lệch giữa chủ đề tốt nhất và kém nhất > 30 điểm phần trăm.
        // 🆕 (2026-08-29) Đây là pattern thứ 8 mà SRS mục 5.2.1 liệt kê nhưng trước giờ CHƯA cài —
        // 7 pattern kia đã có, riêng cái này bị bỏ sót. Ý nghĩa khác VeryWeakTopic/WeakTopic:
        // hai cái đó nhìn từng chủ đề riêng lẻ so với ngưỡng tuyệt đối, còn cái này nhìn ĐỘ LỆCH
        // giữa các chủ đề — học lệch (giỏi hẳn mảng này, hổng hẳn mảng kia) là vấn đề riêng, có
        // thể xảy ra ngay cả khi mọi chủ đề đều trên 70%.
        // 🔧 (đợt 46) So trên ƯỚC LƯỢNG ĐÃ TRỪ MAY RỦI của chủ đề đủ chứng cứ (trước: tỉ lệ thô, "≥ 2 câu"), và đòi hai
        // khoảng tin cậy KHÔNG chồng nhau — "học lệch" là một khẳng định so sánh, phải chắc là hai chủ đề khác nhau thật.
        var reliableTopics = report.TopicStats.Where(t => t.IsConfident).ToList();
        if (reliableTopics.Count >= 2)
        {
            var best  = reliableTopics.OrderByDescending(t => t.AdjustedPercent).First();
            var worst = reliableTopics.OrderBy(t => t.AdjustedPercent).First();
            var gap   = best.AdjustedPercent - worst.AdjustedPercent;

            if (gap > 30 && best.LowerBound > worst.UpperBound)
            {
                patterns.Add(("TopicImbalance", 55, new SuggestionDto
                {
                    Priority = 55, Emoji = "⚖️", PatternName = "TopicImbalance",
                    Title = $"Bạn đang học lệch giữa các chủ đề ({gap:F0}% chênh lệch)",
                    Action = $"Chủ đề \"{best.Topic}\" bạn đạt khoảng {best.AdjustedPercent:F0}% nhưng \"{worst.Topic}\" chỉ khoảng {worst.AdjustedPercent:F0}%. Dành thời gian cho \"{worst.Topic}\" để kiến thức đồng đều hơn — thi cử thường hỏi trải đều mọi chủ đề."
                }, 10));
            }
        }

        // ⑩ 🆕 (đợt 46) AnswerMemorization (72): câu CŨ đúng nhiều mà câu MỚI cùng chủ đề vẫn sai nhiều — nhớ đáp án của
        // từng câu chứ chưa nắm chủ đề. Đây chính là ca mà việc đếm lần làm lại như bằng chứng độc lập che mất.
        var thuoc = report.TopicStats
            .Where(t => t.RepeatAnswers >= 3 && t.RepeatCorrect >= 0.8 * t.RepeatAnswers && t.IsConfident && t.AdjustedPercent < 50)
            .OrderBy(t => t.AdjustedPercent).FirstOrDefault();
        if (thuoc != null)
        {
            patterns.Add(("AnswerMemorization", 72, new SuggestionDto
            {
                Priority = 72, Emoji = "🔁", PatternName = "AnswerMemorization",
                Title = $"Bạn đang nhớ đáp án, chưa nắm \"{thuoc.Topic}\"",
                Action = $"Câu đã gặp: đúng {thuoc.RepeatCorrect}/{thuoc.RepeatAnswers} lần làm lại; câu mới cùng chủ đề: chỉ khoảng {thuoc.AdjustedPercent:F0}%. Luyện bằng câu MỚI (vòng chữa điểm yếu) thay vì làm lại câu cũ."
            }, 10));
        }

        // ── STEP 3 — Risk Score (♻️ EduRAG AIRefreshService: cộng điểm từng yếu tố, clamp 0–100) ──
        var riskScore = Math.Clamp(patterns.Sum(p => p.RiskPoints), 0, 100);
        report.RiskScore = riskScore;
        report.RiskLevel = RiskLevelOf(riskScore);
        report.PatternsDetected = patterns.Select(p => p.Name).ToList();

        // ── STEP 4 — Top 2 Suggestions (sort Priority desc) ──────────────────────────────
        report.Suggestions = patterns.OrderByDescending(p => p.Priority).Take(2).Select(p => p.Suggestion).ToList();

        // ── STEP 5 — 🆕 (đợt 46) Dự báo điểm thi ─────────────────────────────────────────
        report.Forecast = ExamForecast.For(report.TopicStats);

        return report;
    }

    /// <summary>Trí nhớ dưới mức này (phần trăm) thì nhắc ôn — cao hơn mức "sắp quên" 70% của TopicMemory để nhắc SỚM.</summary>
    public const double ForgetRetentionPercent = 75;

    /// <summary>Từng làm tốt: tỉ lệ đúng đã trừ may rủi, KHÔNG giảm theo thời gian, của các lần đầu gặp ≥ 70%.</summary>
    private static bool TungLamTot(IReadOnlyList<LearningEvidence.Item> items)
    {
        var dau = items.Where(i => i.IsFirstExposure).Select(i => new MasteryEstimate.Response(i.Correct, 0, i.Chance)).ToList();
        return dau.Count >= 3 && MasteryEstimate.For(dau).Adjusted >= MasteryEstimate.MasteryThreshold;
    }

    /// <summary>
    /// Một dòng thống kê chủ đề. Mức nắm và IRT chỉ từ LẦN ĐẦU gặp câu; trí nhớ (FSRS) từ mọi lần gặp trừ lần gặp lại
    /// trong ngày. Công khai để mô phỏng và đánh giá mô hình dùng đúng hàm này.
    /// </summary>
    public static TopicStatDto TopicStat(string topic, IReadOnlyList<LearningEvidence.Item> items, DateTime nowUtc)
    {
        var dau = items.Where(i => i.IsFirstExposure).ToList();
        var lai = items.Where(i => i.IsDelayedRepeat).ToList();

        // Chứng cứ có ngày tháng và mức may rủi của CHÍNH câu đó: câu bốn phương án đoán bừa trúng 25%, câu Đúng/Sai
        // trúng 50%, điền khuyết 0% — kèm sức nặng bằng chứng (đợt 46).
        var uocLuong = MasteryEstimate.For(dau.Select(i => new MasteryEstimate.Response(
            i.Correct, Math.Max(0, (nowUtc - i.AtUtc).TotalDays), i.Chance, i.EvidenceWeight)).ToList());

        // θ và sai số của nó. Quy θ về "% dự đoán trên câu độ khó trung bình" (b = 0) để
        // giao diện có một con số đọc được — logit là ngôn ngữ của mô hình, không phải của
        // người học. Độ khó lấy từ số liệu hiệu chuẩn thật nếu có (AbilityEstimator.DifficultyOf).
        var (theta, saiSo) = Zenith.Application.Features.Quizzes.AbilityEstimator
            .EstimateWithError(dau.Select(i => new Zenith.Application.Features.Quizzes.AbilityEstimator.Response(i.Difficulty, i.Correct)).ToList());
        var duDoan = Zenith.Application.Features.Quizzes.ItemCalibration.Probability(theta, 0.0) * 100;
        var nho = TopicMemory.For(items, nowUtc);
        var dung = dau.Count(i => i.Correct);

        return new TopicStatDto
        {
            Topic = topic,
            TotalQuestions = dau.Count,
            CorrectCount = dung,
            AccuracyPercent = dau.Count > 0 ? Math.Round((double)dung / dau.Count * 100, 1) : 0,
            AdjustedPercent = uocLuong.Adjusted,
            LowerBound = uocLuong.Lower,
            UpperBound = uocLuong.Upper,
            EffectiveCount = uocLuong.EffectiveCount,
            IsConfident = uocLuong.IsConfident,
            Confidence = MasteryEstimate.ConfidenceLabel(uocLuong),
            AbilityTheta = Math.Round(theta, 3),
            AbilityError = Math.Round(saiSo, 3),
            PredictedPercent = Math.Round(duDoan, 1),
            RepeatAnswers = lai.Count,
            RepeatCorrect = lai.Count(i => i.Correct),
            IgnoredRepeats = items.Count(i => i.IsSameDayRepeat),
            RapidAnswers = dau.Count(i => i.IsRapid),
            MeanChance = items.Count > 0 ? Math.Round(items.Average(i => i.Chance), 3) : 0,
            LastSeenUtc = items.Count > 0 ? items.Max(i => i.AtUtc) : null,
            RetentionPercent = nho.HasData ? nho.RetentionPercent : null,
            DaysUntilForget = nho.HasData ? nho.DaysUntilUnsafe : null,
            MemoryReviews = nho.Reviews,
        };
    }
}
