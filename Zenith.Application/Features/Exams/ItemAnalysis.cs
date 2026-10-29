namespace Zenith.Application.Features.Exams;

/// <summary>
/// 🆕 (2026-10-08, đợt 24) PHÂN TÍCH CÂU HỎI SAU THI (item analysis) — thuần, chỉ làm số học trên bài làm.
///
/// Trả lời ba câu hỏi giảng viên cần sau một ca thi:
///   • Câu này DỄ hay KHÓ với lớp?                    → độ khó p = tỉ lệ làm đúng.
///   • Câu này có PHÂN LOẠI được người giỏi / người yếu? → độ phân biệt D và tương quan điểm–nhị phân.
///   • Phương án nhiễu nào không ai chọn, và đáp án có bị ghi nhầm không? → phân tích phương án.
///
/// ━━ CÔNG THỨC (lý thuyết trắc nghiệm cổ điển) ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
///   p   = số người đúng / số người làm bài            (người bỏ trống tính là SAI — họ đã thấy câu đó)
///   D   = (đúng ở nhóm trên − đúng ở nhóm dưới) / cỡ nhóm,  nhóm = 27% điểm cao nhất / thấp nhất
///   rpb = (M₁ − M₀) / s · √(p·q)                      M₁, M₀: điểm trung bình của người đúng / sai câu đó
///   KR-20 = k/(k−1) · (1 − Σpᵢqᵢ / s²)               s²: phương sai của SỐ CÂU ĐÚNG; k: số câu
///
/// ━━ NGƯỠNG ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// D ≥ 0,30 tốt · 0,10–0,29 tạm · dưới 0,10 kém · ÂM = câu có vấn đề (thường là sai đáp án). Đây là
/// các mốc dùng phổ biến trong tài liệu hướng dẫn phân tích câu hỏi; chúng là QUY ƯỚC để rà soát,
/// không phải định luật — vì thế lớp này chỉ GẮN CỜ, quyết định loại câu thuộc về giảng viên.
///
/// ━━ CỠ MẪU ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Dưới <see cref="MinForDiscrimination"/> bài, nhóm 27% chỉ có 1–2 người và D nhảy giữa −1 và +1 vì
/// một người. Khi đó D và rpb trả NULL (giao diện ghi "chưa đủ bài") thay vì một con số trông như
/// kết luận. Cùng nguyên tắc với trang Phân tích điểm yếu: không đủ chứng cứ thì nói là không đủ.
/// </summary>
public static class ItemAnalysis
{
    public const double GroupShare = 0.27;
    public const int MinForDiscrimination = 10;

    public const double TooEasy = 0.90;
    public const double TooHard = 0.20;
    public const double GoodDiscrimination = 0.30;
    public const double FairDiscrimination = 0.10;

    /// <summary>Phương án nhiễu được dưới 5% người chọn coi như "không hoạt động" — không ai bị nó đánh lừa.</summary>
    public const double NonFunctioningShare = 0.05;

    public const double PassMark = 5.0;
    public const int HistogramBins = 10;

    /// <summary>Một câu trong đề, phần cần cho phân tích.</summary>
    public sealed record ItemKey(Guid Id, IReadOnlyList<string> Options, int CorrectIndex);

    /// <summary>Câu trả lời của một người cho một câu. ChosenIndex theo đề GỐC; null = bỏ trống hoặc câu điền khuyết.</summary>
    public sealed record Answer(int? ChosenIndex, bool Answered, bool Correct);

    /// <summary>Một bài làm: điểm thang 10 và câu trả lời từng câu.</summary>
    public sealed record Sheet(double Score, IReadOnlyDictionary<Guid, Answer> ByItem);

    public sealed record OptionStat(int Index, string Text, bool IsKey, int Count, double Share, int UpperCount, int LowerCount, bool NonFunctioning, bool Suspicious);

