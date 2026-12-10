using Zenith.Application.Common.DTOs.Analysis;

namespace Zenith.Application.Features.Analysis;

/// <summary>
/// 🆕 (2026-11-30, đợt 46) MỘT VIỆC NÊN LÀM NGAY — chọn đúng một hành động từ toàn bộ trang Phân tích. Hàm thuần.
///
/// ━━ VÌ SAO ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Trang Phân tích có ba danh sách việc cùng lúc: "Nên chữa trước" (hồ sơ), "Việc nên làm tiếp theo" (kế hoạch ôn) và
/// hai gợi ý của báo cáo. Ba danh sách đúng cả, nhưng người mở trang lúc 10 giờ tối cần MỘT câu trả lời cho "giờ làm gì",
/// không phải mười hai lựa chọn. Hàm này xếp theo một thứ tự cố định có lý do:
///   1. Lượt kiểm lại ĐẾN HẠN — lịch 1 · 3 · 7 ngày chỉ có giá trị nếu làm đúng hạn; trễ là mất phép đo trí nhớ.
///   2. Ca đang chữa dở — đã giảng mà chưa kiểm thì công giảng phí.
///   3. Chủ đề yếu có TÁC ĐỘNG lớn nhất tới điểm dự báo (ExamForecast) — không chỉ "điểm thấp nhất".
///   4. Chủ đề từng vững sắp quên (FSRS) — ôn trước khi quên rẻ hơn học lại.
///   5. Chủ đề "chưa chắc" — vài câu mới là chốt được.
///   6. Không có gì gấp — học tiếp phần mới.
/// Đoán bừa không phải một "việc" mà là một lưu ý đi kèm bất kỳ việc nào (<see cref="Choice.Caution"/>).
/// </summary>
public static class NextBestAction
{
    public enum Kind { KiemLai = 0, TiepTucChua = 1, ChuaDiemYeu = 2, OnChongQuen = 3, XacNhan = 4, HocTiep = 5 }

    /// <summary>Ca chữa rút gọn (để hàm thuần không phụ thuộc entity).</summary>
    /// <param name="NextCheckAt">🆕 (đợt 51) Hẹn kiểm lại (UTC) của ca "Đạt tạm" — để nói rõ đang chờ tới khi nào.</param>
    public sealed record CaseRef(Guid Id, string Topic, bool Due, bool Open, DateTime? NextCheckAt = null);

    /// <summary>
    /// Việc được chọn. Đúng MỘT trong ba đích: <see cref="Href"/> (liên kết), <see cref="OpenCaseTopic"/> (POST mở ca chữa),
    /// <see cref="PracticeTopic"/> (POST sinh bài ôn — <see cref="AsFlashcards"/>).
    /// </summary>
    public sealed record Choice(Kind Kind, string Title, string Reason, string Button,
        string? Href = null, string? OpenCaseTopic = null, string? PracticeTopic = null, bool AsFlashcards = false,
        Guid? DocumentId = null, string? Caution = null);

