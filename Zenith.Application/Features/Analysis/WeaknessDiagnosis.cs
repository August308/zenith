using System.Globalization;
using Zenith.Domain.Enums;

namespace Zenith.Application.Features.Analysis;

/// <summary>
/// 🆕 (2026-10-26, đợt 29) CHẨN ĐOÁN ĐIỂM YẾU THEO 6 YẾU TỐ — trả lời "VÌ SAO yếu", không chỉ "yếu bao nhiêu".
///
/// ━━ VÌ SAO ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// August (25/10): "phần phân tích điểm yếu này nó đâu có gì là liên quan đến điểm yếu của người dùng". Trang cũ
/// cho mọi chủ đề cùng một câu ("phần nền chưa vững, nên đọc lại tài liệu") và cùng một nút. Hai người cùng 40%
/// ở một chủ đề có thể yếu vì hai lý do ngược nhau — một người hiểu SAI một ý (cứ chọn đúng một phương án sai), một
/// người từng biết rồi QUÊN — và cách chữa đúng cho người này là sai cho người kia.
///
/// ━━ SÁU YẾU TỐ — mỗi cái đo bằng dữ liệu ĐÃ CÓ, không hỏi thêm người học ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
///   ChuaNam  sai cả câu DỄ (độ khó Rasch ≤ 0) — chưa có kiến thức nền của chủ đề
///   HieuNham lặp lại CÙNG một phương án sai (≥ 2 lần) — một cách hiểu sai cụ thể, chữa bằng đối chiếu
///   Quen     từng đúng (≥ 70%) rồi ≥ 7 ngày sau sai nhiều hơn hẳn — kiến thức có, trí nhớ phai
///   HongNen  chủ đề TIÊN QUYẾT cũng yếu (bản đồ tiên quyết) — chữa gốc trước
///   Voi      sai mà trả lời nhanh hơn hẳn nhịp bình thường CỦA CHÍNH NGƯỜI ĐÓ (&lt; 50% trung vị) — đọc lướt
///   LungLay  đúng nhưng chậm gấp rưỡi, hoặc cùng một câu lúc đúng lúc sai — biết mang máng, dễ đổ
///   ThuocDapAn (🆕 đợt 46) câu cũ đúng, câu mới sai — nhớ đáp án chứ chưa nắm chủ đề
/// Mỗi yếu tố cho điểm 0–100 và MỘT câu bằng chứng có con số; yếu tố chính là cái điểm cao nhất (≥ 35). Chủ đề yếu
/// mà không yếu tố nào vượt ngưỡng ⇒ coi là ChuaNam (mặc định an toàn: học lại phần đó).
///
/// ━━ NGƯỠNG "ĐỦ DỮ LIỆU" ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Dưới <see cref="MinAnswers"/> câu thì không kết luận gì (trang ghi "chưa đủ dữ liệu") — chẩn đoán một chủ đề
/// từ 2 câu là bịa. Thuần: không đọc CSDL, không gọi AI; "bây giờ" là tham số.
///
/// ━━ 🔧 (2026-11-30, đợt 46) MỘT THƯỚC ĐO, MỘT LỚP BẰNG CHỨNG, YẾU TỐ THỨ BẢY ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Trước đợt này cùng một chủ đề có thể "yếu" ở trang này mà "Khá" ở radar ngay phía trên: chẩn đoán dùng tỉ lệ THÔ của
/// MỌI lần trả lời (kể cả lần làm lại vừa xem đáp án) với ngưỡng "≥ 3 câu", còn radar dùng ước lượng đã trừ may rủi,
/// có trọng số thời gian, chỉ kết luận khi đủ chứng cứ. Nay:
///   • "Đủ dữ liệu" và "yếu" lấy từ CÙNG MasteryEstimate với radar, trên LẦN ĐẦU gặp mỗi câu gốc (Percent = AdjustedPercent).
///   • Hiểu nhầm: đếm câu GỐC khác nhau (không đếm lại cùng một câu làm lại), gom theo NHÃN hiểu nhầm của phương án sai
///     nếu AI đã gắn (DistractorNotes), và bỏ các phương án chung chung ("Sai", "Đúng", "Cả A và B"…). Bản cũ coi việc
///     chọn "Sai" ở năm câu Đúng/Sai khác nhau là "một cách hiểu sai cụ thể: «Sai»".
///   • Quên: đòi ≥ 3 câu trước VÀ ≥ 3 câu sau khoảng nghỉ (bản cũ 2/2 — một câu sai là đủ tụt 50 điểm), kèm dự báo trí
///     nhớ FSRS trong câu bằng chứng.
///   • Lung lay: chỉ tính chiều ĐÚNG → SAI khi gặp lại (bản cũ tính cả SAI → ĐÚNG, tức là coi việc học được là "lung lay"),
///     cùng câu đúng-mà-chậm và câu đúng-mà-tự-báo-phân-vân.
///   • 🆕 Thuộc đáp án: câu CŨ gặp lại sau ≥ 1 ngày đúng nhiều mà câu MỚI vẫn sai — chữa bằng câu mới, không phải học lại.
/// </summary>
public static class WeaknessDiagnosis
{
    public enum Factor { ChuaNam = 0, HieuNham = 1, Quen = 2, HongNen = 3, Voi = 4, LungLay = 5, ThuocDapAn = 6 }

