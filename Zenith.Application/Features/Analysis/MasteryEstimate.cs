namespace Zenith.Application.Features.Analysis;

/// <summary>
/// 🆕 (2026-09-18, đợt 15) ƯỚC LƯỢNG MỨC THÀNH THẠO MỘT CHỦ ĐỀ — CÓ KHOẢNG TIN CẬY.
///
/// ━━ BA THỨ BẢN CŨ LÀM SAI ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// ① KHÔNG CÓ ĐỘ TIN CẬY. 3/5 và 300/500 cùng hiện "60%". Sai 2 câu là hiện chữ đỏ "chủ đề
///    này RẤT YẾU (0%)" — trong khi một người thật sự đúng 70% vẫn rơi vào 0/2 với xác suất
///    9%, tức là lời cảnh báo đó sẽ nổ liên tục với người chẳng yếu gì cả.
/// ② KHÔNG TRỪ MAY RỦI. Trắc nghiệm 4 phương án: đoán bừa được 25%. Câu Đúng/Sai: 50%. Ngưỡng
///    "chưa có nền" đặt ở 40% nghĩa là người tung đồng xu ở câu Đúng/Sai được tô XANH "Tốt".
/// ③ KHÔNG CÓ TRỌNG SỐ THỜI GIAN. Gộp toàn bộ lịch sử: tháng trước 2/10, tuần này 9/10 ⇒ hiện
///    55% "cần ôn". Hệ thống KHÔNG CÓ KHẢ NĂNG nhìn thấy sự tiến bộ — lỗi dễ làm người học bỏ
///    tính năng nhất, vì họ biết rõ mình đã khá lên.
///
/// ━━ CÁCH LÀM ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// • Trọng số suy giảm theo hàm mũ với chu kỳ bán rã <see cref="HalfLifeDays"/>, kèm CỠ MẪU
///   HIỆU DỤNG = min(Kish, Σw). Đây mới là điểm mấu chốt: dữ liệu cũ làm RỘNG khoảng tin cậy
///   thay vì âm thầm chống đỡ một mẫu số đã lỗi thời. Mười câu từ hai tháng trước quy ra còn
///   nửa câu — hệ thống nói "không còn biết", đúng hơn hẳn so với nói "bạn yếu".
/// • Khoảng tin cậy Wilson thay cho tỉ lệ trần. Wilson chứ không phải Wald vì Wald hỏng hoàn
///   toàn ở mẫu nhỏ và ở tỉ lệ sát 0 hoặc 1 — mà đó chính là vùng ta quan tâm nhất.
/// • Trừ may rủi theo kiểu cổ điển: p_hieuchinh = (p̂ − c) / (1 − c), với c là xác suất đoán
///   trúng trung bình của CHÍNH bộ câu hỏi đó (câu 4 phương án c=0.25, Đúng/Sai c=0.5, điền
///   khuyết c=0).
/// • KẾT LUẬN "yếu" dựa vào CẬN TRÊN của khoảng: chỉ gọi là yếu khi ngay cả ước lượng lạc quan
///   nhất cũng dưới ngưỡng. Nhờ vậy 0/2 (cận trên ≈ 66%) không còn bị gọi là "rất yếu" nữa.
///
/// Hàm thuần, thời gian truyền vào ⇒ test trực tiếp.
/// </summary>
public static class MasteryEstimate
{
    /// <summary>Chu kỳ bán rã của trọng số, tính bằng ngày. 14 ngày: chứng cứ hai tuần trước
    /// còn một nửa sức nặng, một tháng trước còn một phần tư.</summary>
    public const double HalfLifeDays = 14.0;

    /// <summary>z cho khoảng tin cậy 95%.</summary>
    public const double Z = 1.96;

