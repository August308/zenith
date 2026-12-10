using Zenith.Application.Common.DTOs.Analysis;

namespace Zenith.Application.Features.Analysis;

/// <summary>
/// 🆕 (2026-09-02, đợt 3) Biến báo cáo điểm yếu thành DANH SÁCH VIỆC PHẢI LÀM.
///
/// ━━ VÌ SAO LÀ HÀM THUẦN ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Đây là chỗ chứa quyết định sư phạm của cả hệ thống: yếu tới mức nào thì đọc lại tài liệu,
/// mức nào thì ôn thẻ, mức nào thì làm quiz. Nếu logic này nằm rải trong handler hay trong
/// view thì không có cách nào kiểm chứng bằng test, và người chấm hỏi "vì sao 35% thì đọc
/// tài liệu mà 45% lại ôn thẻ" sẽ không có câu trả lời nào ngoài "em thấy hợp lý". Tách ra
/// lớp static không I/O ⇒ mọi ngưỡng đều có test khoá lại và giải thích được.
///
/// ━━ HAI NGUYÊN TẮC CHI PHỐI TOÀN BỘ ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// ① KHÔNG kết luận từ dữ liệu mỏng. Sai 1 câu duy nhất về một chủ đề không có nghĩa là yếu
///    chủ đề đó — có thể chỉ là đọc lướt. Bắt người học đi ôn lại vì một câu xui là cách
///    nhanh nhất khiến họ mất niềm tin vào phần gợi ý và bỏ qua nó mãi mãi.
/// ② Việc cần làm phụ thuộc MỨC ĐỘ hổng, không chỉ có/không hổng. Yếu 30% và yếu 65% là hai
///    vấn đề khác hẳn nhau: cái đầu là chưa có nền (làm thêm quiz chỉ đo lại cái đã biết là
///    hổng), cái sau là có nền nhưng chưa nhớ chắc (ôn ngắt quãng giải quyết đúng chuyện đó).
/// </summary>
public static class StudyPlanBuilder
{
    /// <summary>
    /// Số câu tối thiểu của một chủ đề để dám kết luận. Dưới ngưỡng này chủ đề bị bỏ qua
    /// (và được đếm vào SkippedThinDataTopics để giải thích cho người học).
    ///
    /// Chọn 3 chứ không phải 2: với 2 câu thì độ chính xác chỉ nhận được 3 giá trị (0/50/100),
    /// quá thô để xếp vào bốn bậc hành động ở dưới.
    /// </summary>
    public const int MinQuestionsForConfidence = 3;

    /// <summary>Chủ đề từ mức này trở lên coi như đã vững — chỉ cần chống quên.</summary>
    public const double MasteredThreshold = 90.0;

    /// <summary>Ranh giới "đã nhớ, cần kiểm chứng" (làm quiz) so với "chưa nhớ chắc" (ôn thẻ).</summary>
    public const double ConfidentThreshold = 70.0;

    /// <summary>Ranh giới "chưa có nền" — dưới mức này phải quay lại tài liệu gốc.</summary>
    public const double NoFoundationThreshold = 40.0;

    /// <summary>Số ngày không đụng tới thì một chủ đề đã vững vẫn bị đưa vào diện chống quên.</summary>
    public const int StaleAfterDays = 7;

    /// <summary>Số việc tối đa đưa ra. Danh sách dài thành ra không ai làm việc nào.</summary>
    public const int MaxItems = 4;