    public const int MinAnswers = 3;
    public const double WeakPercent = MasteryEstimate.MasteryThreshold;   // dưới mức này mới coi là điểm yếu
    public const double PrimaryThreshold = 35;   // yếu tố phải đạt ngần này điểm mới được gọi là "chính"
    public const int ForgetGapDays = 7;
    /// <summary>🔧 (đợt 46) Số câu tối thiểu ở MỖI phía khoảng nghỉ để nói "quên" (trước: 2).</summary>
    public const int ForgetMinEachSide = 3;
    public const double RushRatio = 0.5;
    public const double SlowRatio = 1.5;
    /// <summary>🆕 (đợt 46) Thuộc đáp án: ≥ chừng này lần gặp lại câu cũ (sau ≥ 1 ngày) ...</summary>
    public const int RoteMinRepeats = 3;
    /// <summary>... đúng ≥ tỉ lệ này, trong khi câu mới dưới <see cref="RoteNewBelow"/>%.</summary>
    public const double RoteRepeatAccuracy = 0.8;
    public const double RoteNewBelow = 50;

    /// <summary>
    /// Một lần trả lời. <paramref name="Difficulty"/>: thang logit Rasch (âm = dễ).
    /// 🆕 (đợt 46) Các trường cuối có mặc định để nơi gọi cũ (và test) không phải đổi: <paramref name="Chance"/> xác suất
    /// đoán trúng; <paramref name="RootQuestionId"/> câu gốc (null = chính nó); <paramref name="Confident"/> tự báo chắc
    /// chắn; <paramref name="MisconceptionTag"/> nhãn hiểu nhầm của phương án sai đã chọn; <paramref name="ReadSeconds"/>
    /// thời gian đọc tối thiểu; <paramref name="AttemptRapid"/> cả lượt nhanh hơn thời gian đọc (lượt không có giờ từng câu).
    /// </summary>
    public sealed record Answer(
        string Topic, Guid QuestionId, bool Correct, string? Chosen, string CorrectAnswer, QuestionType Type,
        double Difficulty, double? Seconds, DateTime AtUtc, Guid? DocumentId, string QuestionText,
        double Chance = 0.25, Guid? RootQuestionId = null, bool? Confident = null, string? MisconceptionTag = null,
        double ReadSeconds = 0, bool AttemptRapid = false)
    {
        public Guid Root => RootQuestionId ?? QuestionId;
        public bool Answered => !string.IsNullOrWhiteSpace(Chosen);
        /// <summary>Nhanh hơn thời gian đọc đề (cùng luật với LearningEvidence.Item.IsRapid).</summary>
        public bool IsRapid => Answered && (Seconds is > 0 ? Seconds.Value < Math.Max(LearningEvidence.MinReadSeconds, ReadSeconds) : AttemptRapid);
        public double EvidenceWeight => IsRapid || (Correct && Confident == false) ? 0.5 : 1.0;
    }

    public sealed record FactorScore(Factor Factor, double Score, string Evidence);