    public sealed record ItemStat(
        Guid Id, int N, int CorrectCount, int Omitted,
        double Difficulty, double? Discrimination, double? PointBiserial,
        List<OptionStat> Options, List<string> Flags, string Verdict);

    public sealed record ExamStat(
        int N, double Mean, double Median, double StdDev, double Min, double Max,
        double? Kr20, int[] Histogram, double PassShare, bool EnoughForDiscrimination);

    public sealed record Report(ExamStat Exam, List<ItemStat> Items);

    public const string VerdictGood = "Tốt";
    public const string VerdictReview = "Cần xem lại";
    public const string VerdictBad = "Có vấn đề";
    public const string VerdictUnknown = "Chưa đủ bài";

    /// <summary>Cỡ của mỗi nhóm (trên / dưới): 27% số bài, làm tròn, ít nhất 1.</summary>
    public static int GroupSize(int n) => n <= 0 ? 0 : Math.Max(1, (int)Math.Round(n * GroupShare, MidpointRounding.AwayFromZero));

    public static Report Analyze(IReadOnlyList<ItemKey> items, IReadOnlyList<Sheet> sheets)
    {
        var n = sheets.Count;
        var duMau = n >= MinForDiscrimination;

        // Xếp theo điểm giảm dần; bằng điểm thì giữ thứ tự đưa vào (OrderBy của LINQ là sắp ỔN ĐỊNH)
        // để cùng dữ liệu luôn ra cùng hai nhóm.
        var xepHang = sheets.OrderByDescending(s => s.Score).ToList();
        var coNhom = GroupSize(n);
        var nhomTren = xepHang.Take(coNhom).ToList();
        var nhomDuoi = xepHang.Skip(Math.Max(0, n - coNhom)).ToList();

        var diem = sheets.Select(s => s.Score).ToList();
        var trungBinh = n == 0 ? 0 : diem.Average();
        var doLech = PopulationStdDev(diem);

        var ketQua = new List<ItemStat>(items.Count);
        foreach (var cau in items)
        {
            var traLoi = sheets.Select(s => s.ByItem.TryGetValue(cau.Id, out var r) ? r : new Answer(null, false, false)).ToList();
            var soDung = traLoi.Count(r => r.Correct);
            var boTrong = traLoi.Count(r => !r.Answered);
            var p = n == 0 ? 0 : (double)soDung / n;

            double? d = null, rpb = null;
            if (duMau && coNhom > 0)
            {
                var dungTren = nhomTren.Count(s => s.ByItem.TryGetValue(cau.Id, out var r) && r.Correct);
                var dungDuoi = nhomDuoi.Count(s => s.ByItem.TryGetValue(cau.Id, out var r) && r.Correct);
                d = Math.Round((double)(dungTren - dungDuoi) / coNhom, 3);
                rpb = PointBiserial(sheets, cau.Id, p, trungBinh, doLech);
            }

            var phuongAn = new List<OptionStat>(cau.Options.Count);
            for (var i = 0; i < cau.Options.Count; i++)
            {
                var chiSo = i;
                var soChon = traLoi.Count(r => r.ChosenIndex == chiSo);
                var tren = nhomTren.Count(s => s.ByItem.TryGetValue(cau.Id, out var r) && r.ChosenIndex == chiSo);
                var duoi = nhomDuoi.Count(s => s.ByItem.TryGetValue(cau.Id, out var r) && r.ChosenIndex == chiSo);
                var tiLe = n == 0 ? 0 : (double)soChon / n;
                var laDapAn = i == cau.CorrectIndex;

                // Phương án nhiễu "đáng ngờ": người GIỎI chọn nó nhiều hơn người yếu, và trong nhóm
                // giỏi nó còn được chọn nhiều hơn cả đáp án. Dấu hiệu kinh điển của đáp án ghi nhầm
                // hoặc câu có hai phương án đúng.
                var dapAnTren = cau.CorrectIndex >= 0
                    ? nhomTren.Count(s => s.ByItem.TryGetValue(cau.Id, out var r) && r.ChosenIndex == cau.CorrectIndex)
                    : 0;
                var dangNgo = duMau && !laDapAn && tren > duoi && tren > dapAnTren;

                phuongAn.Add(new OptionStat(i, cau.Options[i], laDapAn, soChon, Math.Round(tiLe, 4), tren, duoi,
                    NonFunctioning: !laDapAn && n > 0 && tiLe < NonFunctioningShare, Suspicious: dangNgo));
            }

            var co = new List<string>();
            if (n > 0 && p > TooEasy) co.Add($"Quá dễ: {Phantram(p)} làm đúng — gần như không phân loại được ai.");
            if (n > 0 && p < TooHard) co.Add($"Quá khó: chỉ {Phantram(p)} làm đúng — kiểm tra lại cách hỏi hoặc đáp án.");
            if (d is double dd)
            {
                if (dd < 0) co.Add("Độ phân biệt ÂM: người điểm cao làm sai nhiều hơn người điểm thấp — thường do sai đáp án.");
                else if (dd < FairDiscrimination) co.Add("Độ phân biệt kém: câu hỏi không tách được người nắm bài với người chưa nắm.");
            }
            if (phuongAn.Any(o => o.Suspicious))
                co.Add("Một phương án nhiễu được nhóm điểm cao chọn nhiều hơn đáp án — xem lại đáp án.");
            var nhieuChet = phuongAn.Count(o => o.NonFunctioning);
            if (duMau && nhieuChet > 0)
                co.Add($"{nhieuChet} phương án nhiễu gần như không ai chọn (dưới {NonFunctioningShare * 100:0}%).");
            if (n > 0 && boTrong > n / 4.0) co.Add($"{boTrong}/{n} người bỏ trống — có thể không đủ thời gian hoặc câu hỏi khó hiểu.");

            ketQua.Add(new ItemStat(cau.Id, n, soDung, boTrong, Math.Round(p, 4), d, rpb, phuongAn, co, VerdictOf(n, p, d, phuongAn)));
        }

        var thapNhat = n == 0 ? 0 : diem.Min();
        var caoNhat = n == 0 ? 0 : diem.Max();
        var tiLeDat = n == 0 ? 0 : Math.Round((double)diem.Count(x => x >= PassMark) / n, 4);
        var thongKe = new ExamStat(n, Math.Round(trungBinh, 2), Math.Round(Median(diem), 2), Math.Round(doLech, 2), thapNhat, caoNhat, Kr20(items, sheets), Histogram(diem), tiLeDat, duMau);

        return new Report(thongKe, ketQua);
    }

