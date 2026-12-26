using Zenith.Domain.Enums;

namespace Zenith.Application.Features.Analysis;

/// <summary>
/// 🆕 (2026-10-26, đợt 29) LUẬT CỦA VÒNG CHỮA ĐIỂM YẾU — thuần, có test. Bảng WeaknessCases chỉ GHI trạng thái;
/// mọi quyết định "chuyển sang đâu, khi nào kiểm lại, đã đủ chưa" nằm ở đây.
///
/// ━━ VÌ SAO CẦN MỘT VÒNG, KHÔNG PHẢI MỘT BÀI QUIZ ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// August (25/10): "yếu chủ đề này thì làm đi làm lại cùng bộ câu thì cũng sẽ đạt điểm cao thôi, đâu có khắc phục
/// hoàn toàn". Đúng: làm lại cùng câu đo TRÍ NHỚ ĐÁP ÁN, không đo hiểu. Bốn chốt chặn, mỗi chốt có lý do:
///   1. KIỂM BẰNG CÂU MỚI — câu lấy từ kho riêng của ca, mỗi câu chỉ hỏi MỘT lần. Không thể thuộc đáp án trước.
///   2. ĐỔI DẠNG + NÂNG MỨC — lượt kiểm đầu đòi ≥ 2 dạng câu đúng và ≥ 1 câu mức Vận dụng đúng: nhận ra một định
///      nghĩa trong 4 phương án chưa chứng minh được là dùng được nó trong một tình huống.
///   3. TỰ GIẢI THÍCH (với Chưa nắm / Hiểu nhầm — August chốt) — viết lại ý bằng lời mình trước khi kiểm; hai loại
///      này là lỗi HIỂU, và lỗi hiểu lộ ra khi phải diễn đạt (hiệu ứng tự giải thích, Chi et al. 1994).
///   4. KIỂM TRỄ 1 · 3 · 7 NGÀY — đúng ngay sau khi vừa học là trí nhớ ngắn hạn; chỉ qua cả ba lần kiểm giãn cách
///      (Cepeda et al. 2006) mới công nhận "đã vững". Trượt lần nào ⇒ quay lại "đang chữa", giảng lại cách khác.
/// Sau khi đã vững, nếu quiz thường lại sai chủ đề đó (≥ 2 trong 3 lần gần nhất) ⇒ "tái phát", mở lại ca —
/// không âm thầm coi như đã khỏi.
/// </summary>
public static class RemediationPolicy
{
    public enum Stage { PhatHien = 0, DangChua = 1, DatTam = 2, DaVung = 3, TaiPhat = 4 }

    public const int InitialCheckSize = 5;
    public const int InitialPassCorrect = 4;      // ≥ 4/5 câu mới
    public const int DelayedCheckSize = 3;
    public const int DelayedPassCorrect = 2;      // ≥ 2/3 câu mới mỗi lần kiểm trễ
    public static readonly int[] DelayDays = { 1, 3, 7 };
    public const int PoolTarget = 14;             // 5 + 3 × 3 — đủ cho một vòng không phải sinh thêm
    public const int ExplanationPassScore = 60;
    public const int VanDung = 3;                 // Question.CognitiveLevel của mức Vận dụng

    public static string Label(Stage s) => s switch
    {
        Stage.PhatHien => "Phát hiện", Stage.DangChua => "Đang chữa", Stage.DatTam => "Đạt tạm",
        Stage.DaVung => "Đã vững", _ => "Tái phát",
    };

    /// <summary>Thanh tiến trình 4 nấc: Phát hiện(0) → Đang chữa(1) → Đạt tạm(2) → Đã vững(3). Tái phát hiện như Đang chữa.</summary>
    public static int Step(Stage s) => s switch { Stage.DaVung => 3, Stage.DatTam => 2, Stage.PhatHien => 0, _ => 1 };

    public static bool IsOpen(Stage s) => s != Stage.DaVung;

