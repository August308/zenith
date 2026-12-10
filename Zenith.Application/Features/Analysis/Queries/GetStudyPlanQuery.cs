using System.Text.Json;
using Zenith.Application.Common;
using Zenith.Application.Common.DTOs.Analysis;
using Zenith.Application.Features.Analysis;
using Zenith.Domain.Entities;
using Zenith.Domain.Interfaces;

namespace Zenith.Application.Features.Analysis.Queries;

public class GetStudyPlanQuery { public Guid UserId { get; set; } }

/// <summary>
/// 🆕 (2026-09-02, đợt 3) Gom dữ liệu cần thiết rồi giao cho <see cref="StudyPlanBuilder"/>.
///
/// Handler chỉ làm ba việc I/O: đọc lịch sử làm bài, đọc ảnh chụp trước đó để biết chiều di
/// chuyển, đọc tên tài liệu để hiển thị. Toàn bộ phần QUYẾT ĐỊNH nằm trong hàm thuần — đúng
/// khuôn mẫu đã dùng cho BuildReport/BuildTrend.
///
/// ━━ VÌ SAO PHẢI TỰ ĐỌC LẠI ATTEMPTS ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// GetWeaknessReportQueryHandler cũng đọc đúng danh sách này. Cố tình chấp nhận một lượt đọc
/// nữa thay vì bắt controller chuyền báo cáo sang: hai handler độc lập thì mỗi cái test và
/// dùng lại được riêng (ví dụ sau này gửi kế hoạch ôn tập qua bản tin sáng mà không cần dựng
/// cả trang Phân tích). Cái giá là một truy vấn đã có chỉ mục trên UserId, không đáng kể so
/// với việc buộc hai tính năng dính chặt vào nhau.
/// </summary>
public class GetStudyPlanQueryHandler
{
    private readonly IUnitOfWork _uow;
    public GetStudyPlanQueryHandler(IUnitOfWork uow) { _uow = uow; }

    public async Task<Result<StudyPlanDto>> HandleAsync(GetStudyPlanQuery query, CancellationToken ct = default)
    {
        var attempts = await _uow.Quizzes.GetAllAttemptsByUserAsync(query.UserId, ct);
        if (attempts.Count == 0) return Result<StudyPlanDto>.Success(new StudyPlanDto());

        // ── Mốc so sánh "kỳ trước" ────────────────────────────────────────────────────────
        //
        // 🔧 (2026-09-28, đợt 18) ĐỔI sang GetLatestBeforeAsync. Chú thích cũ ở đây khẳng định
        // ảnh chụp gần nhất "được chụp TRƯỚC lần vào trang này, nên so với hiện tại là hợp lệ".
        // Khẳng định đó SAI: AnalysisController gọi báo cáo điểm yếu trước kế hoạch ôn tập, và
        // báo cáo đó ghi một ảnh chụp mới nếu đã quá 6 giờ. Nên ảnh "gần nhất" chính là ảnh vừa
        // ghi xong trong cùng lần tải trang, dựng từ đúng dữ liệu hôm nay ⇒ hiệu số luôn bằng 0.
        //
        // Đòi ảnh CŨ HƠN NGƯỠNG GHI (6 giờ) là cách khớp đúng với cơ chế ghi: ảnh vừa tạo luôn
        // bị loại, ảnh của buổi học trước luôn được chọn. Dùng lại chính hằng số của bên ghi
        // chứ không đặt một con số riêng — hai nơi lệch nhau là mầm lỗi quay lại.
        //
        // Hỏng JSON thì coi như không có mốc: chiều di chuyển chỉ là gia vị, không được phép làm
        // chết cả kế hoạch.
        Dictionary<string, double> mocTruoc;
        try
        {
            var truocUtc = DateTime.UtcNow.AddHours(-GetWeaknessReportQueryHandler.SnapshotMinIntervalHours);
            var latest = await _uow.WeaknessSnapshots.GetLatestBeforeAsync(query.UserId, truocUtc, ct);
            // 🔧 (2026-09-20, đợt 17) BỎ ảnh chụp khác thang đo thay vì trừ thẳng.
            //
            // Con số này bị trừ đi tỉ lệ hiện tại để ra "đang tiến bộ hay đang tụt". Ảnh chụp
            // trước đợt 16 ghi tỉ lệ THÔ, còn tỉ lệ hiện tại đã trừ may rủi — phép trừ giữa hai
            // thang luôn ra số âm cỡ 25–50 điểm. Hệ quả nhìn thấy được: MỌI chủ đề bị gắn nhãn
            // "đang tụt" và được cộng điểm ưu tiên, nên thứ tự cả kế hoạch ôn tập sai, trong khi
            // không có lỗi nào nổ ra để biết.
            //
            // Không có ảnh so sánh được thì coi như chưa có kỳ trước — đúng bản chất, và
            // CollectSignals đã xử lý sẵn trường hợp từ điển rỗng ngay từ đầu.
            mocTruoc = latest == null || !WeaknessSnapshotScale.Comparable(latest.ScaleVersion)
                ? new Dictionary<string, double>(StringComparer.Ordinal)
                // 🔧 (2026-09-03) Chặn cột NULL bằng ?? "" thay vì để Deserialize ném
                // ArgumentNullException rồi nhờ catch trần bên dưới nuốt. Ném rồi bắt là
                // đường điều khiển tốn kém và che mất lỗi thật nếu sau này có thêm ca khác.
                : (JsonSerializer.Deserialize<Dictionary<string, double>>(latest.TopicScoresJson ?? "")
                   ?? new Dictionary<string, double>(StringComparer.Ordinal));
        }
        catch { mocTruoc = new Dictionary<string, double>(StringComparer.Ordinal); }

        var docs = await _uow.Documents.GetByUserIdAsync(query.UserId, ct);
        var tenTaiLieu = docs.ToDictionary(d => d.Id, d => d.Title);

        var signals = CollectSignals(attempts, mocTruoc, tenTaiLieu);
        return Result<StudyPlanDto>.Success(StudyPlanBuilder.Build(signals, DateTime.UtcNow));
    }

