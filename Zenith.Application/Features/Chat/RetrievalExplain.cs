using System.Text.Json;
using System.Text.Json.Serialization;

namespace Zenith.Application.Features.Chat;

/// <summary>
/// 🆕 (2026-09-15, đợt 14) DẤU VẾT TRUY HỒI — "vì sao AI trả lời như vậy".
///
/// ━━ VẤN ĐỀ ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Toàn bộ đường tìm kiếm lai (viết lại câu hỏi → vector → BM25 → trộn RRF → xếp hạng lại)
/// TÍNH ra rất nhiều con số rồi vứt hết: điểm BM25 chỉ dùng để sắp thứ tự, điểm rerank chỉ
/// dùng để cắt ngưỡng, câu hỏi viết lại chỉ đi vào một dòng log. Người dùng — và hội đồng
/// chấm — nhìn vào chỉ thấy một đoạn văn AI viết ra, không có cách nào phân biệt câu trả lời
/// bám tài liệu với câu trả lời bịa.
///
/// ━━ VÌ SAO LÀ MỘT BẢN GHI RIÊNG, KHÔNG NHÉT THÊM TRƯỜNG VÀO DTO CÓ SẴN ━━━━━━━━━━━━━━━━━
/// Đây là dữ liệu CHẨN ĐOÁN, khác hẳn nội dung câu trả lời: nó có thể tắt, có thể đổi cấu
/// trúc khi đổi thuật toán tìm kiếm, và không được phép làm hỏng đường chat nếu thiếu. Gói
/// riêng thì mọi nơi gọi chỉ cần coi nó là "có thể null" và bỏ qua.
///
/// ━━ VÌ SAO KHÔNG LƯU XUỐNG CƠ SỞ DỮ LIỆU ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Lưu là thêm một cột nvarchar(max) cho MỖI tin nhắn, phình theo lịch sử chat, chỉ để phục
/// vụ việc mở lại một lượt hỏi cũ — thứ gần như không ai làm. Cùng lựa chọn với nhận xét bài
/// thi thử: hiện cho lượt VỪA hỏi, mở lại lịch sử thì không có bảng này. Đổi ý sau cũng dễ,
/// vì đã có sẵn Serialize/Parse ở dưới.
/// </summary>
public static class RetrievalExplain
{
    /// <summary>Số ký tự xem trước của mỗi đoạn. Đủ để nhận ra đoạn, không đủ để chép cả tài liệu.</summary>
    public const int PreviewLength = 220;

    /// <summary>
    /// Một đoạn ứng viên kèm mọi điểm số đã tính được.
    /// Điểm bằng null nghĩa là NHÁNH ĐÓ KHÔNG CHẤM đoạn này — khác hẳn với "chấm 0 điểm",
    /// và chính sự khác nhau đó là thứ cho thấy tìm kiếm lai có tác dụng.
    /// </summary>
    public sealed record ChunkTrace(
        [property: JsonPropertyName("ref")] string Ref,
        [property: JsonPropertyName("label")] string Label,
        [property: JsonPropertyName("vrank")] int? VectorRank,
        [property: JsonPropertyName("krank")] int? KeywordRank,
        [property: JsonPropertyName("vscore")] double? VectorScore,
        [property: JsonPropertyName("kscore")] double? KeywordScore,
        [property: JsonPropertyName("fused")] double FusedScore,
        [property: JsonPropertyName("rerank")] double? RerankScore,
        [property: JsonPropertyName("preview")] string Preview);

    /// <summary>
    /// Toàn bộ dấu vết của MỘT lượt hỏi.
    /// <paramref name="FromCache"/> đúng nghĩa là câu trả lời lấy từ bộ nhớ đệm ngữ nghĩa —
    /// lúc đó không có bước tìm kiếm nào chạy, và bảng phải nói thẳng điều đó thay vì hiện
    /// một danh sách đoạn rỗng khiến người xem tưởng hệ thống không tìm được gì.
    /// </summary>
    public sealed record Trace(
        [property: JsonPropertyName("question")] string Question,
        [property: JsonPropertyName("searchQuery")] string SearchQuery,
        [property: JsonPropertyName("rewritten")] bool Rewritten,
        [property: JsonPropertyName("keywords")] List<string> Keywords,
        [property: JsonPropertyName("vectorCount")] int VectorCount,
        [property: JsonPropertyName("keywordCount")] int KeywordCount,
        [property: JsonPropertyName("fusedCount")] int FusedCount,
        [property: JsonPropertyName("finalCount")] int FinalCount,
        [property: JsonPropertyName("reranked")] bool Reranked,
        [property: JsonPropertyName("fromCache")] bool FromCache,
        [property: JsonPropertyName("chunks")] List<ChunkTrace> Chunks);