    /// <summary>
    /// Thông tin đầu vào cho MỘT chủ đề. Handler chịu trách nhiệm gom đủ (kể cả phần phải
    /// đọc DB như tài liệu nguồn hay mốc so sánh); hàm dựng kế hoạch chỉ tính toán.
    /// </summary>
    /// <param name="LastPracticedAt">Lần cuối làm câu hỏi thuộc chủ đề. Null = không rõ.</param>
    /// <param name="PreviousAccuracyPercent">
    /// Độ chính xác ở lần chụp trước, để biết chủ đề đang lên hay đang tụt. Null khi chưa có
    /// mốc nào để so — khi đó phần điểm xu hướng bằng 0 chứ không đoán bừa.
    /// </param>
    /// <param name="AccuracyPercent">
    /// Tỉ lệ đúng THÔ (số đúng / số câu). Phải khớp <c>TopicStatDto.AccuracyPercent</c> của trang
    /// Phân tích — đây là con số NGƯỜI HỌC ĐỌC ĐƯỢC và đối chiếu được bằng cách đếm tay.
    /// </param>
    /// <param name="AdjustedPercent">
    /// 🔧 (2026-09-28, đợt 19) TÁCH khỏi AccuracyPercent. Đợt 16 nhồi tỉ lệ đã hiệu chỉnh (trừ may
    /// rủi + trọng số thời gian) vào chính AccuracyPercent, khiến một trường mang tên "tỉ lệ đúng"
    /// lại chứa một đại lượng khác — và khác hẳn về giá trị: 1/4 câu trắc nghiệm 2 lựa chọn ra 25%
    /// thô nhưng 0% sau khi trừ may rủi. Triệu chứng nhìn thấy: radar ghi 25%, kế hoạch ôn tập ghi
    /// 0% cho cùng chủ đề — đúng kiểu lệch số mà cả hai bên đều thề đã đồng bộ.
    ///
    /// Quy ước từ đây: HIỂN THỊ dùng AccuracyPercent, còn mọi QUYẾT ĐỊNH (xếp ưu tiên, so với
    /// mốc trước, kết luận đã vững) dùng AdjustedPercent — vì ảnh chụp lưu AdjustedPercent, so
    /// lệch với tỉ lệ thô là so hai thước đo khác nhau.
    /// </param>
    public sealed record TopicSignal(
        string Topic,
        double AccuracyPercent,
        int TotalQuestions,
        int CorrectCount,
        DateTime? LastPracticedAt = null,
        double? PreviousAccuracyPercent = null,
        Guid? DocumentId = null,
        string? DocumentTitle = null,
        double? AdjustedPercent = null,
        bool IsConfident = true)
    {
        /// <summary>Con số dùng để QUYẾT ĐỊNH. Không có bản hiệu chỉnh thì lùi về tỉ lệ thô.</summary>
        public double DecisionPercent => AdjustedPercent ?? AccuracyPercent;
    }