    /// <summary>
    /// Chẩn đoán một chủ đề. 🔧 (đợt 46) <paramref name="Answered"/>/<paramref name="Correct"/> đếm LẦN ĐẦU gặp câu;
    /// <paramref name="Percent"/> là ước lượng đã trừ may rủi (= AdjustedPercent của radar). Các trường cuối: mức
    /// (MasteryEstimate.LevelOf), khoảng tin cậy, số lần gặp lại câu cũ, trí nhớ FSRS hôm nay.
    /// </summary>
    public sealed record TopicDiagnosis(
        string Topic, int Answered, int Correct, double Percent, bool Enough, bool IsWeak,
        Factor? Primary, IReadOnlyList<FactorScore> Factors, Guid? DocumentId,
        string? Misconception, IReadOnlyList<string> WeakPrerequisites,
        string Level = "Chưa rõ", double Lower = 0, double Upper = 100, int Repeats = 0, double? RetentionPercent = null);

    public static string Label(Factor f) => f switch
    {
        Factor.ChuaNam => "Chưa nắm", Factor.HieuNham => "Hiểu nhầm", Factor.Quen => "Quên",
        Factor.HongNen => "Hổng nền", Factor.Voi => "Vội", Factor.ThuocDapAn => "Thuộc đáp án", _ => "Lung lay",
    };

    /// <summary>Lớp CSS của từng yếu tố (màu thống nhất ở trang Phân tích và Gia sư).</summary>
    public static string Css(Factor f) => "f-" + f.ToString().ToLowerInvariant();

    /// <summary>Cách chữa — câu ngắn trên nút hành động.</summary>
    public static string Remedy(Factor f) => f switch
    {
        Factor.ChuaNam => "Học lại đúng phần này",
        Factor.HieuNham => "Chữa hiểu nhầm",
        Factor.Quen => "Ôn giãn cách",
        Factor.HongNen => "Chữa chủ đề nền trước",
        Factor.Voi => "Luyện đọc kỹ đề",
        Factor.ThuocDapAn => "Luyện bằng câu mới",
        _ => "Luyện cho chắc",
    };

    // Một lần trả lời đã gắn thứ tự gặp theo câu gốc.
    private sealed record Lan(Answer A, int Exposure, double? Since, bool? PrevCorrect)
    {
        public bool First => Exposure == 1;
        public bool SameDay => Exposure > 1 && Since is < LearningEvidence.SameDayRepeatDays;
        public bool Delayed => Exposure > 1 && !SameDay;
    }

