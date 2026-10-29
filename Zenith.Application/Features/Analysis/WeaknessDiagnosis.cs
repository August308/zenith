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
/// Mỗi yếu tố cho điểm 0–100 và MỘT câu bằng chứng có con số; yếu tố chính là cái điểm cao nhất (≥ 35). Chủ đề yếu
/// mà không yếu tố nào vượt ngưỡng ⇒ coi là ChuaNam (mặc định an toàn: học lại phần đó).
///
/// ━━ NGƯỠNG "ĐỦ DỮ LIỆU" ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Dưới <see cref="MinAnswers"/> câu thì không kết luận gì (trang ghi "chưa đủ dữ liệu") — chẩn đoán một chủ đề
/// từ 2 câu là bịa. Thuần: không đọc CSDL, không gọi AI; "bây giờ" là tham số.
/// </summary>
public static class WeaknessDiagnosis
{
    public enum Factor { ChuaNam = 0, HieuNham = 1, Quen = 2, HongNen = 3, Voi = 4, LungLay = 5 }

    public const int MinAnswers = 3;
    public const double WeakPercent = 70;        // dưới mức này mới coi là điểm yếu
    public const double PrimaryThreshold = 35;   // yếu tố phải đạt ngần này điểm mới được gọi là "chính"
    public const int ForgetGapDays = 7;
    public const double RushRatio = 0.5;
    public const double SlowRatio = 1.5;

    /// <summary>Một lần trả lời. <paramref name="Difficulty"/>: thang logit Rasch (âm = dễ).</summary>
    public sealed record Answer(
        string Topic, Guid QuestionId, bool Correct, string? Chosen, string CorrectAnswer, QuestionType Type,
        double Difficulty, double? Seconds, DateTime AtUtc, Guid? DocumentId, string QuestionText);

    public sealed record FactorScore(Factor Factor, double Score, string Evidence);

    public sealed record TopicDiagnosis(
        string Topic, int Answered, int Correct, double Percent, bool Enough, bool IsWeak,
        Factor? Primary, IReadOnlyList<FactorScore> Factors, Guid? DocumentId,
        string? Misconception, IReadOnlyList<string> WeakPrerequisites);

    public static string Label(Factor f) => f switch
    {
        Factor.ChuaNam => "Chưa nắm", Factor.HieuNham => "Hiểu nhầm", Factor.Quen => "Quên",
        Factor.HongNen => "Hổng nền", Factor.Voi => "Vội", _ => "Lung lay",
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
        _ => "Luyện cho chắc",
    };