    /// <summary>
    /// Dựng kế hoạch. <paramref name="nowUtc"/> truyền từ ngoài vào — KHÔNG gọi DateTime.UtcNow
    /// bên trong, nếu không thì mọi test liên quan tới "đã bao nhiêu ngày chưa ôn" đều không
    /// tái lập được (đây là quy ước chung của mọi hàm thuần trong dự án).
    /// </summary>
    public static StudyPlanDto Build(IReadOnlyList<TopicSignal> signals, DateTime nowUtc)
    {
        var plan = new StudyPlanDto();
        if (signals.Count == 0) return plan;

        var candidates = new List<StudyPlanItemDto>();

        foreach (var signal in signals)
        {
            // ── Nguyên tắc ① — bỏ qua chủ đề dữ liệu mỏng ──────────────────────────────────
            // 🔧 (2026-12-10, đợt 51) Thêm cổng IsConfident — CÙNG luật "đủ chứng cứ" với radar, nhãn mức và hồ sơ điểm yếu
            // (MasteryEstimate: trọng số hiệu dụng sau khi giảm theo thời gian). Chỉ đếm "≥ 3 câu" thì 3 câu làm từ 11 ngày
            // trước vẫn lọt vào: bấm thử thấy "Chuan hoa ~11% — phần nền chưa vững" đứng ĐẦU kế hoạch, trong khi radar và
            // danh sách chi tiết ngay bên dưới ghi "Chưa rõ" cho chính chủ đề đó. Mặc định true để nơi gọi cũ không đổi.
            if (signal.TotalQuestions < MinQuestionsForConfidence || !signal.IsConfident)
            {
                plan.SkippedThinDataTopics++;
                continue;
            }

            var daysSince = signal.LastPracticedAt.HasValue
                ? Math.Max(0, (int)(nowUtc - signal.LastPracticedAt.Value).TotalDays)
                : -1;

            // Mốc trước lấy từ TopicScoresJson, mà ảnh chụp lưu AdjustedPercent ⇒ phải trừ bằng
            // DecisionPercent, không phải tỉ lệ thô, nếu không xu hướng luôn lệch một khoảng cố định.
            var delta = signal.PreviousAccuracyPercent.HasValue
                ? signal.DecisionPercent - signal.PreviousAccuracyPercent.Value
                : (double?)null;

            // Chủ đề đã vững VÀ vừa ôn gần đây thì không có việc gì phải làm — đưa vào kế
            // hoạch chỉ làm loãng những việc thật sự cần.
            var daVung = signal.DecisionPercent >= MasteredThreshold;
            var moiOn = daysSince >= 0 && daysSince <= StaleAfterDays;
            if (daVung && moiOn) continue;

            candidates.Add(new StudyPlanItemDto
            {
                Topic = signal.Topic,
                AccuracyPercent = signal.AccuracyPercent,
                EstimatePercent = signal.DecisionPercent,
                TotalQuestions = signal.TotalQuestions,
                WrongCount = Math.Max(0, signal.TotalQuestions - signal.CorrectCount),
                Priority = Priority(signal.DecisionPercent, daysSince, delta),
                Action = ChooseAction(signal.DecisionPercent, daysSince),
                // 🔧 (đợt 51) Câu lý do nói CÙNG con số với radar và hồ sơ (ước lượng) — xem StudyPlanItemDto.EstimatePercent.
                Reason = Reason(signal.Topic, signal.DecisionPercent, daysSince, delta),
                DocumentId = signal.DocumentId,
                DocumentTitle = signal.DocumentTitle,
                DeltaVsPrevious = delta,
                DaysSinceLastPractice = daysSince
            });
        }

        // ⚠️ BẮT BUỘC phải có luật phá hoà TẤT ĐỊNH (ở đây: tên chủ đề tăng dần). Hai chủ đề
        // cùng điểm ưu tiên là chuyện rất thường gặp, và nếu để thứ tự phụ thuộc thứ tự duyệt
        // Dictionary thì cùng một dữ liệu có thể ra hai kế hoạch khác nhau ở hai lần tải trang
        // — trông như hệ thống đang "đổi ý". Đây đúng là cái bẫy #18 đã sụp một lần ở
        // WeaknessTrend, nên lần này chốt luôn từ đầu.
        plan.Items = candidates
            .OrderByDescending(i => i.Priority)
            .ThenBy(i => i.Topic, StringComparer.Ordinal)
            .Take(MaxItems)
            .ToList();

        plan.AllTopicsHealthy = plan.Items.Count == 0 && plan.SkippedThinDataTopics < signals.Count;

        return plan;
    }