    /// <summary>
    /// Kết luận một dòng cho mỗi câu. Thứ tự xét là thứ tự NGHIÊM TRỌNG: D âm hoặc phương án đáng ngờ
    /// thắng mọi thứ khác (câu có thể đang chấm sai cho cả lớp), rồi mới tới quá dễ / quá khó.
    /// </summary>
    public static string VerdictOf(int n, double p, double? d, IReadOnlyList<OptionStat> options)
    {
        if (n == 0) return VerdictUnknown;
        if (d is double dd && dd < 0) return VerdictBad;
        if (options.Any(o => o.Suspicious)) return VerdictBad;
        if (d == null) return p > TooEasy || p < TooHard ? VerdictReview : VerdictUnknown;
        if (d.Value < FairDiscrimination || p > TooEasy || p < TooHard) return VerdictReview;
        return d.Value >= GoodDiscrimination ? VerdictGood : VerdictReview;
    }

    /// <summary>Tương quan điểm–nhị phân giữa "đúng câu này" và điểm cả bài. Null khi không tính được (ai cũng đúng / ai cũng sai / mọi người cùng điểm).</summary>
    public static double? PointBiserial(IReadOnlyList<Sheet> sheets, Guid itemId, double p, double mean, double stdDev)
    {
        if (sheets.Count == 0 || stdDev <= 1e-9 || p <= 0 || p >= 1) return null;

        double tongDung = 0, tongSai = 0;
        int soDung = 0, soSai = 0;
        foreach (var s in sheets)
        {
            var dung = s.ByItem.TryGetValue(itemId, out var r) && r.Correct;
            if (dung) { tongDung += s.Score; soDung++; }
            else { tongSai += s.Score; soSai++; }
        }
        if (soDung == 0 || soSai == 0) return null;

        var m1 = tongDung / soDung;
        var m0 = tongSai / soSai;
        return Math.Round((m1 - m0) / stdDev * Math.Sqrt(p * (1 - p)), 3);
    }