    /// <summary>
    /// Chẩn đoán mọi chủ đề. <paramref name="prerequisitesOf"/>: chủ đề → các chủ đề tiên quyết (null = chưa có bản đồ
    /// tiên quyết, bỏ qua yếu tố HongNen). Nhãn rỗng nghĩa (TopicFilter) bị loại.
    /// </summary>
    public static List<TopicDiagnosis> Diagnose(
        IReadOnlyList<Answer>? answers, Func<string, IReadOnlyList<string>>? prerequisitesOf, DateTime nowUtc)
    {
        var ketQua = new List<TopicDiagnosis>();
        if (answers is null || answers.Count == 0) return ketQua;

        // Thứ tự gặp theo câu gốc — CÙNG luật với LearningEvidence (lần 1 = hiểu biết, lần sau = trí nhớ, trong ngày = bỏ).
        var lanGap = new Dictionary<Guid, (int N, DateTime At, bool Ok)>();
        var tatCa = new List<Lan>(answers.Count);
        foreach (var a in answers.Select((a, i) => (a, i)).OrderBy(x => x.a.AtUtc).ThenBy(x => x.i).Select(x => x.a))
        {
            if (lanGap.TryGetValue(a.Root, out var t))
            {
                tatCa.Add(new Lan(a, t.N + 1, Math.Max(0, (a.AtUtc - t.At).TotalDays), t.Ok));
                lanGap[a.Root] = (t.N + 1, a.AtUtc, a.Correct);
            }
            else
            {
                tatCa.Add(new Lan(a, 1, null, null));
                lanGap[a.Root] = (1, a.AtUtc, a.Correct);
            }
        }

        // Nhịp BÌNH THƯỜNG của chính người này (trung vị số giây mỗi câu) — "nhanh" và "chậm" là so với bản thân họ,
        // không so với một con số cố định: người đọc chậm bẩm sinh không bị gắn nhãn "lung lay" oan.
        var giay = tatCa.Where(l => !l.SameDay && l.A.Seconds is > 0).Select(l => l.A.Seconds!.Value).OrderBy(x => x).ToList();
        double? trungVi = giay.Count >= 5 ? giay[giay.Count / 2] : null;

        var nhom = tatCa
            .Where(l => !TopicFilter.IsMeaningless(l.A.Topic))
            .GroupBy(l => l.A.Topic.Trim(), StringComparer.OrdinalIgnoreCase)
            .ToList();

        // Lượt 1: ước lượng của mọi chủ đề (cần cho yếu tố HongNen của chủ đề khác).
        var uocLuong = nhom.ToDictionary(g => g.Key, g => MasteryEstimate.For(g.Where(l => l.First).Select(l =>
                new MasteryEstimate.Response(l.A.Correct, Math.Max(0, (nowUtc - l.A.AtUtc).TotalDays), l.A.Chance, l.A.EvidenceWeight)).ToList()),
            StringComparer.OrdinalIgnoreCase);

        foreach (var g in nhom)
        {
            var moi = g.Where(l => !l.SameDay).ToList();           // mọi lần có giá trị bằng chứng
            var dau = moi.Where(l => l.First).Select(l => l.A).ToList();
            var lai = moi.Where(l => l.Delayed).ToList();
            var e = uocLuong[g.Key];
            var n = dau.Count;
            var dung = dau.Count(a => a.Correct);
            var pct = e.Adjusted;
            var du = e.IsConfident;
            var yeu = MasteryEstimate.IsWeak(e);
            var muc = MasteryEstimate.LevelOf(e.IsConfident, e.Adjusted, e.Lower, e.Upper);
            var nho = TopicMemory.For(moi.Select(l => new TopicMemory.Review(l.A.AtUtc, l.A.Correct, l.A.Chance)), nowUtc);
            double? conNho = nho.HasData ? nho.RetentionPercent : null;
            var docId = g.Select(l => l.A).Where(a => a.DocumentId.HasValue).GroupBy(a => a.DocumentId!.Value)
                          .OrderByDescending(x => x.Count()).ThenBy(x => x.Key).Select(x => (Guid?)x.Key).FirstOrDefault();

            var yeuTo = new List<FactorScore>();
            string? hieuNham = null;
            var nenYeu = new List<string>();
            if (yeu)
            {
                var sai = dau.Where(a => !a.Correct).ToList();

                // ① Chưa nắm: tỉ lệ câu sai rơi vào câu dễ/vừa (độ khó ≤ 0), nhân với độ hụt so với ngưỡng vững.
                var saiDe = sai.Count(a => a.Difficulty <= 0);
                var deTong = dau.Count(a => a.Difficulty <= 0);
                if (saiDe > 0 && deTong > 0)
                {
                    var diem = 100.0 * saiDe / deTong * Math.Min(1, (WeakPercent - pct) / 40.0 + 0.3);
                    yeuTo.Add(new FactorScore(Factor.ChuaNam, Kep(diem), $"Sai {saiDe}/{deTong} câu dễ — chưa có phần kiến thức nền của chủ đề"));
                }

                // ② Hiểu nhầm: cùng một Ý sai lặp lại trên ≥ 2 câu GỐC khác nhau. Gom theo nhãn hiểu nhầm (nếu AI đã gắn cho
                // phương án) hoặc theo chính phương án; bỏ câu điền khuyết (câu trả lời tự do không "trùng" được) và các
                // phương án chung chung — chọn "Sai" ở năm câu Đúng/Sai khác nhau không phải là một cách hiểu sai.
                var saiCoY = moi.Where(l => !l.A.Correct && l.A.Answered && l.A.Type != QuestionType.FillInBlank
                                            && (l.A.MisconceptionTag is not null || !DistractorNotes.IsGeneric(l.A.Chosen)))
                                .Select(l => l.A).ToList();
                var lapLai = saiCoY
                    .GroupBy(a => a.MisconceptionTag is { } tag ? "#" + DistractorNotes.Key(tag) : DistractorNotes.Key(a.Chosen))
                    .Select(x => (Nhom: x, Cau: x.Select(a => a.Root).Distinct().Count()))
                    .OrderByDescending(x => x.Cau).ThenByDescending(x => x.Nhom.Count()).ThenBy(x => x.Nhom.Key, StringComparer.Ordinal)
                    .FirstOrDefault();
                if (lapLai.Nhom is not null && lapLai.Cau >= 2)
                {
                    var dau1 = lapLai.Nhom.First();
                    hieuNham = dau1.MisconceptionTag ?? DistractorNotes.StripLetter(dau1.Chosen!).Trim();
                    var chac = lapLai.Nhom.Count(a => a.Confident == true);
                    var diem = 100.0 * lapLai.Cau / Math.Max(2, sai.Count) + 20 + (chac > 0 ? 15 : 0);
                    var phuongAn = dau1.MisconceptionTag is null ? "" : $" (vd. chọn «{CatNgan(DistractorNotes.StripLetter(dau1.Chosen!).Trim(), 50)}»)";
                    yeuTo.Add(new FactorScore(Factor.HieuNham, Kep(diem),
                        $"{lapLai.Cau}/{Math.Max(lapLai.Cau, sai.Count)} câu sai cùng một ý: «{CatNgan(hieuNham, 80)}»{phuongAn}"
                        + (chac > 0 ? $" — {chac} lần bạn báo là chắc chắn" : "")));
                }

                // ③ Quên: phần ĐẦU (trước khoảng nghỉ ≥ 7 ngày) đúng ≥ 70%, phần SAU tụt ≥ 30 điểm — mỗi phía ≥ 3 câu.
                var quen = TimQuen(moi.Select(l => l.A).ToList());
                if (quen is { } q)
                    yeuTo.Add(new FactorScore(Factor.Quen, Kep(q.Drop * 1.2),
                        $"Từng đúng {q.EarlyCorrect}/{q.EarlyTotal} ({q.EarlyDate}) → {q.GapDays} ngày sau sai {q.LateWrong}/{q.LateTotal}"
                        + (conNho is double r ? $" · trí nhớ ước còn ~{r:0}%" : "")));

                // ④ Hổng nền: chủ đề tiên quyết đủ chứng cứ và cần ôn (cùng luật "yếu" với chủ đề đang xét).
                if (prerequisitesOf is not null)
                {
                    foreach (var p in prerequisitesOf(g.Key) ?? Array.Empty<string>())
                    {
                        var khoa = uocLuong.Keys.FirstOrDefault(k => string.Equals(k, p, StringComparison.OrdinalIgnoreCase));
                        if (khoa is not null && MasteryEstimate.IsWeak(uocLuong[khoa])) nenYeu.Add(khoa);
                    }
                    if (nenYeu.Count > 0)
                    {
                        var yeuNhat = nenYeu.OrderBy(k => uocLuong[k].Adjusted).First();
                        yeuTo.Add(new FactorScore(Factor.HongNen, Kep(100 - uocLuong[yeuNhat].Adjusted + 10),
                            $"Chủ đề nền «{yeuNhat}» mới đạt {So(uocLuong[yeuNhat].Adjusted)}%"));
                    }
                }

                // ⑤ Vội: câu sai trả lời nhanh hơn thời gian đọc đề, hoặc nhanh hơn hẳn nhịp của chính mình.
                // 🔧 (2026-12-10, đợt 51) Chấm trên TẤT CẢ câu sai, không chỉ câu sai có ghi giờ. Ảnh web thật: "Truy vấn SQL"
                // sai 6 câu, chỉ 2 câu có số liệu thời gian và cả 2 nhanh ⇒ "Vội" 100 điểm, thắng "Chưa nắm" (sai 4/5 câu dễ,
                // 80 điểm), rồi câu kết luận đầu trang khẳng định "không phải vì chưa học" — ngay trên dòng "sai 4/5 câu dễ".
                // Câu không có giờ là KHÔNG có bằng chứng vội, chứ không phải bằng chứng vội. Câu chữ vẫn nói đúng mẫu số
                // đã đo được, và nói rõ bao nhiêu câu sai không có số liệu.
                var saiCoGio = sai.Where(a => a.Seconds is > 0 || a.AttemptRapid).ToList();
                var voi = saiCoGio.Count(a => a.IsRapid || (trungVi is double tv0 && a.Seconds is > 0 && a.Seconds.Value < tv0 * RushRatio));
                if (voi >= 2)
                {
                    var khongGio = sai.Count - saiCoGio.Count;
                    yeuTo.Add(new FactorScore(Factor.Voi, Kep(100.0 * voi / sai.Count),
                        (trungVi is double tv1
                            ? $"{voi}/{saiCoGio.Count} câu sai có ghi giờ trả lời trong dưới {So(tv1 * RushRatio)} giây (bình thường bạn mất {So(tv1)} giây)"
                            : $"{voi}/{saiCoGio.Count} câu sai có ghi giờ trả lời nhanh hơn cả thời gian đọc hết đề")
                        + (khongGio > 0 ? $"; {khongGio} câu sai khác không có số liệu thời gian" : "")));
                }

                // ⑥ Lung lay: ĐÚNG rồi lại SAI khi gặp lại; đúng nhưng chậm gấp rưỡi; đúng mà tự báo phân vân.
                var dao = lai.Count(l => l.PrevCorrect == true && !l.A.Correct);
                var dungCham = trungVi is double tv2 ? dau.Count(a => a.Correct && a.Seconds is > 0 && a.Seconds!.Value > tv2 * SlowRatio) : 0;
                var phanVan = dau.Count(a => a.Correct && a.Confident == false);
                if (dao + dungCham + phanVan >= 2)
                {
                    var phan = new List<string>();
                    if (dao > 0) phan.Add($"{dao} câu đúng rồi lại sai khi gặp lại");
                    if (dungCham > 0) phan.Add($"{dungCham} câu đúng nhưng chậm gấp rưỡi bình thường");
                    if (phanVan > 0) phan.Add($"{phanVan} câu đúng mà bạn báo là phân vân");
                    yeuTo.Add(new FactorScore(Factor.LungLay, Kep(100.0 * (dao + dungCham + phanVan) / Math.Max(1, n + lai.Count) + 15),
                        string.Join(", ", phan) + " — biết mang máng"));
                }

                // ⑦ Thuộc đáp án: câu cũ gặp lại (sau ≥ 1 ngày) đúng nhiều, câu mới vẫn sai.
                if (lai.Count >= RoteMinRepeats && pct < RoteNewBelow)
                {
                    var laiDung = lai.Count(l => l.A.Correct);
                    var tiLe = (double)laiDung / lai.Count;
                    if (tiLe >= RoteRepeatAccuracy)
                        yeuTo.Add(new FactorScore(Factor.ThuocDapAn, Kep((100 * tiLe - pct) * 0.8 + 10),
                            $"Câu đã gặp lại: đúng {laiDung}/{lai.Count}; câu mới: chỉ ~{So(pct)}% — đang nhớ đáp án chứ chưa nắm chủ đề"));
                }
            }

            yeuTo = yeuTo.OrderByDescending(f => f.Score).ThenBy(f => f.Factor).ToList();
            Factor? chinh = null;
            if (yeu) chinh = yeuTo.FirstOrDefault(f => f.Score >= PrimaryThreshold)?.Factor ?? Factor.ChuaNam;
            if (yeu && chinh == Factor.ChuaNam && yeuTo.All(f => f.Factor != Factor.ChuaNam))
                yeuTo.Insert(0, new FactorScore(Factor.ChuaNam, PrimaryThreshold,
                    $"Đúng {dung}/{n} câu (~{So(pct)}% sau khi trừ may rủi) — chưa thấy dấu hiệu nào khác, cần học lại phần này"));

            ketQua.Add(new TopicDiagnosis(g.Key, n, dung, pct, du, yeu, chinh, yeuTo, docId, hieuNham, nenYeu,
                muc, e.Lower, e.Upper, lai.Count, conNho));
        }

        // Yếu nhất trước; cùng mức thì nhiều câu hơn trước (kết luận chắc hơn).
        return ketQua.OrderByDescending(d => d.IsWeak).ThenBy(d => d.Percent).ThenByDescending(d => d.Answered)
                     .ThenBy(d => d.Topic, StringComparer.Ordinal).ToList();
    }

