namespace Zenith.Application.Features.Analysis;

/// <summary>
/// 🆕 (2026-09-18, đợt 15) SAI VÌ SAO — phân loại từng câu trả lời, không chỉ đúng/sai.
///
/// ━━ VẤN ĐỀ ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Bốn tình huống dưới đây trông y hệt nhau trong cơ sở dữ liệu cũ, nhưng cần bốn cách khắc
/// phục hoàn toàn khác nhau:
///   ① Không biết thật      → phải học lại phần đó.
///   ② Biết nhưng làm ẩu    → phải chậm lại, không phải học thêm.
///   ③ Không kịp làm        → phải luyện tốc độ, và KHÔNG được tính là lỗ hổng kiến thức.
///   ④ Đoán trúng           → trông như biết, thực ra không.
/// Gộp cả bốn vào một tỉ lệ phần trăm là lý do vì sao "phân tích điểm yếu" của bản cũ chỉ là
/// một phép đếm, không phải một chẩn đoán.
///
/// ━━ CÁCH LÀM ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Chuẩn hoá thời gian theo CHÍNH NGƯỜI HỌC ĐÓ, trên thang LOGARIT:
///     z = (ln t − trung bình ln t của người đó) / độ lệch chuẩn
/// Hai lựa chọn này đều bắt buộc:
///   • Theo từng người, vì tốc độ đọc mỗi người mỗi khác. Ngưỡng tuyệt đối kiểu "dưới 5 giây"
///     là vô nghĩa — đúng cái sai của luật cũ "cả bài dưới 45 giây".
///   • Thang logarit, vì thời gian làm bài lệch phải rất mạnh: một câu 120 giây không "xa gấp
///     bốn" một câu 30 giây theo nghĩa thống kê, nhưng trên thang thường thì nó kéo lệch cả
///     trung bình lẫn độ lệch chuẩn.
///
/// Hàm thuần ⇒ test trực tiếp.
///
/// ━━ 🔧 (2026-11-30, đợt 46) "ĐOÁN TRÚNG" KHÔNG CÒN DỰA VÀO TỐC ĐỘ TƯƠNG ĐỐI ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// z tính TRONG MỘT BÀI nên bài nào cũng có vài câu "nhanh bất thường" — và câu nhanh nhất của một học sinh giỏi thường
/// chính là câu khó mà em biết ngay đáp án. Bản cũ gắn những câu đó là "có thể là may": làm đúng 10/10, hai câu khó
/// 3 giây và 2,6 giây (các câu khác ~10 giây) ⇒ z = −1,81 và −2,09 ⇒ trang Kết quả ghi "2 câu khó bạn trả lời đúng rất
/// nhanh — có thể là may". Nay năm lớp, đọc từ trên xuống:
///   ① NGƯỠNG ĐỌC ĐỀ theo từng câu (LearningEvidence.ReadSecondsOf): chỉ nhanh hơn thời gian tối thiểu để đọc hết đề và
///      các phương án mới là ứng viên "đoán". Nhanh hơn TRUNG BÌNH của chính mình mà vẫn đủ thời gian đọc thì là thành thạo.
///   ② MỨC "BẤT NGỜ" theo IRT: đúng một câu mà người này đằng nào cũng có nhiều khả năng làm đúng thì không có gì đáng ngờ.
///   ③ TỰ BÁO ĐỘ CHẮC CHẮN: đúng + "phân vân" là chính người học xác nhận đoán trúng; đúng + "chắc" thì không gắn nhãn.
///   ④ KẾT LUẬN THEO NHÓM (GuessAnalysis) cho báo cáo dài hạn.
///   ⑤ KHÔNG PHẠT ĐIỂM: câu nghi đoán chỉ được tính NHẸ hơn trong ước lượng mức nắm (GetWeaknessReportQuery), không bị trừ.
/// Kèm theo một nhãn MỚI mang nghĩa tốt: Fluent — đúng, nhanh, trên câu khó ⇒ "đã thành thạo".
/// </summary>
public static class ResponseDiagnosis
{
    /// <summary>Dưới ngưỡng này (theo z) coi là làm quá nhanh so với chính mình.</summary>
    public const double FastZ = -1.5;