    /// <summary>
    /// Điểm ưu tiên 0–100. Ba thành phần cộng lại, mỗi thành phần trả lời một câu hỏi khác nhau.
    /// </summary>
    public static int Priority(double accuracy, int daysSinceLastPractice, double? delta)
    {
        // ① MỨC HỔNG — "sai nhiều tới đâu". Chiếm phần lớn điểm, vì đó là lý do gốc.
        var diem = 100.0 - Math.Clamp(accuracy, 0, 100);

        // ② ĐỘ CŨ — "để lâu tới đâu". Kiến thức phai theo thời gian, nên cùng một mức hổng thì
        // cái lâu chưa đụng tới cần xử lý trước. Quên là yếu tố PHỤ nên phải có trần, không
        // được phép đẩy một chủ đề đang 85% lên trên một chủ đề đang 30%.
        //
        // 🔧 Trần thấp hơn (10 thay vì 20) cho chủ đề ĐÃ VỮNG. Mô phỏng bằng Python khi viết
        // test đã lộ ra một thứ tự vô lý: chủ đề 95% bỏ quên 30 ngày (5 + 20 = 25 điểm) bị xếp
        // TRÊN chủ đề 80% vừa ôn hôm qua (20 điểm) — tức hệ thống bảo người học đi ôn lại chỗ
        // mạnh nhất trước chỗ đang hổng. Với trần 10 thì thành 15 so với 20, đúng trực giác.
        // Chủ đề đã vững chỉ cần một lượt ôn nhẹ, nó không bao giờ nên chen lên đầu danh sách.
        if (daysSinceLastPractice > StaleAfterDays)
        {
            var tranQuen = accuracy >= MasteredThreshold ? 10.0 : 20.0;
            diem += Math.Min(tranQuen, (daysSinceLastPractice - StaleAfterDays) * 1.5);
        }

        // ③ CHIỀU DI CHUYỂN — "đang lên hay đang xuống". Chủ đề đang tụt nguy hiểm hơn hẳn chủ
        // đề đứng yên ở cùng mức, vì nó sẽ còn tụt tiếp. Ngược lại chủ đề đang lên thì đà học
        // đang có sẵn, hạ ưu tiên xuống để nhường chỗ — nhưng chỉ hạ MỘT NỬA mức tăng, không
        // hạ hết, để một chủ đề 30% dù đang tiến bộ vẫn không bị đẩy ra khỏi kế hoạch.
        if (delta.HasValue)
        {
            if (delta.Value < 0) diem += Math.Min(20.0, -delta.Value);
            else diem -= Math.Min(15.0, delta.Value / 2.0);
        }

        return (int)Math.Round(Math.Clamp(diem, 0, 100));
    }

    /// <summary>
    /// Thang bốn bậc. Điểm mấu chốt: bậc thấp nhất KHÔNG phải là "làm thêm quiz".
    ///
    /// Làm quiz là hành vi ĐO, không phải hành vi HỌC. Bắt người đang đúng 25% làm thêm quiz
    /// chỉ đo lại một lần nữa điều đã biết — họ sai tiếp, điểm rủi ro tăng tiếp, và cảm giác
    /// bất lực tăng theo. Ở mức đó thứ cần là quay lại nguồn. Quiz chỉ có ích khi đã có nền
    /// và cần kiểm chứng xem nền đó có chắc không.
    /// </summary>
    public static StudyActionKind ChooseAction(double accuracy, int daysSinceLastPractice)
    {
        if (accuracy < NoFoundationThreshold) return StudyActionKind.DocLaiTaiLieu;
        if (accuracy < ConfidentThreshold) return StudyActionKind.OnFlashcard;
        if (accuracy < MasteredThreshold) return StudyActionKind.LamQuizNgan;

        // Từ 90% trở lên mà lọt được tới đây thì chắc chắn là do lâu chưa ôn (trường hợp vừa
        // ôn xong đã bị loại ở Build), nên chỉ còn một việc: chống quên.
        return StudyActionKind.ChongQuen;
    }