    /// <summary>Câu kết luận đầu trang: hai yếu tố gặp nhiều nhất trong các điểm yếu.</summary>
    public static string Verdict(IReadOnlyList<TopicDiagnosis> d)
    {
        var yeu = d.Where(x => x.IsWeak && x.Primary.HasValue).ToList();
        if (yeu.Count == 0)
            return d.Any(x => x.Enough) ? "Chưa có chủ đề nào dưới mức vững — giữ nhịp ôn là đủ" : "Chưa đủ dữ liệu để chẩn đoán — làm thêm vài bài quiz nhé";
        var top = yeu.GroupBy(x => x.Primary!.Value).OrderByDescending(x => x.Count()).ThenBy(x => x.Key).Take(2).Select(x => x.Key).ToList();
        var ly = top.Count == 2 ? $"{LyDo(top[0])} và {LyDo(top[1])}" : LyDo(top[0]);
        // 🔧 (đợt 51) "— không phải vì chưa học" là một KHẲNG ĐỊNH, chỉ được nói khi không chủ đề yếu nào có bằng chứng
        // "Chưa nắm" đạt ngưỡng yếu tố chính. Bản cũ nói nó bất cứ khi nào yếu tố chính không phải Chưa nắm — kể cả khi
        // ngay dòng dưới ghi "Chưa nắm: sai 4/5 câu dễ".
        var coChuaNam = yeu.Any(x => x.Factors.Any(f => f.Factor == Factor.ChuaNam && f.Score >= PrimaryThreshold));
        var khongPhai = coChuaNam || top.Contains(Factor.ChuaNam) ? "" : " — không phải vì chưa học";
        return $"Bạn yếu chủ yếu vì {ly}{khongPhai}";
    }