    /// <summary>Một lần trả lời, đã quy về dạng tối thiểu mà ước lượng cần.</summary>
    /// <param name="Correct">Đúng hay sai.</param>
    /// <param name="DaysAgo">Số ngày TRƯỚC thời điểm đang xét (0 = hôm nay). Âm được coi là 0.</param>
    /// <param name="ChanceLevel">Xác suất đoán trúng của câu đó: 0.25 / 0.5 / 0.</param>
    /// <param name="Evidence">
    /// 🆕 (2026-11-30, đợt 46) Sức nặng bằng chứng của riêng câu này, 0–1 (mặc định 1). Câu trả lời nhanh hơn thời gian đọc
    /// đề, hoặc câu đúng mà người học tự báo "phân vân", được tính 0,5: chúng KHÔNG bị coi là sai (không phạt điểm), chỉ
    /// nói ít hơn về hiểu biết thật — đúng tinh thần chấm theo độ chắc chắn (certainty-based marking).
    /// </param>
    public readonly record struct Response(bool Correct, double DaysAgo, double ChanceLevel, double Evidence = 1.0);

    /// <summary>Kết quả ước lượng cho MỘT chủ đề.</summary>
    /// <param name="Raw">Tỉ lệ đúng thô, 0–100 (giữ lại để đối chiếu và để không phá giao diện cũ).</param>
    /// <param name="Adjusted">Tỉ lệ đã trừ may rủi và có trọng số thời gian, 0–100.</param>
    /// <param name="Lower">Cận dưới khoảng tin cậy 95%, 0–100.</param>
    /// <param name="Upper">Cận trên khoảng tin cậy 95%, 0–100.</param>
    /// <param name="Count">Số câu thật.</param>
    /// <param name="EffectiveCount">Cỡ mẫu hiệu dụng sau khi tính trọng số thời gian.</param>
    public sealed record Estimate(
        double Raw, double Adjusted, double Lower, double Upper, int Count, double EffectiveCount)
    {
        /// <summary>Độ rộng khoảng — càng hẹp càng chắc chắn.</summary>
        public double Width => Upper - Lower;

        /// <summary>
        /// Đủ chứng cứ để KẾT LUẬN điều gì chưa?
        ///
        /// Chỉ xét CỠ MẪU HIỆU DỤNG, không xét độ rộng khoảng. Lý do: một bài 10 câu đúng 5 câu
        /// cho khoảng rất rộng (≈ 0–68%) — đó là sự thật thống kê, nhưng nếu lấy độ rộng làm
        /// điều kiện thì hệ thống sẽ IM LẶNG với gần như mọi người dùng thật, vì quiz ở đây
        /// thường 10 câu. Im lặng mãi cũng là một kiểu vô dụng.
        ///
        /// Việc chặn kết luận ẩu đã do LUẬT NGƯỠNG đảm nhiệm: gọi "yếu" phải nhìn cận trên, gọi
        /// "tốt" phải nhìn cận dưới. Hai chỗ đó mới là nơi khoảng rộng tự phát huy tác dụng.
        /// Ngưỡng 3 khớp với StudyPlanBuilder.MinQuestionsForConfidence — trước đợt này trang
        /// phân tích dùng 2 còn trang kế hoạch dùng 3, hai màn hình nói hai kiểu về cùng một người.
        /// </summary>
        public bool IsConfident => EffectiveCount >= 3;
    }

    /// <summary>Trọng số của một chứng cứ cách đây <paramref name="daysAgo"/> ngày.</summary>
    public static double Weight(double daysAgo)
        => Math.Pow(0.5, Math.Max(0, daysAgo) / HalfLifeDays);

    /// <summary>
    /// Khoảng tin cậy Wilson cho tỉ lệ, trả về (cận dưới, cận trên) trong [0,1].
    /// n ≤ 0 ⇒ (0,1): không có chứng cứ thì khoảng là toàn bộ miền, đúng về mặt ý nghĩa và
    /// khiến mọi ngưỡng dựa trên cận trên tự động im lặng.
    /// </summary>
    public static (double Lower, double Upper) Wilson(double successes, double n, double z = Z)
    {
        if (n <= 0) return (0.0, 1.0);
        var p = Math.Clamp(successes / n, 0.0, 1.0);
        var z2 = z * z;
        var mau = 1 + z2 / n;
        var tam = (p + z2 / (2 * n)) / mau;
        var bienDo = z / mau * Math.Sqrt(p * (1 - p) / n + z2 / (4 * n * n));
        return (Math.Clamp(tam - bienDo, 0, 1), Math.Clamp(tam + bienDo, 0, 1));
    }

