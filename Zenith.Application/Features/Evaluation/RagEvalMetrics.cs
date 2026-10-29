using Zenith.Application.Common;

namespace Zenith.Application.Features.Evaluation;

/// <summary>
/// 🆕 (2026-10-07, đợt 23) Các độ đo cho BỘ ĐÁNH GIÁ RAG — hàm thuần, không I/O.
///
/// ━━ VÌ SAO CÓ LỚP NÀY ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Đường truy hồi của Zenith có ba tầng (vector → lai RRF → xếp hạng lại) và mỗi tầng được
/// thêm vào với lời giải thích "tầng này tốt hơn". Nhưng suốt hai mươi hai đợt KHÔNG có con số
/// nào chứng minh điều đó — chính chú thích trong HybridSearch thừa nhận "đồ án không có tập
/// đánh giá gán nhãn". Lớp này cùng RagEvalJob trả lời đúng câu hội đồng sẽ hỏi: thêm tầng thì
/// tìm đúng đoạn nhiều hơn bao nhiêu, và trả giá bằng bao nhiêu mili-giây.
///
/// ━━ BA ĐỘ ĐO, VÀ VÌ SAO LÀ BA CÁI NÀY ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
///  • Recall@k — trong k đoạn đưa vào prompt có ĐOẠN ĐÚNG không. Với RAG đây là độ đo quyết
///    định: đoạn đúng không vào prompt thì mô hình không thể trả lời đúng, có giỏi mấy cũng vậy.
///    Đo ở k = 1, 3, 5 (5 = <see cref="K"/> = số đoạn hệ thống thật sự đưa vào prompt).
///  • MRR (Mean Reciprocal Rank) — trung bình của 1/hạng của đoạn đúng. Phân biệt được "đúng ở
///    vị trí 1" với "đúng ở vị trí 5" mà Recall@5 coi như nhau; xếp hạng lại sinh ra chính là
///    để cải thiện con số này.
///  • Độ trễ p50 / p95 — cái giá của mỗi tầng.
///
/// ━━ "KHỚP NỚI LỎNG" ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Tài liệu được cắt thành đoạn 500 token CHỒNG nhau 50 token, nên câu trả lời nằm ở mép đoạn
/// thì có mặt ở cả hai đoạn kề nhau. Tìm ra đoạn 12 khi nhãn ghi 11 không phải là tìm sai.
/// Báo cáo vì vậy ghi CẢ HAI: khớp chặt (đúng chỉ số) là con số chính, khớp nới lỏng (lệch tối
/// đa một đoạn) là con số phụ — để người đọc tự thấy khoảng chênh thay vì phải tin một bên.
/// </summary>
public static class RagEvalMetrics
{
    /// <summary>Số đoạn hệ thống đưa vào prompt — trùng RagRetrievalService.FinalChunkCount.</summary>
    public const int K = 5;

    /// <summary>Ba cấu hình truy hồi được so với nhau.</summary>
    public enum Mode
    {
        /// <summary>Chỉ tìm theo vector (cách làm trước đợt 01/09).</summary>
        VectorOnly = 0,
        /// <summary>Vector + từ khoá, trộn bằng RRF, không xếp hạng lại.</summary>
        Hybrid = 1,
        /// <summary>Lai rồi xếp hạng lại bằng cross-encoder (cấu hình đang chạy thật).</summary>
        HybridRerank = 2
    }

    public static string ModeLabel(Mode mode) => mode switch
    {
        Mode.VectorOnly   => "Chỉ vector",
        Mode.Hybrid       => "Lai (vector + từ khoá, RRF)",
        Mode.HybridRerank => "Lai + xếp hạng lại",
        _                 => mode.ToString()
    };

    /// <summary>Kết quả của MỘT câu hỏi dưới MỘT cấu hình.</summary>
    /// <param name="Ranked">Chỉ số các đoạn trả về, tốt nhất đứng đầu.</param>
    public sealed record Outcome(int ExpectedChunk, IReadOnlyList<int> Ranked, int LatencyMs);

    /// <summary>Bảng tổng hợp của một cấu hình trên cả bộ câu hỏi.</summary>
    public sealed record Summary(
        int Count,
        double RecallAt1, double RecallAt3, double RecallAt5,
        double Mrr,
        double LenientRecallAt5, double LenientMrr,
        int LatencyP50Ms, int LatencyP95Ms, double LatencyMeanMs);

    /// <summary>
    /// Hạng (đếm từ 1) của đoạn đúng trong danh sách trả về; 0 = không có trong danh sách.
    /// </summary>
    /// <param name="lenient">true ⇒ đoạn kề (lệch đúng một chỉ số) cũng tính là đúng.</param>
    public static int RankOf(IReadOnlyList<int>? ranked, int expected, bool lenient = false)
    {
        if (ranked == null) return 0;
        for (var i = 0; i < ranked.Count; i++)
        {
            var lech = Math.Abs(ranked[i] - expected);
            if (lech == 0 || (lenient && lech == 1)) return i + 1;
        }
        return 0;
    }

    /// <summary>1/hạng; không tìm thấy (hạng 0) hoặc nằm ngoài k thì đóng góp 0.</summary>
    public static double ReciprocalRank(int rank, int k = K)
        => rank <= 0 || rank > k ? 0 : 1.0 / rank;

    public static bool HitAt(int rank, int k) => rank > 0 && rank <= k;

    public static Summary Summarize(IReadOnlyList<Outcome> outcomes)
    {
        if (outcomes == null || outcomes.Count == 0)
            return new Summary(0, 0, 0, 0, 0, 0, 0, 0, 0, 0);

        double n = outcomes.Count;
        var hang     = outcomes.Select(o => RankOf(o.Ranked, o.ExpectedChunk)).ToList();
        var hangLong = outcomes.Select(o => RankOf(o.Ranked, o.ExpectedChunk, lenient: true)).ToList();
        var tre      = outcomes.Select(o => Math.Max(0, o.LatencyMs)).ToList();

        return new Summary(
            Count:            outcomes.Count,
            RecallAt1:        Round(hang.Count(r => HitAt(r, 1)) / n),
            RecallAt3:        Round(hang.Count(r => HitAt(r, 3)) / n),
            RecallAt5:        Round(hang.Count(r => HitAt(r, K)) / n),
            Mrr:              Round(hang.Sum(r => ReciprocalRank(r)) / n),
            LenientRecallAt5: Round(hangLong.Count(r => HitAt(r, K)) / n),
            LenientMrr:       Round(hangLong.Sum(r => ReciprocalRank(r)) / n),
            LatencyP50Ms:     PerfStats.Percentile(tre, 50),
            LatencyP95Ms:     PerfStats.Percentile(tre, 95),
            LatencyMeanMs:    Math.Round(tre.Average(), 1));
    }

    /// <summary>
    /// Số câu hỏi tối thiểu để bảng số còn đáng đọc. Dưới mốc này một câu đúng/sai làm Recall
    /// nhảy hơn 10 điểm phần trăm — trang quản trị vẫn cho chạy nhưng ghi cảnh báo cạnh bảng.
    /// </summary>
    public const int MinQuestionsForStableNumbers = 10;

    private static double Round(double v) => Math.Round(v, 4);
}