    /// <summary>
    /// Câu giải thích cho người học. Viết bằng số liệu thật của họ chứ không phải câu chung
    /// chung — "mức nắm 35%" thuyết phục hơn nhiều "bạn cần cố gắng hơn".
    ///
    /// 🔧 (2026-09-28, đợt 18) ĐỔI CÂU CHỮ: không còn nói "bạn đúng X% câu hỏi".
    ///
    /// Từ đợt 16, con số truyền vào đây là tỉ lệ ĐÃ TRỪ MAY RỦI — công thức (p − c)/(1 − c),
    /// xem MasteryEstimate — chứ không còn là "số câu đúng / tổng câu". Nói "bạn đúng X% câu hỏi"
    /// là một khẳng định SAI SỰ THẬT về việc người học đã làm gì.
    ///
    /// Sai tới mức nào: làm 10 câu Đúng/Sai, đúng 6 câu. Trang Kết quả ghi 60%. Câu chữ cũ ở đây
    /// ghi "Bạn mới đúng 20% câu hỏi" — vì (0,6 − 0,5)/0,5 = 20%. Hai màn hình nói hai con số về
    /// cùng một việc, và con số nhỏ hơn lại đi kèm lời khuyên "đọc lại tài liệu gốc". Đúng loại
    /// mâu thuẫn mà người xem nhìn ra ngay mà mình thì không giải thích nổi.
    ///
    /// Chú ý TopicStatDto.RangeText cố tình KHÔNG dùng chữ "đúng" ở vị trí tương ứng — nên đây là
    /// chỗ bị sót lúc đổi cách tính ở đợt 16, không phải một quy ước khác.
    /// </summary>
    /// <param name="accuracy">Con số để CHỌN NHÁNH — truyền <c>DecisionPercent</c>.</param>
    /// <param name="tyLeHienThi">
    /// 🔧 (2026-09-28, đợt 19) Con số để HIỆN RA, tách khỏi con số chọn nhánh. Nếu để một con số
    /// làm cả hai việc thì thẻ việc có thể ghi "gần vững rồi, làm quiz ngắn" trong khi Action —
    /// tính theo tỉ lệ đã hiệu chỉnh — lại là "Đọc lại tài liệu": hai câu trái nhau trong cùng
    /// một thẻ. Để null thì hiện luôn con số chọn nhánh (giữ nguyên nghĩa cho ca gọi cũ).
    /// </param>
    public static string Reason(string topic, double accuracy, int daysSinceLastPractice, double? delta,
        double? tyLeHienThi = null)
    {
        var hien = tyLeHienThi ?? accuracy;
        var moTaMuc = accuracy < NoFoundationThreshold
            ? $"Mức nắm \"{topic}\" của bạn khoảng {hien:F0}% — phần nền của chủ đề này chưa vững, nên đọc lại tài liệu gốc trước khi làm thêm bài."
            : accuracy < ConfidentThreshold
                ? $"Mức nắm \"{topic}\" khoảng {hien:F0}% — đã hiểu ý chính nhưng chưa nhớ chắc, ôn ngắt quãng bằng flashcard hợp hơn là làm thêm quiz."
                : accuracy < MasteredThreshold
                    ? $"Mức nắm \"{topic}\" khoảng {hien:F0}% — gần vững rồi, một bài quiz ngắn sẽ chỉ ra chính xác phần còn thiếu."
                    : $"Bạn nắm \"{topic}\" rất chắc (khoảng {hien:F0}%) nhưng đã lâu không ôn lại.";

        if (daysSinceLastPractice > StaleAfterDays)
            moTaMuc += $" Đã {daysSinceLastPractice} ngày bạn chưa đụng tới chủ đề này.";

        if (delta.HasValue && delta.Value <= -5)
            moTaMuc += $" Đáng chú ý: chủ đề đang tụt {Math.Abs(delta.Value):F0}% so với lần đo trước.";
        else if (delta.HasValue && delta.Value >= 5)
            moTaMuc += $" Tin tốt: đã tăng {delta.Value:F0}% so với lần đo trước — giữ nhịp này.";

        return moTaMuc;
    }

    /// <summary>Nhãn hiển thị của hành động (dùng chung cho view và cho câu thông báo).</summary>
    public static string ActionLabel(StudyActionKind action) => action switch
    {
        StudyActionKind.DocLaiTaiLieu => "Đọc lại tài liệu",
        StudyActionKind.OnFlashcard   => "Ôn flashcard chủ đề này",
        StudyActionKind.LamQuizNgan   => "Làm quiz ngắn chủ đề này",
        _                              => "Ôn nhẹ chống quên"
    };
}