    /// <summary>
    /// Ước lượng cho một chủ đề từ danh sách lần trả lời.
    /// </summary>
    public static Estimate For(IReadOnlyList<Response>? responses)
    {
        if (responses == null || responses.Count == 0)
            return new Estimate(0, 0, 0, 100, 0, 0);

        double tongW = 0, tongW2 = 0, dungW = 0, chanceW = 0;
        var dungTho = 0;

        foreach (var r in responses)
        {
            var w = Weight(r.DaysAgo) * Math.Clamp(r.Evidence, 0, 1);
            tongW += w;
            tongW2 += w * w;
            if (r.Correct) { dungW += w; dungTho++; }
            chanceW += w * Math.Clamp(r.ChanceLevel, 0, 0.9);
        }

        var tho = 100.0 * dungTho / responses.Count;
        if (tongW <= 0) return new Estimate(tho, tho, 0, 100, responses.Count, 0);

        // Cỡ mẫu hiệu dụng: bao nhiêu câu "tươi" thì tương đương với mớ chứng cứ này.
        //
        // Lấy MIN của hai đại lượng, vì mỗi cái bắt một kiểu suy yếu khác nhau:
        //   • Kish (Σw)²/Σw² đo mức LỆCH giữa các trọng số — nó phát hiện "vài câu mới đè lên
        //     nhiều câu cũ". Nhưng khi MỌI chứng cứ đều cũ như nhau thì trọng số bằng nhau và
        //     Kish trả về đúng n, tức là mười câu từ hai tháng trước vẫn được coi là mười câu
        //     tươi — sai hẳn ý nghĩa.
        //   • Σw đo TỔNG sức nặng còn lại — nó bắt đúng ca đó: mười câu cách đây 60 ngày chỉ
        //     còn sức nặng ≈ 0.5 câu, nên khoảng tin cậy phải rộng ra gần như không biết gì.
        // Cần cả hai, và cái nào bi quan hơn thì thắng.
        var nKish = tongW * tongW / tongW2;
        var nHieuDung = Math.Min(nKish, tongW);

        var p = dungW / tongW;
        var c = chanceW / tongW;

        // Trừ may rủi. c ≥ 1 không xảy ra vì đã kẹp ở 0.9, nhưng vẫn phòng chia cho 0.
        var pHieuChinh = c >= 1 ? p : Math.Clamp((p - c) / (1 - c), 0, 1);

        // Khoảng tin cậy tính trên tỉ lệ THÔ rồi mới trừ may rủi ở hai đầu — làm ngược lại (trừ
        // trước rồi dựng khoảng) sẽ cho một khoảng không còn nghĩa xác suất nào.
        var (lo, hi) = Wilson(p * nHieuDung, nHieuDung);
        double TruMay(double x) => c >= 1 ? x : Math.Clamp((x - c) / (1 - c), 0, 1);

        return new Estimate(
            Raw: Math.Round(tho, 1),
            Adjusted: Math.Round(pHieuChinh * 100, 1),
            Lower: Math.Round(TruMay(lo) * 100, 1),
            Upper: Math.Round(TruMay(hi) * 100, 1),
            Count: responses.Count,
            EffectiveCount: Math.Round(nHieuDung, 2));
    }

    /// <summary>🆕 (2026-11-30, đợt 46) Ngưỡng "đã nắm" — dùng CHUNG cho nhãn mức, hồ sơ chẩn đoán và kế hoạch học.</summary>
    public const double MasteryThreshold = 70;

    /// <summary>Dưới ngưỡng này (cả ở cận trên) là "Yếu" chứ không chỉ "Cần ôn".</summary>
    public const double WeakThreshold = 40;