    /// <summary>Cắt một đoạn thành bản xem trước gọn một dòng.</summary>
    public static string Preview(string? content)
    {
        var s = (content ?? string.Empty).Replace('\r', ' ').Replace('\n', ' ').Trim();
        while (s.Contains("  ")) s = s.Replace("  ", " ");
        return s.Length <= PreviewLength ? s : s[..PreviewLength].TrimEnd() + "…";
    }

    /// <summary>
    /// Dựng dấu vết từ danh sách đoạn sau trộn và danh sách đoạn cuối cùng.
    ///
    /// Nhận CẢ HAI danh sách có chủ ý: bảng phải cho thấy những đoạn đã bị LOẠI ở bước xếp
    /// hạng lại, vì "đoạn nào bị bỏ và vì sao" mới là phần thuyết phục. Chỉ đưa danh sách
    /// cuối thì bảng chỉ còn là một danh sách trích dẫn, thứ trang chat đã có rồi.
    /// </summary>
    public static Trace Build(
        string question,
        string searchQuery,
        bool rewritten,
        IReadOnlyList<string>? keywords,
        int vectorCount,
        int keywordCount,
        IReadOnlyList<HybridSearch.FusedChunk>? fused,
        IReadOnlyList<HybridSearch.FusedChunk>? final,
        bool reranked,
        bool fromCache = false)
    {
        var cuoi = final ?? Array.Empty<HybridSearch.FusedChunk>();
        var ungVien = fused ?? Array.Empty<HybridSearch.FusedChunk>();

        // Đoạn được CHỌN đứng trước, rồi tới đoạn bị loại — người đọc quan tâm cái được dùng
        // trước tiên, phần bị loại là để đối chiếu.
        var giu = new HashSet<string>(cuoi.Select(c => c.Key), StringComparer.Ordinal);
        var thuTu = cuoi.Concat(ungVien.Where(c => !giu.Contains(c.Key))).ToList();

        return new Trace(
            Question: question,
            SearchQuery: searchQuery,
            Rewritten: rewritten,
            Keywords: (keywords ?? Array.Empty<string>()).ToList(),
            VectorCount: vectorCount,
            KeywordCount: keywordCount,
            FusedCount: ungVien.Count,
            FinalCount: cuoi.Count,
            Reranked: reranked,
            FromCache: fromCache,
            Chunks: thuTu.Select(c => new ChunkTrace(
                Ref: ChatSourceRef.Format(c.DocumentId, c.ChunkIndex),
                Label: "Đoạn #" + c.ChunkIndex,
                VectorRank: c.VectorRank > 0 ? c.VectorRank : null,
                KeywordRank: c.KeywordRank > 0 ? c.KeywordRank : null,
                VectorScore: c.VectorRank > 0 ? Math.Round(c.VectorScore, 4) : null,
                KeywordScore: c.KeywordRank > 0 ? Math.Round(c.KeywordScore, 4) : null,
                FusedScore: Math.Round(c.FusedScore, 6),
                RerankScore: c.RerankScore >= 0 ? Math.Round(c.RerankScore, 4) : null,
                Preview: Preview(c.Content))).ToList());
    }

    /// <summary>Dấu vết cho lượt trúng bộ nhớ đệm: không có bước tìm nào chạy.</summary>
    public static Trace FromCacheHit(string question, string searchQuery, bool rewritten)
        => new(question, searchQuery, rewritten, new List<string>(), 0, 0, 0, 0, false, true, new List<ChunkTrace>());

    private static readonly JsonSerializerOptions Opts = new() { WriteIndented = false };

    public static string Serialize(Trace trace) => JsonSerializer.Serialize(trace, Opts);

    /// <summary>Đọc lại dấu vết. Hỏng ⇒ null: đây là dữ liệu phụ, không được làm gãy trang chat.</summary>
    public static Trace? Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try { return JsonSerializer.Deserialize<Trace>(json!, Opts); }
        catch (JsonException) { return null; }
    }
}