    /// <summary>Bắt buộc tự giải thích trước lượt kiểm đầu (August chốt: chỉ với hai yếu tố là lỗi HIỂU).</summary>
    public static bool NeedsExplanation(WeaknessDiagnosis.Factor f)
        => f is WeaknessDiagnosis.Factor.ChuaNam or WeaknessDiagnosis.Factor.HieuNham;

    // ── Chọn câu cho một lượt kiểm ────────────────────────────────────────────────────────────────

    public sealed record PoolItem(Guid Id, QuestionType Type, int Level, bool Seen);

    /// <summary>
    /// Chọn câu CHƯA GẶP. Lượt đầu (<paramref name="initial"/>): cố đưa vào ≥ 1 câu Vận dụng và ≥ 2 dạng câu (để tiêu
    /// chí đạt có thể đạt được); sau đó ưu tiên mức cao. Tất định: cùng kho cho cùng lựa chọn.
    /// </summary>
    public static List<Guid> PickCheck(IReadOnlyList<PoolItem>? pool, bool initial)
    {
        var chua = (pool ?? Array.Empty<PoolItem>()).Where(p => !p.Seen).OrderByDescending(p => p.Level).ThenBy(p => p.Id).ToList();
        var can = initial ? InitialCheckSize : DelayedCheckSize;
        var chon = new List<PoolItem>();
        if (initial)
        {
            if (chua.FirstOrDefault(p => p.Level >= VanDung) is { } vd) chon.Add(vd);
        }
        // Lần lượt lấy mỗi dạng một câu trước (đa dạng dạng câu), rồi mới lấp đầy.
        foreach (var dang in chua.Select(p => p.Type).Distinct())
            if (chon.Count < can && chua.FirstOrDefault(p => p.Type == dang && !chon.Contains(p)) is { } c) chon.Add(c);
        foreach (var p in chua)
            if (chon.Count < can && !chon.Contains(p)) chon.Add(p);
        return chon.Select(p => p.Id).ToList();
    }

    // ── Kết quả một lượt kiểm ─────────────────────────────────────────────────────────────────────

    public sealed record ItemResult(Guid Id, QuestionType Type, int Level, bool Correct);

    public sealed record Outcome(Stage Stage, int CheckRound, DateTime? NextCheckAt, bool Passed, string Title, string Message, bool Reteach);

    /// <summary>
    /// Đánh giá lượt kiểm ĐẦU (ngay sau khi chữa). <paramref name="askedLevel3"/> / <paramref name="askedTwoTypes"/>: LƯỢT NÀY có
    /// câu Vận dụng / có hai dạng câu không — chỉ đòi những gì người học thật sự được hỏi (🔧 đợt 63, trước là "cả kho có không").
    /// </summary>
    public static Outcome AfterInitialCheck(IReadOnlyList<ItemResult> r, DateTime nowUtc, bool askedLevel3, bool askedTwoTypes)
    {
        var dung = r.Count(x => x.Correct);
        var dangDung = r.Where(x => x.Correct).Select(x => x.Type).Distinct().Count();
        var vdDung = r.Any(x => x.Correct && x.Level >= VanDung);
        var duCau = dung >= Math.Min(InitialPassCorrect, r.Count);
        var duDang = !askedTwoTypes || dangDung >= 2;
        var duMuc = !askedLevel3 || vdDung;

        if (r.Count > 0 && duCau && duDang && duMuc)
            return new Outcome(Stage.DatTam, 0, nowUtc.AddDays(DelayDays[0]), true, $"Đạt tạm — {dung}/{r.Count} câu mới",
                $"Qua được câu mới ở {dangDung} dạng{(vdDung ? ", có câu vận dụng" : "")}. Ngày mai kiểm lại 3 câu khác — qua đủ 3 lần (1 · 3 · 7 ngày) mới tính là đã vững.", false);

        var thieu = new List<string>();
        if (!duCau) thieu.Add($"mới đúng {dung}/{r.Count} câu (cần {Math.Min(InitialPassCorrect, r.Count)})");
        if (!duDang) thieu.Add("chưa đúng được ở 2 dạng câu khác nhau");
        if (!duMuc) thieu.Add("chưa làm đúng câu vận dụng");
        return new Outcome(Stage.DangChua, 0, null, false, "Chưa đạt — mình giảng lại theo cách khác",
            "Lần này " + string.Join(", ", thieu) + ". Đọc lại phần giảng (cách khác) rồi kiểm bằng câu mới.", true);
    }