    /// <summary>Trên ngưỡng này coi là vật lộn lâu bất thường.</summary>
    public const double SlowZ = 1.5;

    /// <summary>Ít hơn chừng này câu có số liệu thời gian thì z không còn ý nghĩa.</summary>
    public const int MinSamplesForZ = 5;

    /// <summary>Ngưỡng sàn: dưới 1.5 giây thì kể cả chưa đủ mẫu cũng coi là bấm bừa.</summary>
    public const double AbsurdlyFastSeconds = 1.5;

    /// <summary>🆕 (đợt 46) Xác suất làm đúng (nếu thật sự giải) dưới mức này thì câu đúng-mà-nhanh mới đáng ngờ.</summary>
    public const double SurprisingBelow = 0.5;

    /// <summary>🆕 (đợt 46) Câu được tính là "khó với người này" (để gọi là thành thạo) khi xác suất làm đúng dưới mức này.</summary>
    public const double HardBelow = 0.6;

    /// <summary>Kết luận cho MỘT câu.</summary>
    public enum Kind
    {
        /// <summary>Đúng, không có gì bất thường.</summary>
        Correct = 0,
        /// <summary>
        /// Đúng nhưng chưa tính là chắc: nhanh hơn cả thời gian đọc đề trên một câu khó với người này, hoặc người học tự báo
        /// "phân vân". (Trước đợt 46: "nhanh nhất trong bài trên câu khó" — đã bỏ, xem đầu lớp.)
        /// </summary>
        LikelyGuessedRight = 1,
        /// <summary>Sai sau khi vật lộn lâu — lỗ hổng kiến thức THẬT, tín hiệu mạnh nhất.</summary>
        KnowledgeGap = 2,
        /// <summary>Sai vì làm quá nhanh — biết mà ẩu, không phải không biết.</summary>
        Careless = 3,
        /// <summary>Không kịp làm vì hết giờ — không được tính là không biết.</summary>
        NotReached = 4,
        /// <summary>Sai, không đủ dữ liệu thời gian để nói gì thêm.</summary>
        Wrong = 5,
        /// <summary>🆕 (đợt 46) Đúng, nhanh (vẫn đủ thời gian đọc) trên câu khó — đã thành thạo. Nhãn TỐT.</summary>
        Fluent = 6,
        /// <summary>🆕 (đợt 46) Sai mà người học tự báo CHẮC CHẮN — dấu hiệu hiểu nhầm, không phải chưa biết.</summary>
        ConfidentlyWrong = 7,
    }

    /// <summary>Một câu đã chấm, kèm số liệu thời gian nếu có.</summary>
    /// <param name="Correct">Kết quả chấm.</param>
    /// <param name="Answered">Người học có chọn gì không (bỏ trống ≠ chọn sai).</param>
    /// <param name="Seconds">Thời gian làm câu này. Null = không có số liệu (lượt làm cũ).</param>
    /// <param name="Difficulty">Độ khó logit — dùng khi chưa có xác suất làm đúng của riêng người này.</param>
    /// <param name="ReadSeconds">🆕 Thời gian đọc tối thiểu của câu (LearningEvidence.ReadSecondsOf). 0 = không rõ ⇒ dùng ngưỡng sàn.</param>
    /// <param name="Chance">🆕 Xác suất đoán trúng (1/k; Đúng/Sai 0,5; điền khuyết 0).</param>
    /// <param name="Confident">🆕 Người học tự báo: true = chắc, false = phân vân, null = không bấm.</param>
    /// <param name="PCorrect">🆕 Xác suất làm đúng theo IRT với năng lực của người này (null = chưa ước lượng được).</param>
    public readonly record struct Item(bool Correct, bool Answered, double? Seconds, double Difficulty,
        double ReadSeconds = 0, double Chance = 0.25, bool? Confident = null, double? PCorrect = null);

