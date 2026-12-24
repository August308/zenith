using Zenith.Application.Features.Quizzes;
using Zenith.Domain.Entities;

namespace Zenith.Application.Features.Analysis;

/// <summary>
/// 🆕 (2026-11-30, đợt 46) ĐÁNH GIÁ MÔ HÌNH BẰNG PHÁT LẠI (replay) — đo xem mỗi cách ước lượng mức nắm DỰ ĐOÁN đúng
/// đến đâu câu trả lời TIẾP THEO của chính người học. Hàm thuần.
///
/// ━━ VÌ SAO ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Trước đợt này, mọi khẳng định "cách tính mới tốt hơn" đều là lập luận — không có con số. Một ước lượng mức nắm là một
/// DỰ ĐOÁN: "em này làm đúng câu mới của chủ đề X với xác suất p". Dữ liệu thật trả lời được câu đó: phát lại lịch sử theo
/// thời gian, ở mỗi lượt chỉ dùng những gì có TRƯỚC lượt đó để dự đoán từng câu gặp lần đầu, rồi so với kết quả thật.
/// Đây đúng là cách các bài báo về knowledge tracing (BKT, DKT, IRT…) so mô hình với nhau.
///
/// ━━ BA MÔ HÌNH ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
///   Cũ (đợt 15–45)  MasteryEstimate trên MỌI lần trả lời trước đó (kể cả lần làm lại vừa xem đáp án).
///   Mới (đợt 46)    MasteryEstimate trên LẦN ĐẦU gặp mỗi câu gốc, kèm sức nặng bằng chứng.
///   IRT (Rasch)     θ ước lượng từ lần đầu gặp, P = c + (1 − c)·σ(θ − b) với b là độ khó câu.
/// Mọi dự đoán đều qua cùng phép "cộng phần đoán trúng": p = c + (1 − c)·m.
///
/// ━━ BỐN ĐỘ ĐO ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
///   AUC      khả năng XẾP HẠNG (câu sẽ đúng được dự đoán cao hơn câu sẽ sai) — 0,5 là đoán mò.
///   LogLoss  phạt nặng dự đoán tự tin mà sai. Càng thấp càng tốt.
///   Brier    sai số bình phương của xác suất. Càng thấp càng tốt.
///   ECE      độ lệch HIỆU CHUẨN: nói 70% thì có đúng khoảng 70% không (10 ngăn). Càng thấp càng tốt.
/// Chỉ dự đoán câu mà chủ đề ĐÃ có ít nhất một câu trả lời trước đó — câu khởi đầu lạnh thì mọi mô hình như nhau.
///
/// Dự đoán dùng đúng ƯỚC LƯỢNG ĐIỂM mà giao diện hiển thị (đánh giá thứ người học nhìn thấy). Đã thử thay bằng tâm khoảng
/// tin cậy (co về giữa khi ít dữ liệu) trên lớp mô phỏng: LogLoss 0,83 → 0,52 và AUC 0,79 → 0,81 vì hết các dự đoán
/// 100% sau 3/3 câu, nhưng ECE 0,05 → 0,09 (co quá tay) — chưa đổi, ghi ở BAN-GIAO 6zc làm hướng phát triển.
/// </summary>
public static class ModelEvaluation
{
    public enum Model { Cu = 0, Moi = 1, Irt = 2 }

    public static string Label(Model m) => m switch
    {
        Model.Cu => "Cũ (mọi lần trả lời)",
        Model.Moi => "Mới (lần đầu gặp + sức nặng)",
        _ => "IRT (Rasch)",
    };

    public readonly record struct Prediction(double P, bool Y);

    public sealed record Bin(double Lo, double Hi, int N, double MeanPredicted, double Observed);

    public sealed record Metrics(Model Model, int N, double Auc, double LogLoss, double Brier, double Ece, IReadOnlyList<Bin> Calibration)
    {
        public string Name => Label(Model);
    }

    public sealed record Report(IReadOnlyList<Metrics> Models, int Learners, int Predictions)
    {
        public static readonly Report Empty = new(Array.Empty<Metrics>(), 0, 0);
        public Metrics? Of(Model m) => Models.FirstOrDefault(x => x.Model == m);
    }

    /// <summary>Đánh giá trên nhiều người học (mỗi phần tử là lượt làm bài của MỘT người, thứ tự bất kỳ).</summary>
    public static Report Evaluate(IEnumerable<IReadOnlyList<QuizAttempt>> perLearner)
    {
        var tat = Enum.GetValues<Model>().ToDictionary(m => m, _ => new List<Prediction>());
        var soNguoi = 0;
        foreach (var luot in perLearner)
        {
            if (luot is null || luot.Count == 0) continue;
            var truoc = tat[Model.Cu].Count;
            Replay(LearningEvidence.Build(luot), tat);
            if (tat[Model.Cu].Count > truoc) soNguoi++;
        }
        var ds = tat.Select(kv => Score(kv.Key, kv.Value)).ToList();
        return new Report(ds, soNguoi, tat[Model.Cu].Count);
    }