    /// <summary>
    /// Quy các lần làm bài về tín hiệu THEO CHỦ ĐỀ. Thuần, không I/O, nên test được.
    /// </summary>
    /// <param name="attemptsDesc">Đã sắp CompletedAt giảm dần (khớp GetAllAttemptsByUserAsync).</param>
    /// <param name="previousTopicScores">TopicScoresJson của ảnh chụp gần nhất.</param>
    /// <param name="documentTitles">Tên tài liệu theo Id, để hiển thị nguồn ôn tập.</param>
    public static List<StudyPlanBuilder.TopicSignal> CollectSignals(
        IReadOnlyList<QuizAttempt> attemptsDesc,
        IReadOnlyDictionary<string, double> previousTopicScores,
        IReadOnlyDictionary<Guid, string> documentTitles)
    {
        // 🔧 (2026-11-30, đợt 46) LẤY THẲNG số liệu chủ đề của báo cáo điểm yếu (cùng lớp bằng chứng, cùng hàm TopicStat,
        // có nhớ theo request) thay vì tự đếm lại AnswersJson lần thứ ba. Các đợt 15, 16, 19 đều sửa cùng một loại lỗi ở
        // đây — "radar một số, kế hoạch một số" — vì có hai bản chép của một luật. Nay chỉ còn một bản, nên kế hoạch ôn tập
        // cũng tự động bỏ lần làm lại câu cũ khỏi mức nắm như báo cáo.
        if (attemptsDesc is null || attemptsDesc.Count == 0) return new List<StudyPlanBuilder.TopicSignal>();
        var bc = LearningEvidence.For(attemptsDesc);
        if (bc.Items.Count == 0) return new List<StudyPlanBuilder.TopicSignal>();
        var theoTen = GetWeaknessReportQueryHandler.BuildReport(attemptsDesc).TopicStats
            .ToDictionary(t => t.Topic, StringComparer.Ordinal);

        var signals = new List<StudyPlanBuilder.TopicSignal>();
        foreach (var g in bc.Items.GroupBy(i => i.Topic, StringComparer.Ordinal).OrderBy(g => g.Key, StringComparer.Ordinal))
        {
            if (!theoTen.TryGetValue(g.Key, out var t)) continue;

            // Một chủ đề có thể trải trên nhiều tài liệu (người học upload cả giáo trình lẫn slide cùng một môn), nên lấy
            // tài liệu ĐÓNG GÓP NHIỀU CÂU NHẤT làm nguồn ôn tập gợi ý. Phá hoà bằng Guid để kết quả tất định.
            var docId = g.Where(i => i.DocumentId.HasValue).GroupBy(i => i.DocumentId!.Value)
                .OrderByDescending(x => x.Count()).ThenBy(x => x.Key).Select(x => (Guid?)x.Key).FirstOrDefault();
            string? docTitle = docId.HasValue && documentTitles.TryGetValue(docId.Value, out var ten) ? ten : null;

            // 🔧 (2026-09-28, đợt 19) Trả về CẢ HAI con số: AccuracyPercent là tỉ lệ THÔ (khớp radar), AdjustedPercent là
            // tỉ lệ đã trừ may rủi + trọng số thời gian (dùng để quyết định). Không có chứng cứ thì lùi về tỉ lệ thô để
            // không bao giờ trả về 0 giả.
            signals.Add(new StudyPlanBuilder.TopicSignal(
                Topic: t.Topic,
                AccuracyPercent: t.AccuracyPercent,
                TotalQuestions: t.TotalQuestions,
                CorrectCount: t.CorrectCount,
                LastPracticedAt: t.LastSeenUtc,
                // 🔧 (đợt 51) Tra qua bộ gom chủ đề, chỉ nhận khi đúng MỘT khoá cũ khớp: ảnh chụp trước đợt 51 có thể
                // tách một chủ đề thành nhãn không dấu + có dấu — so với một mảnh là in ra mũi tên tăng/giảm bịa.
                PreviousAccuracyPercent: TopicCanonicalizer.TryPreviousScore(previousTopicScores, t.Topic, out var prev) ? prev : null,
                DocumentId: docId,
                DocumentTitle: docTitle,
                AdjustedPercent: t.TotalQuestions > 0 ? Math.Round(t.AdjustedPercent, 1) : t.AccuracyPercent,
                IsConfident: t.IsConfident));   // 🆕 (đợt 51) cùng cổng "đủ chứng cứ" với radar — xem StudyPlanBuilder
        }

        return signals;
    }
}
