using System.Text.Json;
using Zenith.Application.Features.Admin;

namespace Zenith.Application.Features.Evaluation;

/// <summary>
/// 🆕 (2026-10-07, đợt 23) Kết quả một lượt đánh giá RAG — thứ được lưu vào EvalRun.ResultJson,
/// vẽ lên /admin/eval và xuất ra CSV.
///
/// Lưu NGUYÊN danh sách đoạn trả về của từng câu dưới từng cấu hình, không chỉ con số tổng:
/// bảng tổng nói "lai hơn vector 12 điểm", còn danh sách từng câu mới cho thấy 12 điểm đó đến
/// từ loại câu hỏi nào — phần đáng viết nhất trong chương thực nghiệm.
/// </summary>
public static class RagEvalReport
{
    public sealed class QuestionRow
    {
        public string Question { get; set; } = "";
        public int Expected { get; set; }
        public List<int> Vector { get; set; } = new();
        public List<int> Hybrid { get; set; } = new();
        public List<int> Rerank { get; set; } = new();
        public int VectorMs { get; set; }
        public int HybridMs { get; set; }
        public int RerankMs { get; set; }
        /// <summary>false ⇒ không xin được lượt xếp hạng lại; câu này bị loại khỏi cột thứ ba.</summary>
        public bool RerankRan { get; set; }
        /// <summary>false ⇒ không embed được câu hỏi; câu này bị loại khỏi cả ba cột.</summary>
        public bool Usable { get; set; } = true;
    }

    public sealed class Report
    {
        public List<QuestionRow> Questions { get; set; } = new();
        public RagEvalMetrics.Summary Vector { get; set; } = RagEvalMetrics.Summarize(Array.Empty<RagEvalMetrics.Outcome>());
        public RagEvalMetrics.Summary Hybrid { get; set; } = RagEvalMetrics.Summarize(Array.Empty<RagEvalMetrics.Outcome>());
        public RagEvalMetrics.Summary Rerank { get; set; } = RagEvalMetrics.Summarize(Array.Empty<RagEvalMetrics.Outcome>());
        /// <summary>Số câu bị loại vì không embed được (lỗi mạng / hết hạn mức).</summary>
        public int Skipped { get; set; }
        /// <summary>Số câu không xếp hạng lại được dù đã chờ.</summary>
        public int RerankSkipped { get; set; }
        public bool RerankEnabled { get; set; }
    }

    /// <summary>
    /// Dựng báo cáo từ các dòng thô. Hàm thuần: mọi quyết định "câu nào được tính vào cột nào"
    /// nằm ở đây chứ không rải trong job, để test được mà không cần Qdrant hay Cohere.
    ///
    /// Luật loại trừ, cố ý chặt: một câu KHÔNG embed được thì loại khỏi CẢ BA cột (không phải
    /// chỉ cột vector). Nếu vẫn tính nó cho cột "lai" — lúc đó chỉ còn nhánh từ khoá chạy — thì
    /// ba cột được đo trên ba tập câu hỏi khác nhau và phép so sánh mất nghĩa.
    /// </summary>
    public static Report Build(IReadOnlyList<QuestionRow> rows, bool rerankEnabled)
    {
        var dungDuoc = rows.Where(r => r.Usable).ToList();
        var coRerank = dungDuoc.Where(r => r.RerankRan).ToList();

        return new Report
        {
            Questions     = rows.ToList(),
            Vector        = RagEvalMetrics.Summarize(dungDuoc.Select(r => new RagEvalMetrics.Outcome(r.Expected, r.Vector, r.VectorMs)).ToList()),
            Hybrid        = RagEvalMetrics.Summarize(dungDuoc.Select(r => new RagEvalMetrics.Outcome(r.Expected, r.Hybrid, r.HybridMs)).ToList()),
            Rerank        = RagEvalMetrics.Summarize(coRerank.Select(r => new RagEvalMetrics.Outcome(r.Expected, r.Rerank, r.RerankMs)).ToList()),
            Skipped       = rows.Count - dungDuoc.Count,
            RerankSkipped = dungDuoc.Count - coRerank.Count,
            RerankEnabled = rerankEnabled
        };
    }

    private static readonly JsonSerializerOptions _json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    public static string Serialize(Report report) => JsonSerializer.Serialize(report, _json);

    /// <summary>null khi chuỗi rỗng hoặc hỏng — trang quản trị coi như "chưa có kết quả".</summary>
    public static Report? Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try { return JsonSerializer.Deserialize<Report>(json, _json); }
        catch (JsonException) { return null; }
    }

    private static string Pct(double v) => (v * 100).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);
    private static string Num(double v) => v.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>CSV hai phần: bảng tổng ba cấu hình, rồi từng câu hỏi. Dán thẳng vào Excel được.</summary>
    public static string ToCsv(Report r)
    {
        var dong = new List<IEnumerable<string?>>();
        void Tong(string ten, RagEvalMetrics.Summary s) => dong.Add(new[]
        {
            ten, s.Count.ToString(), Pct(s.RecallAt1), Pct(s.RecallAt3), Pct(s.RecallAt5), Num(s.Mrr),
            Pct(s.LenientRecallAt5), Num(s.LenientMrr), s.LatencyP50Ms.ToString(), s.LatencyP95Ms.ToString()
        });
        Tong(RagEvalMetrics.ModeLabel(RagEvalMetrics.Mode.VectorOnly), r.Vector);
        Tong(RagEvalMetrics.ModeLabel(RagEvalMetrics.Mode.Hybrid), r.Hybrid);
        Tong(RagEvalMetrics.ModeLabel(RagEvalMetrics.Mode.HybridRerank), r.Rerank);

        var phan1 = CsvBuilder.Build(
            new[] { "Cấu hình", "Số câu", "Recall@1 (%)", "Recall@3 (%)", "Recall@5 (%)", "MRR", "Recall@5 nới lỏng (%)", "MRR nới lỏng", "Trễ p50 (ms)", "Trễ p95 (ms)" },
            dong);

        static string Ds(List<int> ds) => string.Join(" ", ds);
        var phan2 = CsvBuilder.Build(
            new[] { "Câu hỏi", "Đoạn đúng", "Vector trả về", "Hạng", "Lai trả về", "Hạng", "Xếp hạng lại trả về", "Hạng", "Ghi chú" },
            r.Questions.Select(q => (IEnumerable<string?>)new[]
            {
                q.Question, q.Expected.ToString(),
                Ds(q.Vector), RagEvalMetrics.RankOf(q.Vector, q.Expected).ToString(),
                Ds(q.Hybrid), RagEvalMetrics.RankOf(q.Hybrid, q.Expected).ToString(),
                Ds(q.Rerank), q.RerankRan ? RagEvalMetrics.RankOf(q.Rerank, q.Expected).ToString() : "",
                !q.Usable ? "Bỏ qua: không embed được câu hỏi" : !q.RerankRan ? "Không xếp hạng lại được" : ""
            }));

        return phan1 + "\r\n" + phan2;
    }
}