    /// <summary>
    /// 🆕 (2026-11-30, đợt 46) NHÃN MỨC — một luật cho mọi màn hình.
    ///
    /// Bản cũ (TopicStatDto.Level) có mức "Khá" cho MỌI trường hợp khoảng tin cậy vắt qua 70%. Với 10 câu trắc nghiệm,
    /// đúng 6 câu (ước lượng 47% sau khi trừ may rủi) và đúng 10/10 nhận CÙNG một nhãn "Khá" màu xanh, vì cả hai đều chưa
    /// đủ chứng cứ để gọi là "Tốt" (cần ≥ 14 câu đúng liên tiếp). "Khá" khi đó thực chất nghĩa là "chưa chắc", nhưng người
    /// học đọc nó là "khá giỏi". Nay tách hai trường hợp theo ƯỚC LƯỢNG TỐT NHẤT (con số hiện ngay bên cạnh nhãn):
    ///   Chưa rõ   — chưa đủ chứng cứ (cỡ mẫu hiệu dụng &lt; 3)
    ///   Yếu       — cận trên &lt; 40: đến ước lượng lạc quan nhất cũng chưa đạt mức nền
    ///   Cần ôn    — cận trên &lt; 70: chắc chắn chưa nắm
    ///   Chưa chắc — ước lượng &lt; 70 nhưng khoảng còn vắt qua 70: nhiều khả năng chưa nắm, cần thêm câu để chắc
    ///   Khá       — ước lượng ≥ 70 nhưng cận dưới &lt; 70: nhiều khả năng đã nắm
    ///   Tốt       — cận dưới ≥ 70: chắc chắn đã nắm
    /// </summary>
    public static string LevelOf(bool isConfident, double adjusted, double lower, double upper)
        => !isConfident ? "Chưa rõ"
         : upper < WeakThreshold ? "Yếu"
         : upper < MasteryThreshold ? "Cần ôn"
         : lower >= MasteryThreshold ? "Tốt"
         : adjusted >= MasteryThreshold ? "Khá"
         : "Chưa chắc";

    /// <summary>
    /// 🆕 (2026-11-30, đợt 46) Chủ đề có thuộc diện cần chữa không — luật CHUNG của hồ sơ chẩn đoán (WeaknessDiagnosis),
    /// nhãn mức (Yếu / Cần ôn / Chưa chắc) và kế hoạch học: đủ chứng cứ VÀ ước lượng tốt nhất dưới ngưỡng nắm.
    /// Trước đợt này hồ sơ dùng tỉ lệ THÔ, phần chi tiết dùng ước lượng đã trừ may rủi ⇒ cùng một chủ đề Đúng/Sai 7/10
    /// hiện "70% — không yếu" ở hồ sơ và "40%" ở phần chi tiết.
    /// </summary>
    public static bool IsWeak(Estimate e) => e.IsConfident && e.Adjusted < MasteryThreshold;

    /// <summary>
    /// Có nên gọi chủ đề này là YẾU không (dưới ngưỡng)?
    /// Hỏi CẬN TRÊN: chỉ kết luận khi cả ước lượng lạc quan nhất cũng không đạt. Đây là chỗ
    /// chặn đứng lời cảnh báo "rất yếu 0%" dựng từ hai câu hỏi.
    /// </summary>
    public static bool IsBelow(Estimate e, double thresholdPercent)
        => e.Count > 0 && e.Upper < thresholdPercent;

    /// <summary>Xác suất đoán trúng theo số phương án. 0 hoặc 1 phương án ⇒ coi như tự luận.</summary>
    public static double ChanceFromOptionCount(int optionCount)
        => optionCount >= 2 ? 1.0 / optionCount : 0.0;

    /// <summary>Câu chữ mô tả độ chắc chắn, để giao diện không phải tự bịa ngôn ngữ.</summary>
    public static string ConfidenceLabel(Estimate e)
        => e.Count == 0 ? "chưa có dữ liệu"
         : !e.IsConfident ? "dữ liệu còn mỏng"
         : e.Width <= 20 ? "khá chắc chắn"
         : "tạm đủ tin cậy";
}