    /// <summary>Đánh giá một lượt kiểm TRỄ (<paramref name="round"/> = số lần kiểm trễ đã qua TRƯỚC lượt này).</summary>
    public static Outcome AfterDelayedCheck(int round, IReadOnlyList<ItemResult> r, DateTime nowUtc)
    {
        var dung = r.Count(x => x.Correct);
        var can = Math.Min(DelayedPassCorrect, r.Count);
        if (r.Count > 0 && dung >= can)
        {
            var moi = round + 1;
            if (moi >= DelayDays.Length)
                return new Outcome(Stage.DaVung, moi, null, true, "Đã vững 🎉",
                    $"Qua cả 3 lần kiểm lại (sau 1 · 3 · 7 ngày) bằng câu mới. Điểm yếu này đã được khắc phục bền.", false);
            return new Outcome(Stage.DatTam, moi, nowUtc.AddDays(DelayDays[moi]), true, $"Qua lần kiểm {moi}/3",
                $"Đúng {dung}/{r.Count} câu mới. Lần kiểm tiếp theo sau {DelayDays[moi]} ngày.", false);
        }
        return new Outcome(Stage.DangChua, 0, null, false, "Kiến thức đã phai — chữa lại",
            $"Mới đúng {dung}/{r.Count} câu sau {DelayDays[Math.Clamp(round, 0, DelayDays.Length - 1)]} ngày. Ôn lại phần giảng rồi kiểm bằng câu mới; vòng kiểm trễ bắt đầu lại từ đầu.", true);
    }

    /// <summary>Lượt kiểm trễ đến hạn? (Ca ở trạng thái Đạt tạm và đã tới giờ hẹn.)</summary>
    public static bool IsDue(Stage s, DateTime? nextCheckAt, DateTime nowUtc)
        => s == Stage.DatTam && nextCheckAt is DateTime t && t <= nowUtc;

    /// <summary>
    /// "Thuộc đáp án, chưa hiểu": trên CÂU CŨ (quiz thường) của chủ đề đúng ≥ 80%, nhưng trên CÂU MỚI cùng ý chỉ
    /// đúng ≤ 50%. Cần đủ ≥ 3 câu mỗi bên mới kết luận.
    /// </summary>
    public static bool IsRote(int oldCorrect, int oldTotal, int newCorrect, int newTotal)
        => oldTotal >= 3 && newTotal >= 3 && oldCorrect >= 0.8 * oldTotal && newCorrect <= 0.5 * newTotal;

    /// <summary>Đã vững mà quiz thường sau đó sai ≥ 2 trong 3 lần gần nhất của chủ đề ⇒ tái phát.</summary>
    public static bool ShouldRelapse(IReadOnlyList<bool>? answersAfterMasteredOldestFirst)
    {
        if (answersAfterMasteredOldestFirst is null || answersAfterMasteredOldestFirst.Count < 3) return false;
        return answersAfterMasteredOldestFirst.TakeLast(3).Count(c => !c) >= 2;
    }

    /// <summary>Tỉ lệ khắc phục BỀN: số ca đã vững / số ca đã đi hết vòng hoặc đã từng trượt kiểm trễ. Null nếu chưa có ca nào kết thúc.</summary>
    public static double? DurableRate(int mastered, int relapsedOrFailedDelayed)
        => mastered + relapsedOrFailedDelayed == 0 ? null : Math.Round(100.0 * mastered / (mastered + relapsedOrFailedDelayed), 0);
}