    /// <summary>
    /// Độ tin cậy KR-20 của cả đề, tính trên SỐ CÂU ĐÚNG (mỗi câu 0/1). Null khi đề dưới 2 câu, dưới
    /// <see cref="MinForDiscrimination"/> bài, hoặc mọi người cùng số câu đúng (phương sai 0).
    /// </summary>
    public static double? Kr20(IReadOnlyList<ItemKey> items, IReadOnlyList<Sheet> sheets)
    {
        var k = items.Count;
        var n = sheets.Count;
        if (k < 2 || n < MinForDiscrimination) return null;

        var soCauDung = sheets.Select(s => (double)items.Count(c => s.ByItem.TryGetValue(c.Id, out var r) && r.Correct)).ToList();
        var doLech = PopulationStdDev(soCauDung);
        var phuongSai = doLech * doLech;
        if (phuongSai <= 1e-9) return null;

        double tongPq = 0;
        foreach (var cau in items)
        {
            var p = (double)sheets.Count(s => s.ByItem.TryGetValue(cau.Id, out var r) && r.Correct) / n;
            tongPq += p * (1 - p);
        }
        return Math.Round((double)k / (k - 1) * (1 - tongPq / phuongSai), 3);
    }

    public static string Kr20Label(double? kr20) => kr20 switch
    {
        null     => "Chưa tính được",
        >= 0.80  => "Tin cậy cao",
        >= 0.70  => "Chấp nhận được",
        >= 0.50  => "Thấp — nên xem lại các câu bị gắn cờ",
        _        => "Rất thấp — điểm phản ánh may rủi nhiều hơn năng lực"
    };

    public static double Median(IReadOnlyList<double> values)
    {
        if (values.Count == 0) return 0;
        var s = values.OrderBy(v => v).ToList();
        var giua = s.Count / 2;
        return s.Count % 2 == 1 ? s[giua] : (s[giua - 1] + s[giua]) / 2.0;
    }

    /// <summary>Độ lệch chuẩn TỔNG THỂ (chia n): lớp thi là toàn bộ đối tượng đang xét, không phải mẫu của một tổng thể lớn hơn.</summary>
    public static double PopulationStdDev(IReadOnlyList<double> values)
    {
        if (values.Count == 0) return 0;
        var tb = values.Average();
        return Math.Sqrt(values.Sum(v => (v - tb) * (v - tb)) / values.Count);
    }

    /// <summary>Phổ điểm 10 cột: [0,1) [1,2) … [9,10]. Điểm 10 rơi vào cột cuối.</summary>
    public static int[] Histogram(IReadOnlyList<double> scores)
    {
        var cot = new int[HistogramBins];
        foreach (var x in scores)
        {
            if (!double.IsFinite(x)) continue;   // NaN qua Math.Clamp vẫn là NaN ⇒ ép kiểu ra chỉ số rác
            var i = (int)Math.Floor(Math.Clamp(x, 0, ExamGrading.Scale));
            cot[Math.Min(HistogramBins - 1, i)]++;
        }
        return cot;
    }

    private static string Phantram(double tiLe) => (tiLe * 100).ToString("0", System.Globalization.CultureInfo.InvariantCulture) + "%";
}
