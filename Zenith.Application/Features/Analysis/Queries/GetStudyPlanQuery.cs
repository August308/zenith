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
        var tong = new Dictionary<string, int>(StringComparer.Ordinal);
        var dung = new Dictionary<string, int>(StringComparer.Ordinal);
        var lanCuoi = new Dictionary<string, DateTime>(StringComparer.Ordinal);

        // 🆕 (2026-09-19, đợt 16) Chứng cứ cho MasteryEstimate — xem chỗ dùng bên dưới.
        var chungCu = new Dictionary<string, List<MasteryEstimate.Response>>(StringComparer.Ordinal);

        // Mốc thời gian để tính "cách đây bao nhiêu ngày". Lấy MỘT lần: gọi DateTime.UtcNow
        // trong vòng lặp thì hai câu cùng một bài lại có số ngày lệch nhau vài micro-giây, và
        // kết quả không còn tái lập được khi chạy lại test.
        var mocBayGio = DateTime.UtcNow;

        // Đếm xem mỗi chủ đề đến từ tài liệu nào nhiều nhất. Một chủ đề có thể trải trên nhiều
        // tài liệu (người học upload cả giáo trình lẫn slide cùng một môn), nên lấy tài liệu
        // ĐÓNG GÓP NHIỀU CÂU NHẤT làm nguồn ôn tập gợi ý thay vì lấy bừa cái đầu tiên gặp.
        var theoTaiLieu = new Dictionary<string, Dictionary<Guid, int>>(StringComparer.Ordinal);

        // 🆕 (2026-09-18, đợt 15) Gom tên chủ đề bằng ĐÚNG bảng mà báo cáo điểm yếu dùng.
        // Hai màn hình phải nói cùng một thứ tiếng: radar gom "Chuẩn hoá" với "Chuẩn hoá dữ
        // liệu" mà kế hoạch ôn tập lại tách ra thì người học thấy hai con số khác nhau cho cùng
        // một chủ đề và không có cách nào biết bên nào đúng.
        // 🔧 (2026-09-28, đợt 18) CHẶN Quiz null ở MỌI chỗ truy cập trong hàm này.
        //
        // GetWeaknessReportQuery đã có guard này từ trước, kèm chú thích giải thích đúng nguy cơ:
        // "chỉ cần thêm một bộ lọc mềm-xoá cho Quiz là cả trang Phân tích ném NullReference trong
        // khi hai endpoint kia vẫn chạy — một kiểu hỏng lệch rất khó lần". Chính kiểu hỏng lệch
        // đó nằm ở đây: cùng trang, cùng dữ liệu, báo cáo điểm yếu chịu được còn kế hoạch ôn tập
        // nổ NullReferenceException ⇒ trang Phân tích lỗi 500.
        //
        // Bỏ luôn những lượt làm bài không có Quiz thay vì rải `?.` khắp nơi: một lượt không có
        // đề thì không có câu hỏi nào để phân tích, giữ lại cũng không dùng được gì.
        var luotCoQuiz = attemptsDesc.Where(a => a.Quiz != null).ToList();
        if (luotCoQuiz.Count == 0) return new List<StudyPlanBuilder.TopicSignal>();

        var bangChuDe = TopicCanonicalizer.BuildMap(
            luotCoQuiz.SelectMany(a => a.Quiz.Questions).Select(q => q.Topic));

        foreach (var attempt in luotCoQuiz.OrderBy(a => a.CompletedAt))
        {
            Dictionary<Guid, string> answers;
            try
            {
                answers = string.IsNullOrWhiteSpace(attempt.AnswersJson)
                    ? new Dictionary<Guid, string>()
                    : (JsonSerializer.Deserialize<Dictionary<Guid, string>>(attempt.AnswersJson) ?? new Dictionary<Guid, string>());
            }
            catch { answers = new Dictionary<Guid, string>(); }

            foreach (var q in attempt.Quiz.Questions)
            {
                var topic = TopicCanonicalizer.Canonical(bangChuDe, q.Topic);

                // ⚠️ Dùng CHUNG luật với WeaknessEngine (AttemptScoring) — nếu hai chỗ đếm
                // khác nhau thì radar báo 45% mà kế hoạch ôn tập ghi 60% cho cùng một chủ đề,
                // và không có cách nào biết bên nào đúng.
                var wasAnswered = answers.TryGetValue(q.Id, out var selected);
                if (!AttemptScoring.ShouldDiagnose(attempt.Quiz.IsAdaptive, wasAnswered, attempt.RanOutOfTime))
                    continue;

                tong[topic] = tong.GetValueOrDefault(topic) + 1;

                // 🔧 (2026-09-19, đợt 16) Ghi CHỨNG CỨ có ngày tháng + mức may rủi, đúng như
                // WeaknessEngine, để kế hoạch ôn tập xếp hạng theo cùng một con số. Trước đợt
                // này nó tự tính tỉ lệ thô, nên radar báo "Chưa rõ" mà kế hoạch vẫn ghi 0%.
                if (!chungCu.TryGetValue(topic, out var dsCC))
                    chungCu[topic] = dsCC = new List<MasteryEstimate.Response>();
                dsCC.Add(new MasteryEstimate.Response(
                    Zenith.Application.Features.Quizzes.AnswerMatcher.IsCorrect(q.Type, selected, q.CorrectAnswer),
                    Math.Max(0, (mocBayGio - attempt.CompletedAt).TotalDays),
                    GetWeaknessReportQueryHandler.MayRuiCuaCau(q)));
                // 🔧 (2026-09-02, đợt 4) Cùng luật chấm với WeaknessEngine — xem AnswerMatcher.
                if (Zenith.Application.Features.Quizzes.AnswerMatcher.IsCorrect(q.Type, selected, q.CorrectAnswer))
                    dung[topic] = dung.GetValueOrDefault(topic) + 1;

                lanCuoi[topic] = attempt.CompletedAt; // duyệt tăng dần ⇒ ghi đè = lần gần nhất

                if (attempt.Quiz.DocumentId.HasValue)
                {
                    if (!theoTaiLieu.TryGetValue(topic, out var dem))
                        theoTaiLieu[topic] = dem = new Dictionary<Guid, int>();
                    var docId = attempt.Quiz.DocumentId.Value;
                    dem[docId] = dem.GetValueOrDefault(docId) + 1;
                }
            }
        }

        var signals = new List<StudyPlanBuilder.TopicSignal>();
        foreach (var kv in tong.OrderBy(k => k.Key, StringComparer.Ordinal))
        {
            var topic = kv.Key;
            var soCau = kv.Value;
            var soDung = dung.GetValueOrDefault(topic);

            Guid? docId = null;
            string? docTitle = null;
            if (theoTaiLieu.TryGetValue(topic, out var dem) && dem.Count > 0)
            {
                // Phá hoà bằng Guid để kết quả tất định khi hai tài liệu đóng góp bằng nhau.
                var chon = dem.OrderByDescending(d => d.Value).ThenBy(d => d.Key).First().Key;
                docId = chon;
                docTitle = documentTitles.TryGetValue(chon, out var t) ? t : null;
            }

            // 🔧 (2026-09-28, đợt 19) Trả về CẢ HAI con số, đúng như GetWeaknessReportQuery làm:
            // AccuracyPercent là tỉ lệ THÔ (khớp radar, người học đếm tay đối chiếu được),
            // AdjustedPercent là tỉ lệ đã trừ may rủi + trọng số thời gian (dùng để quyết định).
            //
            // Đợt 16 gộp hai thứ này vào một trường và lấy bản hiệu chỉnh, nên trường tên
            // "AccuracyPercent" ở đây khác hẳn trường cùng tên ở radar: 1/4 câu trắc nghiệm 2 lựa
            // chọn ra 25% thô nhưng 0% sau hiệu chỉnh. Hai màn hình ghi hai số cho cùng chủ đề.
            var uocLuong = MasteryEstimate.For(chungCu.GetValueOrDefault(topic));
            var tyLeTho = soCau > 0 ? Math.Round((double)soDung / soCau * 100, 1) : 0;
            // Không có chứng cứ thì lùi về tỉ lệ thô để không bao giờ trả về 0 giả.
            var tyLeHieuChinh = uocLuong.Count > 0 ? Math.Round(uocLuong.Adjusted, 1) : tyLeTho;

            signals.Add(new StudyPlanBuilder.TopicSignal(
                Topic: topic,
                AccuracyPercent: tyLeTho,
                TotalQuestions: soCau,
                CorrectCount: soDung,
                LastPracticedAt: lanCuoi.TryGetValue(topic, out var last) ? last : null,
                PreviousAccuracyPercent: previousTopicScores.TryGetValue(topic, out var prev) ? prev : null,
                DocumentId: docId,
                DocumentTitle: docTitle,
                AdjustedPercent: tyLeHieuChinh));
        }

        return signals;
    }
}