    /// <summary>🆕 (đợt 51) Lý do đọc trọn câu sau "Bạn yếu chủ yếu vì …" — nhãn ngắn "chưa nắm" đứng một mình thì cụt.</summary>
    private static string LyDo(Factor f) => f switch
    {
        Factor.ChuaNam => "chưa nắm phần nền",
        Factor.HieuNham => "hiểu nhầm một ý cụ thể",
        Factor.Quen => "quên sau một thời gian không ôn",
        Factor.HongNen => "hổng kiến thức nền",
        Factor.Voi => "làm vội",
        Factor.ThuocDapAn => "nhớ đáp án thay vì nắm chủ đề",
        _ => "biết mang máng",
    };

    /// <summary>
    /// 🆕 (đợt 46) Tỉ trọng của từng yếu tố CHÍNH trong các điểm yếu (0–100, cộng lại 100) — cho biểu đồ "yếu vì đâu".
    /// </summary>
    public static IReadOnlyList<(Factor Factor, int Topics, double Share)> Shares(IReadOnlyList<TopicDiagnosis> d)
    {
        var yeu = d.Where(x => x.IsWeak && x.Primary.HasValue).ToList();
        if (yeu.Count == 0) return Array.Empty<(Factor, int, double)>();
        return yeu.GroupBy(x => x.Primary!.Value).OrderByDescending(x => x.Count()).ThenBy(x => x.Key)
                  .Select(x => (x.Key, x.Count(), Math.Round(100.0 * x.Count() / yeu.Count, 0))).ToList();
    }