    /// <summary>Phát lại một người học, thêm dự đoán của từng mô hình vào <paramref name="sink"/>.</summary>
    public static void Replay(LearningEvidence.Set set, IDictionary<Model, List<Prediction>> sink)
    {
        var theoLuot = set.Items.GroupBy(i => i.AttemptId)
            .Select(g => (At: g.Max(i => i.AtUtc), Items: g.ToList()))
            .OrderBy(x => x.At).ToList();

        var moi = new Dictionary<string, List<LearningEvidence.Item>>(StringComparer.Ordinal);   // mọi lần trả lời trước
        foreach (var (at, items) in theoLuot)
        {
            // Trạng thái của từng chủ đề TRƯỚC lượt này — tính một lần cho mỗi chủ đề có mặt trong lượt.
            var trangThai = new Dictionary<string, (double Cu, double Moi, double Theta)>(StringComparer.Ordinal);
            foreach (var t in items.Select(i => i.Topic).Distinct(StringComparer.Ordinal))
            {
                if (!moi.TryGetValue(t, out var cu) || cu.Count == 0) continue;
                var eCu = MasteryEstimate.For(cu.Select(i => new MasteryEstimate.Response(i.Correct, Math.Max(0, (at - i.AtUtc).TotalDays), i.Chance)).ToList());
                var dau = cu.Where(i => i.IsFirstExposure).ToList();
                var eMoi = MasteryEstimate.For(dau.Select(i => new MasteryEstimate.Response(i.Correct, Math.Max(0, (at - i.AtUtc).TotalDays), i.Chance, i.EvidenceWeight)).ToList());
                var theta = AbilityEstimator.EstimateWithError(dau.Select(i => new AbilityEstimator.Response(i.Difficulty, i.Correct)).ToList()).Theta;
                trangThai[t] = (eCu.Count > 0 ? eCu.Adjusted / 100 : 0.5, eMoi.Count > 0 ? eMoi.Adjusted / 100 : 0.5, theta);
            }

            foreach (var i in items.Where(i => i.IsFirstExposure))
            {
                if (!trangThai.TryGetValue(i.Topic, out var s)) continue;
                var c = Math.Clamp(i.Chance, 0, 0.9);
                sink[Model.Cu].Add(new Prediction(c + (1 - c) * s.Cu, i.Correct));
                sink[Model.Moi].Add(new Prediction(c + (1 - c) * s.Moi, i.Correct));
                sink[Model.Irt].Add(new Prediction(c + (1 - c) * ItemCalibration.Probability(s.Theta, i.Difficulty), i.Correct));
            }

            foreach (var i in items)
            {
                if (!moi.TryGetValue(i.Topic, out var ds)) moi[i.Topic] = ds = new List<LearningEvidence.Item>();
                ds.Add(i);
            }
        }
    }

    public static Metrics Score(Model model, IReadOnlyList<Prediction> ps)
    {
        var (ece, bins) = Calibration(ps);
        return new Metrics(model, ps.Count, Math.Round(Auc(ps), 3), Math.Round(LogLoss(ps), 3), Math.Round(Brier(ps), 3), Math.Round(ece, 3), bins);
    }

    /// <summary>AUC theo Mann–Whitney (thứ hạng trung bình cho giá trị bằng nhau). Thiếu một trong hai lớp ⇒ 0,5.</summary>
    public static double Auc(IReadOnlyList<Prediction> ps)
    {
        var duong = ps.Count(p => p.Y);
        var am = ps.Count - duong;
        if (duong == 0 || am == 0) return 0.5;
        var xep = ps.Select((p, i) => (p.P, p.Y, i)).OrderBy(x => x.P).ToList();
        var hang = new double[xep.Count];
        for (var i = 0; i < xep.Count;)
        {
            var j = i;
            while (j + 1 < xep.Count && xep[j + 1].P == xep[i].P) j++;
            var tb = (i + j) / 2.0 + 1;
            for (var k = i; k <= j; k++) hang[k] = tb;
            i = j + 1;
        }
        var tongHangDuong = xep.Select((x, k) => x.Y ? hang[k] : 0).Sum();
        return (tongHangDuong - (double)duong * (duong + 1) / 2.0) / ((double)duong * am);   // ép double TRƯỚC khi nhân: int tràn từ 46.341 câu đúng
    }

    public static double LogLoss(IReadOnlyList<Prediction> ps)
    {
        if (ps.Count == 0) return 0;
        const double eps = 1e-6;
        return -ps.Average(p => { var q = Math.Clamp(p.P, eps, 1 - eps); return p.Y ? Math.Log(q) : Math.Log(1 - q); });
    }

    public static double Brier(IReadOnlyList<Prediction> ps)
        => ps.Count == 0 ? 0 : ps.Average(p => (p.P - (p.Y ? 1 : 0)) * (p.P - (p.Y ? 1 : 0)));

    /// <summary>Độ lệch hiệu chuẩn kỳ vọng (ECE) trên <paramref name="bins"/> ngăn đều, kèm số liệu từng ngăn để vẽ.</summary>
    public static (double Ece, List<Bin> Bins) Calibration(IReadOnlyList<Prediction> ps, int bins = 10)
    {
        var ds = new List<Bin>();
        if (ps.Count == 0) return (0, ds);
        double ece = 0;
        for (var b = 0; b < bins; b++)
        {
            double lo = (double)b / bins, hi = (double)(b + 1) / bins;
            var ngan = ps.Where(p => p.P >= lo && (b == bins - 1 ? p.P <= hi : p.P < hi)).ToList();
            if (ngan.Count == 0) continue;
            var duDoan = ngan.Average(p => p.P);
            var thuc = ngan.Average(p => p.Y ? 1.0 : 0.0);
            ece += (double)ngan.Count / ps.Count * Math.Abs(duDoan - thuc);
            ds.Add(new Bin(lo, hi, ngan.Count, Math.Round(duDoan, 3), Math.Round(thuc, 3)));
        }
        return (ece, ds);
    }
}