    public static Choice Choose(
        WeaknessReportDto? report,
        IReadOnlyList<WeaknessDiagnosis.TopicDiagnosis>? diagnoses,
        IReadOnlyList<CaseRef>? cases)
    {
        var ds = diagnoses ?? Array.Empty<WeaknessDiagnosis.TopicDiagnosis>();
        var ca = cases ?? Array.Empty<CaseRef>();
        var luuY = report?.Guessing is { LooksLikeGuessing: true } g
            ? $"Lưu ý: {g.RapidAnswers} câu gần đây bạn chọn nhanh hơn cả thời gian đọc đề và chỉ đúng {g.RapidCorrect}/{g.RapidAnswers}. Đọc hết đề trước khi chọn — kết quả mới phản ánh đúng bạn."
            : null;

        var denHan = ca.Where(c => c.Due).ToList();
        if (denHan.Count > 0)
            return new Choice(Kind.KiemLai,
                denHan.Count == 1 ? $"Kiểm lại «{denHan[0].Topic}»" : $"Kiểm lại {denHan.Count} chủ đề đến hạn",
                "Lượt kiểm lại bằng câu MỚI đã đến hạn. Làm đúng hạn mới đo được bạn còn nhớ thật hay không — trễ thì phép đo mất giá trị.",
                "Kiểm lại ngay", Href: denHan.Count == 1 ? $"/tutor/case/{denHan[0].Id}" : "/tutor/due", Caution: luuY);

        var dangChua = ca.FirstOrDefault(c => c.Open);
        if (dangChua is not null)
            return new Choice(Kind.TiepTucChua, $"Tiếp tục chữa «{dangChua.Topic}»",
                "Ca chữa này đang dở. Đi hết vòng (giảng → tự giải thích → kiểm bằng câu mới) thì kết quả mới bền.",
                "Tiếp tục", Href: $"/tutor/case/{dangChua.Id}", Caution: luuY);

        // 🔧 (2026-12-10, đợt 51) Bỏ chủ đề ĐÃ CÓ ca chữa. Ca "Đạt tạm" đang chờ hạn kiểm lại không tính là "đang chữa dở"
        // (đúng — chưa có gì để làm), nhưng trước đây nó rơi xuống nhánh này và trang khuyên "Chữa hiểu nhầm «Truy vấn SQL»"
        // ngay dưới dòng "Đạt tạm — kiểm lại ngày mai" của chính chủ đề đó (bấm thử 10/12). Chủ đề đã có ca thì việc tiếp
        // theo của nó là lượt kiểm lại đúng hạn — chen thêm bài luyện vào lúc này là làm hỏng phép đo trí nhớ của lượt đó.
        bool CoCa(string chuDe) => ca.Any(c => TopicCanonicalizer.SameTopic(c.Topic, chuDe));
        var yeu = ds.Where(d => d.IsWeak && !CoCa(d.Topic)).ToList();
        if (yeu.Count > 0)
        {
            // Tác động: ưu tiên chủ đề mà dự báo điểm nói là "kéo tổng xuống" nhiều nhất; không có thì yếu nhất.
            var tot = report?.Forecast?.BestTopic;
            var chon = yeu.FirstOrDefault(d => tot is not null && TopicCanonicalizer.SameTopic(d.Topic, tot)) ?? yeu[0];
            var f = chon.Primary ?? WeaknessDiagnosis.Factor.ChuaNam;
            var loi = report?.Forecast is { BestTopicGain: > 0.5 } fc && tot is not null && TopicCanonicalizer.SameTopic(chon.Topic, tot)
                ? $" Đưa chủ đề này lên mức vững thì điểm dự báo tăng khoảng {fc.BestTopicGain:0} điểm — nhiều nhất trong các chủ đề."
                : "";
            var bangChung = chon.Factors.FirstOrDefault()?.Evidence;
            return new Choice(Kind.ChuaDiemYeu, $"{WeaknessDiagnosis.Remedy(f)}: «{chon.Topic}»",
                $"Yếu vì {WeaknessDiagnosis.Label(f).ToLowerInvariant()}" + (bangChung is null ? "." : $" — {bangChung}.") + loi,
                WeaknessDiagnosis.Remedy(f), OpenCaseTopic: chon.Topic, DocumentId: chon.DocumentId, Caution: luuY);
        }

        var sapQuen = report?.TopicStats
            .Where(t => t.RetentionPercent is double r && r < GetForgetPercent() && t.TotalQuestions >= 3 && t.AdjustedPercent >= MasteryEstimate.MasteryThreshold)
            .OrderBy(t => t.RetentionPercent).FirstOrDefault();
        if (sapQuen is not null)
            return new Choice(Kind.OnChongQuen, $"Ôn nhanh «{sapQuen.Topic}» trước khi quên",
                $"Bạn đã vững chủ đề này, nhưng mô hình trí nhớ ước bạn chỉ còn nhớ khoảng {sapQuen.RetentionPercent:0}%. Một lượt flashcard ngắn bây giờ giữ được lâu hơn nhiều so với để quên rồi học lại.",
                "Ôn bằng flashcard", PracticeTopic: sapQuen.Topic, AsFlashcards: true, Caution: luuY);

        var chuaChac = report?.TopicStats.Where(t => t.Level == "Chưa chắc" && !CoCa(t.Topic)).OrderBy(t => t.AdjustedPercent).FirstOrDefault();
        if (chuaChac is not null)
            return new Choice(Kind.XacNhan, $"Chốt mức nắm «{chuaChac.Topic}»",
                $"Ước lượng khoảng {chuaChac.AdjustedPercent:0}% nhưng khoảng tin cậy còn rộng ({chuaChac.LowerBound:0}–{chuaChac.UpperBound:0}%). Vài câu MỚI là đủ biết bạn đã vững hay cần ôn.",
                "Làm 5 câu mới", PracticeTopic: chuaChac.Topic, Caution: luuY);

        // 🆕 (đợt 51) Còn ca đang chờ kiểm lại ⇒ nói thẳng là đang chờ tới khi nào, thay vì "các chủ đề đều vững".
        var cho = ca.Where(c => !c.Open && !c.Due).OrderBy(c => c.NextCheckAt ?? DateTime.MaxValue).FirstOrDefault();
        if (cho is not null)
            return new Choice(Kind.HocTiep, $"Chờ kiểm lại «{cho.Topic}»",
                (cho.NextCheckAt is DateTime hen ? $"Lượt kiểm lại tiếp theo: {Zenith.Application.Common.VietnamTime.FromUtc(hen):HH:mm dd/MM}. " : "")
                + "Trong lúc chờ, học tiếp phần mới — làm thêm bài về chủ đề này bây giờ sẽ làm hỏng phép đo trí nhớ của lượt kiểm lại.",
                "Tạo quiz", Href: "/quiz/create", Caution: luuY);

        // 🔧 (2026-12-02, đợt 47) Rút gọn chữ — August: câu không giúp dùng ứng dụng thì bỏ (đọc như văn AI).
        return new Choice(Kind.HocTiep, "Học tiếp phần mới",
            ds.Any(d => d.Enough)
                ? "Các chủ đề đã đo đều vững, chưa có gì sắp quên."
                : "Chưa đủ dữ liệu để chỉ ra điểm yếu. Làm thêm một bài quiz là có số liệu đầu tiên.",
            "Tạo quiz", Href: "/quiz/create", Caution: luuY);
    }

    private static double GetForgetPercent() => Queries.GetWeaknessReportQueryHandler.ForgetRetentionPercent;
}