    /// <summary>
    /// Chẩn đoán mọi chủ đề. <paramref name="prerequisitesOf"/>: chủ đề → các chủ đề tiên quyết (null = chưa có bản đồ
    /// tiên quyết, bỏ qua yếu tố HongNen). Nhãn rỗng nghĩa (TopicFilter) bị loại.
    /// </summary>
    public static List<TopicDiagnosis> Diagnose(
        IReadOnlyList<Answer>? answers, Func<string, IReadOnlyList<string>>? prerequisitesOf, DateTime nowUtc)
    {
        var ketQua = new List<TopicDiagnosis>();
        if (answers is null || answers.Count == 0) return ketQua;

        // Nhịp BÌNH THƯỜNG của chính người này (trung vị số giây mỗi câu) — "nhanh" và "chậm" là so với bản thân họ,
        // không so với một con số cố định: người đọc chậm bẩm sinh không bị gắn nhãn "lung lay" oan.
        var giay = answers.Where(a => a.Seconds is > 0).Select(a => a.Seconds!.Value).OrderBy(x => x).ToList();
        double? trungVi = giay.Count >= 5 ? giay[giay.Count / 2] : null;

        var nhom = answers
            .Where(a => !TopicFilter.IsMeaningless(a.Topic))
            .GroupBy(a => a.Topic.Trim(), StringComparer.OrdinalIgnoreCase)
            .ToList();

        // Lượt 1: số liệu cơ bản (cần cho yếu tố HongNen của chủ đề khác).
        var phanTram = nhom.ToDictionary(g => g.Key, g => g.Count() > 0 ? 100.0 * g.Count(a => a.Correct) / g.Count() : 0,
            StringComparer.OrdinalIgnoreCase);
        var duDuLieu = nhom.ToDictionary(g => g.Key, g => g.Count() >= MinAnswers, StringComparer.OrdinalIgnoreCase);

        foreach (var g in nhom)
        {
            var ds = g.OrderBy(a => a.AtUtc).ToList();
            var n = ds.Count;
            var dung = ds.Count(a => a.Correct);
            var pct = Math.Round(100.0 * dung / n, 1);
            var du = n >= MinAnswers;
            var yeu = du && pct < WeakPercent;
            var docId = ds.Where(a => a.DocumentId.HasValue).GroupBy(a => a.DocumentId!.Value)
                          .OrderByDescending(x => x.Count()).Select(x => (Guid?)x.Key).FirstOrDefault();

            var yeuTo = new List<FactorScore>();
            string? hieuNham = null;
            var nenYeu = new List<string>();
            if (yeu)
            {
                var sai = ds.Where(a => !a.Correct).ToList();

                // ① Chưa nắm: tỉ lệ câu sai rơi vào câu dễ/vừa (độ khó ≤ 0), nhân với độ hụt so với ngưỡng vững.
                var saiDe = sai.Count(a => a.Difficulty <= 0);
                var deTong = ds.Count(a => a.Difficulty <= 0);
                if (saiDe > 0 && deTong > 0)
                {
                    var diem = 100.0 * saiDe / deTong * Math.Min(1, (WeakPercent - pct) / 40.0 + 0.3);
                    yeuTo.Add(new FactorScore(Factor.ChuaNam, Kep(diem), $"Sai {saiDe}/{deTong} câu dễ — chưa có phần kiến thức nền của chủ đề"));
                }

                // ② Hiểu nhầm: cùng một phương án sai lặp lại (bỏ câu điền khuyết — câu trả lời tự do không "trùng" được).
                var lapLai = sai.Where(a => a.Type != QuestionType.FillInBlank && !string.IsNullOrWhiteSpace(a.Chosen))
                    .GroupBy(a => ChuanHoa(a.Chosen!))
                    .OrderByDescending(x => x.Count()).ThenBy(x => x.Key, StringComparer.Ordinal)
                    .FirstOrDefault();
                if (lapLai is not null && lapLai.Count() >= 2)
                {
                    hieuNham = lapLai.First().Chosen!.Trim();
                    var diem = 100.0 * lapLai.Count() / Math.Max(2, sai.Count) + 20;
                    yeuTo.Add(new FactorScore(Factor.HieuNham, Kep(diem),
                        $"{lapLai.Count()}/{sai.Count} lần sai chọn cùng một đáp án: «{CatNgan(hieuNham, 80)}»"));
                }

                // ③ Quên: phần ĐẦU (trước khoảng nghỉ ≥ 7 ngày) đúng ≥ 70%, phần SAU tụt ≥ 30 điểm.
                var quen = TimQuen(ds);
                if (quen is { } q)
                    yeuTo.Add(new FactorScore(Factor.Quen, Kep(q.Drop * 1.2),
                        $"Từng đúng {q.EarlyCorrect}/{q.EarlyTotal} ({q.EarlyDate}) → {q.GapDays} ngày sau sai {q.LateWrong}/{q.LateTotal}"));

                // ④ Hổng nền: chủ đề tiên quyết đủ dữ liệu và dưới ngưỡng.
                if (prerequisitesOf is not null)
                {
                    foreach (var p in prerequisitesOf(g.Key) ?? Array.Empty<string>())
                    {
                        var khoa = phanTram.Keys.FirstOrDefault(k => string.Equals(k, p, StringComparison.OrdinalIgnoreCase));
                        if (khoa is not null && duDuLieu[khoa] && phanTram[khoa] < WeakPercent) nenYeu.Add(khoa);
                    }
                    if (nenYeu.Count > 0)
                    {
                        var yeuNhat = nenYeu.OrderBy(k => phanTram[k]).First();
                        yeuTo.Add(new FactorScore(Factor.HongNen, Kep(100 - phanTram[yeuNhat] + 10),
                            $"Chủ đề nền «{yeuNhat}» mới đạt {So(phanTram[yeuNhat])}%"));
                    }
                }

                // ⑤ Vội và ⑥ Lung lay: cần nhịp bình thường của người học.
                if (trungVi is double tv && tv > 0)
                {
                    var saiCoGio = sai.Where(a => a.Seconds is > 0).ToList();
                    var voi = saiCoGio.Count(a => a.Seconds!.Value < tv * RushRatio);
                    if (voi >= 2)
                        yeuTo.Add(new FactorScore(Factor.Voi, Kep(100.0 * voi / saiCoGio.Count),
                            $"{voi}/{saiCoGio.Count} câu sai trả lời trong dưới {So(tv * RushRatio)} giây (bình thường bạn mất {So(tv)} giây)"));

                    var dungCham = ds.Count(a => a.Correct && a.Seconds is > 0 && a.Seconds!.Value > tv * SlowRatio);
                    var daoChieu = ds.GroupBy(a => a.QuestionId).Count(x => x.Any(a => a.Correct) && x.Any(a => !a.Correct));
                    if (dungCham + daoChieu >= 2)
                        yeuTo.Add(new FactorScore(Factor.LungLay, Kep(100.0 * (dungCham + daoChieu) / n + 15),
                            daoChieu > 0
                                ? $"{daoChieu} câu lúc đúng lúc sai, {dungCham} câu đúng nhưng chậm gấp rưỡi bình thường"
                                : $"{dungCham} câu đúng nhưng chậm gấp rưỡi bình thường — biết mang máng"));
                }
            }

            yeuTo = yeuTo.OrderByDescending(f => f.Score).ThenBy(f => f.Factor).ToList();
            Factor? chinh = null;
            if (yeu) chinh = yeuTo.FirstOrDefault(f => f.Score >= PrimaryThreshold)?.Factor ?? Factor.ChuaNam;
            if (yeu && chinh == Factor.ChuaNam && yeuTo.All(f => f.Factor != Factor.ChuaNam))
                yeuTo.Insert(0, new FactorScore(Factor.ChuaNam, PrimaryThreshold,
                    $"Đúng {dung}/{n} câu ({So(pct)}%) — chưa thấy dấu hiệu nào khác, cần học lại phần này"));

            ketQua.Add(new TopicDiagnosis(g.Key, n, dung, pct, du, yeu, chinh, yeuTo, docId, hieuNham, nenYeu));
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
        var top = yeu.GroupBy(x => x.Primary!.Value).OrderByDescending(x => x.Count()).ThenBy(x => x.Key).Take(2).Select(x => Label(x.Key).ToLowerInvariant()).ToList();
        var ly = top.Count == 2 ? $"{top[0]} và {top[1]}" : top[0];
        var khongPhai = yeu.All(x => x.Primary == Factor.ChuaNam) ? "" : " — không phải vì chưa học";
        return $"Bạn yếu chủ yếu vì {ly}{khongPhai}";
    }

    // ── Phụ trợ ───────────────────────────────────────────────────────────────────────────────────

    private sealed record QuenInfo(double Drop, int EarlyCorrect, int EarlyTotal, string EarlyDate, int GapDays, int LateWrong, int LateTotal);

    /// <summary>Tìm khoảng nghỉ ≥ ForgetGapDays đầu tiên tách được "đầu đúng nhiều" và "sau sai nhiều".</summary>
    private static QuenInfo? TimQuen(List<Answer> ds)
    {
        for (var i = 1; i < ds.Count; i++)
        {
            var gap = (ds[i].AtUtc - ds[i - 1].AtUtc).TotalDays;
            if (gap < ForgetGapDays) continue;
            var dau = ds.Take(i).ToList();
            var sau = ds.Skip(i).ToList();
            if (dau.Count < 2 || sau.Count < 2) continue;
            var pDau = 100.0 * dau.Count(a => a.Correct) / dau.Count;
            var pSau = 100.0 * sau.Count(a => a.Correct) / sau.Count;
            if (pDau >= 70 && pDau - pSau >= 30)
                return new QuenInfo(pDau - pSau, dau.Count(a => a.Correct), dau.Count,
                    dau[^1].AtUtc.ToString("dd/MM", CultureInfo.InvariantCulture), (int)Math.Round(gap),
                    sau.Count(a => !a.Correct), sau.Count);
        }
        return null;
    }

    private static string ChuanHoa(string s) => string.Join(" ", s.Trim().ToLowerInvariant().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    private static double Kep(double x) => Math.Round(Math.Clamp(x, 0, 100), 1);
    private static string So(double x) => Math.Round(x).ToString(CultureInfo.InvariantCulture);
    private static string CatNgan(string s, int n) => s.Length <= n ? s : s[..(n - 1)].TrimEnd() + "…";
}