    /// <summary>Thống kê gộp của một lượt hoặc một chủ đề.</summary>
    public sealed record Tally(
        int Correct, int LikelyGuessedRight, int KnowledgeGap, int Careless, int NotReached, int Wrong,
        int Fluent = 0, int ConfidentlyWrong = 0)
    {
        public int Total => Correct + LikelyGuessedRight + KnowledgeGap + Careless + NotReached + Wrong + Fluent + ConfidentlyWrong;

        /// <summary>Số câu sai THẬT SỰ vì không biết (không tính ẩu và không tính chưa làm).</summary>
        public int RealGaps => KnowledgeGap + Wrong;
    }

    /// <summary>
    /// Phân loại toàn bộ câu của một lượt làm bài.
    /// </summary>
    /// <param name="items">Các câu, theo thứ tự bất kỳ.</param>
    /// <param name="ranOutOfTime">Lượt này có hết giờ không.</param>
    public static List<Kind> Classify(IReadOnlyList<Item>? items, bool ranOutOfTime)
    {
        var kq = new List<Kind>();
        if (items == null || items.Count == 0) return kq;

        // Thống kê thời gian trên thang log, chỉ từ những câu CÓ số liệu.
        var logs = items.Where(i => i.Seconds is > 0).Select(i => Math.Log(i.Seconds!.Value)).ToList();
        double? tb = null, dlc = null;
        if (logs.Count >= MinSamplesForZ)
        {
            tb = logs.Average();
            var phuongSai = logs.Sum(x => (x - tb.Value) * (x - tb.Value)) / logs.Count;
            dlc = Math.Sqrt(phuongSai);
            // Mọi câu tốn thời gian y hệt nhau ⇒ không có biến thiên để so ⇒ z vô nghĩa.
            if (dlc < 1e-6) dlc = null;
        }

        foreach (var it in items)
        {
            kq.Add(PhanLoai(it, ranOutOfTime, tb, dlc));
        }
        return kq;
    }

    /// <summary>Xác suất làm đúng nếu thật sự giải: IRT của người này nếu có, không thì 3PL với năng lực trung bình (θ = 0).</summary>
    public static double SolveProbability(Item it)
    {
        if (it.PCorrect is double p && double.IsFinite(p)) return Math.Clamp(p, 0, 1);
        var c = Math.Clamp(it.Chance, 0, 0.95);
        return c + (1 - c) / (1 + Math.Exp(it.Difficulty));
    }

    private static Kind PhanLoai(Item it, bool ranOutOfTime, double? tb, double? dlc)
    {
        if (!it.Answered && ranOutOfTime) return Kind.NotReached;

        double? z = null;
        if (it.Seconds is > 0 && tb.HasValue && dlc.HasValue)
            z = (Math.Log(it.Seconds.Value) - tb.Value) / dlc.Value;

        var nhanhVoLy = it.Seconds is > 0 && it.Seconds.Value < AbsurdlyFastSeconds;
        // ① Nhanh hơn cả thời gian đọc đề của CHÍNH câu này (không biết độ dài đề ⇒ dùng ngưỡng sàn).
        var chuaKipDoc = it.Seconds is > 0 && it.Seconds.Value < Math.Max(AbsurdlyFastSeconds, it.ReadSeconds);

        if (!it.Correct)
        {
            if (nhanhVoLy || chuaKipDoc || z <= FastZ) return Kind.Careless;
            // ③ Sai mà tự báo chắc chắn: không phải "chưa biết" mà là "đang biết SAI".
            if (it.Answered && it.Confident == true) return Kind.ConfidentlyWrong;
            if (z >= SlowZ) return Kind.KnowledgeGap;
            return Kind.Wrong;
        }

        // ③ Tự báo phân vân mà đúng: chính người học xác nhận đó là may.
        if (it.Confident == false) return Kind.LikelyGuessedRight;

        var pGiai = SolveProbability(it);
        // ①+② Chưa kịp đọc đề VÀ câu khó với người này VÀ không tự báo chắc ⇒ chưa tính là chắc.
        if (chuaKipDoc && pGiai < SurprisingBelow && it.Confident != true) return Kind.LikelyGuessedRight;
        // Nhanh (hơn nhịp của mình, hoặc rất nhanh nhưng người học báo chắc) trên câu khó ⇒ THÀNH THẠO.
        if ((z <= FastZ || chuaKipDoc) && pGiai < HardBelow) return Kind.Fluent;

        return Kind.Correct;
    }

