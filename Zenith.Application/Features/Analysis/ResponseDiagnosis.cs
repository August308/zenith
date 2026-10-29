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

    /// <summary>Kết luận cho MỘT câu.</summary>
    public enum Kind
    {
        /// <summary>Đúng, không có gì bất thường.</summary>
        Correct = 0,
        /// <summary>Đúng nhưng nhanh đến mức đáng ngờ trên một câu khó — có thể đoán trúng.</summary>
        LikelyGuessedRight = 1,
        /// <summary>Sai sau khi vật lộn lâu — lỗ hổng kiến thức THẬT, tín hiệu mạnh nhất.</summary>
        KnowledgeGap = 2,
        /// <summary>Sai vì làm quá nhanh — biết mà ẩu, không phải không biết.</summary>
        Careless = 3,
        /// <summary>Không kịp làm vì hết giờ — không được tính là không biết.</summary>
        NotReached = 4,
        /// <summary>Sai, không đủ dữ liệu thời gian để nói gì thêm.</summary>
        Wrong = 5
    }

    /// <summary>Một câu đã chấm, kèm số liệu thời gian nếu có.</summary>
    /// <param name="Correct">Kết quả chấm.</param>
    /// <param name="Answered">Người học có chọn gì không (bỏ trống ≠ chọn sai).</param>
    /// <param name="Seconds">Thời gian làm câu này. Null = không có số liệu (lượt làm cũ).</param>
    /// <param name="Difficulty">Độ khó logit — chỉ dùng để nhận diện "đoán trúng câu khó".</param>
    public readonly record struct Item(bool Correct, bool Answered, double? Seconds, double Difficulty);

    /// <summary>Thống kê gộp của một lượt hoặc một chủ đề.</summary>
    public sealed record Tally(
        int Correct, int LikelyGuessedRight, int KnowledgeGap, int Careless, int NotReached, int Wrong)
    {
        public int Total => Correct + LikelyGuessedRight + KnowledgeGap + Careless + NotReached + Wrong;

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

        // Trung bình và độ lệch chuẩn của ln(thời gian), chỉ trên những câu CÓ số liệu.
        var logs = items.Where(i => i.Seconds is > 0).Select(i => Math.Log(i.Seconds!.Value)).ToList();
        double? tb = null, dlc = null;
        if (logs.Count >= MinSamplesForZ)
        {
            tb = logs.Average();
            var phuongSai = logs.Sum(x => (x - tb.Value) * (x - tb.Value)) / logs.Count;
            dlc = Math.Sqrt(phuongSai);
            // Độ lệch chuẩn ~0 nghĩa là mọi câu tốn thời gian y hệt nhau (rất hiếm, hoặc dữ liệu
            // giả). Khi đó mọi z đều bằng 0 hoặc vô định ⇒ coi như không có số liệu.
            if (dlc < 1e-6) dlc = null;
        }

        foreach (var it in items)
        {
            kq.Add(PhanLoai(it, ranOutOfTime, tb, dlc));
        }
        return kq;
    }

    private static Kind PhanLoai(Item it, bool ranOutOfTime, double? tb, double? dlc)
    {
        // ① Chưa trả lời + bài hết giờ ⇒ CHƯA LÀM TỚI. Phải xét trước mọi thứ khác: đây là ca
        //    mà bản cũ ghi nhận thành "không biết", và nó làm sai lệch đúng chủ đề nằm cuối đề.
        if (!it.Answered && ranOutOfTime) return Kind.NotReached;

        double? z = null;
        if (it.Seconds is > 0 && tb.HasValue && dlc.HasValue)
            z = (Math.Log(it.Seconds.Value) - tb.Value) / dlc.Value;

        var nhanhVoLy = it.Seconds is > 0 && it.Seconds.Value < AbsurdlyFastSeconds;

        if (!it.Correct)
        {
            // ② Sai + quá nhanh so với chính mình ⇒ ẩu, không phải không biết.
            if (nhanhVoLy || z <= FastZ) return Kind.Careless;
            // ③ Sai + vật lộn lâu ⇒ lỗ hổng kiến thức thật. Đây là tín hiệu ĐÁNG TIN NHẤT trong
            //    cả hệ thống: người học đã thật sự cố gắng và vẫn không làm được.
            if (z >= SlowZ) return Kind.KnowledgeGap;
            return Kind.Wrong;
        }

        // ④ Đúng + rất nhanh + câu KHÓ ⇒ nhiều khả năng đoán trúng. Đòi cả ba điều kiện vì
        //    người giỏi làm nhanh câu dễ là chuyện bình thường, không có gì đáng ngờ.
        if ((nhanhVoLy || z <= FastZ) && it.Difficulty > 0.5) return Kind.LikelyGuessedRight;

        return Kind.Correct;
    }

    /// <summary>Đếm theo loại.</summary>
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
            d.GetValueOrDefault(Kind.Wrong));
    }

    /// <summary>
    /// Một câu kết luận cho người học. Trả về chuỗi rỗng khi không có gì đáng nói — thà im
    /// lặng còn hơn nhận xét bừa, vì một chẩn đoán sai làm hỏng niềm tin vào mọi chẩn đoán sau.
    /// </summary>
    public static string Verdict(Tally t)
    {
        if (t.Total == 0) return string.Empty;

        if (t.NotReached >= 2)
            return $"Bạn bỏ dở {t.NotReached} câu cuối vì hết giờ — vấn đề nằm ở TỐC ĐỘ, không phải ở kiến thức. Những câu đó không bị tính là điểm yếu.";

        if (t.Careless >= 2 && t.Careless >= t.KnowledgeGap)
            return $"{t.Careless} câu bạn sai sau khi trả lời rất nhanh so với nhịp thường của chính bạn. Đây là lỗi ẩu chứ không phải không biết — đọc kỹ đề trước khi chọn.";

        if (t.KnowledgeGap >= 2)
            return $"{t.KnowledgeGap} câu bạn suy nghĩ lâu mà vẫn sai. Đây là lỗ hổng kiến thức thật sự, nên ưu tiên ôn lại trước.";

        if (t.LikelyGuessedRight >= 2)
            return $"{t.LikelyGuessedRight} câu khó bạn trả lời đúng rất nhanh — có thể là may. Thử làm lại những câu đó sau vài ngày để chắc chắn.";

        return string.Empty;
    }
}