    // ── Phụ trợ ───────────────────────────────────────────────────────────────────────────────────

    private sealed record QuenInfo(double Drop, int EarlyCorrect, int EarlyTotal, string EarlyDate, int GapDays, int LateWrong, int LateTotal);

    /// <summary>Tìm khoảng nghỉ ≥ ForgetGapDays đầu tiên tách được "đầu đúng nhiều" và "sau sai nhiều" (mỗi phía ≥ 3 câu).</summary>
    private static QuenInfo? TimQuen(List<Answer> ds)
    {
        ds = ds.OrderBy(a => a.AtUtc).ToList();
        for (var i = 1; i < ds.Count; i++)
        {
            var gap = (ds[i].AtUtc - ds[i - 1].AtUtc).TotalDays;
            if (gap < ForgetGapDays) continue;
            var dau = ds.Take(i).ToList();
            var sau = ds.Skip(i).ToList();
            if (dau.Count < ForgetMinEachSide || sau.Count < ForgetMinEachSide) continue;
            var pDau = 100.0 * dau.Count(a => a.Correct) / dau.Count;
            var pSau = 100.0 * sau.Count(a => a.Correct) / sau.Count;
            if (pDau >= 70 && pDau - pSau >= 30)
                return new QuenInfo(pDau - pSau, dau.Count(a => a.Correct), dau.Count,
                    dau[^1].AtUtc.ToString("dd/MM", CultureInfo.InvariantCulture), (int)Math.Round(gap),
                    sau.Count(a => !a.Correct), sau.Count);
        }
        return null;
    }

    private static double Kep(double x) => Math.Round(Math.Clamp(x, 0, 100), 1);
    private static string So(double x) => Math.Round(x).ToString(CultureInfo.InvariantCulture);
    private static string CatNgan(string s, int n) => s.Length <= n ? s : s[..(n - 1)].TrimEnd() + "…";
}