    /// <summary>Gộp kết quả phân loại thành thống kê.</summary>
    public static Tally Summarize(IEnumerable<Kind>? kinds)
    {
        var d = new Dictionary<Kind, int>();
        foreach (var k in kinds ?? Enumerable.Empty<Kind>())
            d[k] = d.GetValueOrDefault(k) + 1;
        return new Tally(
            d.GetValueOrDefault(Kind.Correct),
            d.GetValueOrDefault(Kind.LikelyGuessedRight),
            d.GetValueOrDefault(Kind.KnowledgeGap),
            d.GetValueOrDefault(Kind.Careless),
            d.GetValueOrDefault(Kind.NotReached),
            d.GetValueOrDefault(Kind.Wrong),
            d.GetValueOrDefault(Kind.Fluent),
            d.GetValueOrDefault(Kind.ConfidentlyWrong));
    }

    /// <summary>
    /// Một câu nhận xét cho người học, ưu tiên điều QUAN TRỌNG NHẤT. Trả chuỗi rỗng nếu không có gì đáng nói — im lặng tốt
    /// hơn một câu nhận xét chung chung.
    ///
    /// 🔧 (đợt 46) Lời lẽ: không bao giờ nói "bạn đoán bừa". Câu chưa chắc được gọi đúng tên là CHƯA CHẮC, kèm cách làm rõ.
    /// </summary>
    /// <param name="repeatedItems">
    /// 🆕 (đợt 46) Các câu là câu ĐÃ GẶP (bài "Làm lại câu sai", nộp lại cả bài). Trả lời nhanh mà đúng ở đó là nhớ đáp án
    /// vừa xem, không phải thành thạo — và cũng không phải "may" — nên hai lời nhận xét đó bị tắt; các nhận xét về hết
    /// giờ, ẩu, hiểu nhầm, lỗ hổng vẫn giữ.
    /// </param>
    public static string Verdict(Tally t, bool repeatedItems = false)
    {
        if (t.Total == 0) return string.Empty;

        if (t.NotReached >= 2)
            return $"Bạn bỏ dở {t.NotReached} câu cuối vì hết giờ — vấn đề nằm ở TỐC ĐỘ, không phải ở kiến thức. Những câu đó không bị tính là điểm yếu.";

        if (t.Careless >= 2 && t.Careless >= t.KnowledgeGap)
            return $"{t.Careless} câu bạn sai sau khi trả lời rất nhanh so với nhịp thường của chính bạn. Đây là lỗi ẩu chứ không phải không biết — đọc kỹ đề trước khi chọn.";

        if (t.ConfidentlyWrong >= 2)
            return $"{t.ConfidentlyWrong} câu bạn sai trong khi báo là chắc chắn — dấu hiệu đang HIỂU NHẦM chứ không phải chưa học. Đọc kỹ phần giải thích của đúng những câu đó.";

        if (t.KnowledgeGap >= 2)
            return $"{t.KnowledgeGap} câu bạn suy nghĩ lâu mà vẫn sai. Đây là lỗ hổng kiến thức thật sự, nên ưu tiên ôn lại trước.";

        if (repeatedItems) return string.Empty;

        if (t.LikelyGuessedRight >= 2)
            return $"{t.LikelyGuessedRight} câu khó bạn trả lời đúng nhưng chưa tính là chắc (nhanh hơn cả thời gian đọc đề, hoặc bạn báo là phân vân). Gặp lại câu tương tự sau vài ngày sẽ rõ.";

        if (t.Fluent >= 2)
            return $"{t.Fluent} câu khó bạn trả lời nhanh mà vẫn đúng — phần này bạn đã thành thạo.";

        return string.Empty;
    }
}
