using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;

namespace Zenith.Application.Features.Chat;

/// <summary>
/// 🆕 (2026-09-01, đợt 2) BỘ NHỚ ĐỆM NGỮ NGHĨA cho câu trả lời RAG.
///
/// ━━ VẤN ĐỀ ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Sinh viên ôn thi hỏi lại gần như cùng một câu rất nhiều lần — "TCP là gì?", "TCP là giao
/// thức gì?", "cho mình hỏi TCP". Mỗi lần như vậy hiện tốn ĐỦ BỐN lượt gọi dịch vụ ngoài:
/// embed câu hỏi (Cohere) + tìm vector (Qdrant) + xếp hạng lại (Cohere) + sinh văn bản
/// (OpenRouter). Cả bốn đều chạy trên hạn mức dùng thử.
///
/// Hết hạn mức giữa buổi bảo vệ đồ án là hỏng cả buổi trình bày — đây không phải rủi ro lý
/// thuyết mà là tình huống rất dễ xảy ra khi nhiều người cùng thử hệ thống một lúc.
///
/// ━━ VÌ SAO PHẢI LÀ "NGỮ NGHĨA" CHỨ KHÔNG PHẢI SO CHUỖI ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Đệm theo chuỗi câu hỏi y hệt gần như vô dụng: người ta hiếm khi gõ lại chính xác từng ký
/// tự. "TCP là gì?" và "TCP là gì" (thiếu dấu hỏi) đã là hai khoá khác nhau. Nhưng vector
/// embedding của hai câu đó gần như trùng khít — nên so bằng cosine thì bắt được cả hai.
///
/// Điểm hay: câu hỏi ĐÃ ĐƯỢC EMBED SẴN ở bước truy hồi rồi. Tra bộ nhớ đệm không tốn thêm
/// lời gọi nào — chỉ là vài phép nhân trên mảng 1024 số, tính bằng micro-giây.
///
/// ━━ CÁC RÀNG BUỘC AN TOÀN ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
///   • Khoá đệm gồm CẢ userId và documentId. Thiếu userId thì người này nhận được câu trả lời
///     dựng từ tài liệu của người khác — lỗ hổng nghiêm trọng hơn hẳn lợi ích tiết kiệm.
///   • Ngưỡng 0.97 rất cao, có chủ ý: thà bỏ lỡ một lần dùng lại còn hơn trả nhầm câu trả lời
///     của một câu hỏi KHÁC. Ở mức 0.90, "TCP là gì?" và "UDP là gì?" đã đủ gần để lẫn.
///   • Chỉ sống trong bộ nhớ tiến trình và tự hết hạn sau 30 phút — dữ liệu học tập thay đổi
///     khi người dùng tải tài liệu mới, nên đệm lâu là sai.
/// </summary>
public class SemanticAnswerCache
{
    /// <summary>
    /// Ngưỡng tương đồng để coi hai câu hỏi là MỘT.
    ///
    /// 0.97 nghe có vẻ khắt khe nhưng đúng với thực tế của embedding: hai cách diễn đạt cùng
    /// một câu hỏi thường đạt 0.97–0.99, còn hai câu hỏi khác nhau về nội dung hiếm khi vượt
    /// 0.93. Cái giá của việc đặt ngưỡng quá thấp là trả SAI câu trả lời — người dùng không
    /// có cách nào biết, và đó là loại lỗi tệ nhất một hệ thống học tập có thể mắc.
    /// </summary>
    public const double SimilarityThreshold = 0.97;

    /// <summary>Thời gian sống của một mục. Đủ dài cho một buổi ôn, đủ ngắn để không lỗi thời.</summary>
    public static readonly TimeSpan Ttl = TimeSpan.FromMinutes(30);

    /// <summary>
    /// Số câu hỏi tối đa giữ lại cho MỖI (người dùng, tài liệu). Mỗi mục mang một vector 1024
    /// số thực (~4 KB) cộng nội dung câu trả lời — 20 mục là vài trăm KB, không đáng kể; nhưng
    /// không chặn thì một phiên hỏi dồn dập sẽ phình bộ nhớ máy chủ không giới hạn.
    /// </summary>
    public const int MaxEntriesPerScope = 20;

    private readonly IMemoryCache _cache;
    private readonly ILogger<SemanticAnswerCache> _logger;

    public SemanticAnswerCache(IMemoryCache cache, ILogger<SemanticAnswerCache> logger)
    {
        _cache = cache;
        _logger = logger;
    }

    /// <summary>Một câu hỏi đã trả lời, giữ kèm vector của nó để so sánh về sau.</summary>
    public sealed record CachedAnswer(
        string Question,
        float[] QuestionVector,
        string Answer,
        List<string> SourceChunks);

    /// <summary>
    /// Khoá phạm vi đệm. PHẢI gồm userId — xem phần ràng buộc an toàn ở chú thích lớp.
    /// documentId null nghĩa là chat không gắn tài liệu; vẫn tách riêng khỏi các phạm vi khác.
    /// </summary>
    public static string BuildScopeKey(Guid userId, Guid? documentId)
        => $"ragcache:{userId}:{documentId?.ToString() ?? "all"}";

    /// <summary>
    /// Tìm câu trả lời đã có cho một câu hỏi tương đương.
    /// Trả null nghĩa là chưa có — người gọi chạy tiếp đường RAG bình thường.
    /// </summary>
    public CachedAnswer? TryGet(Guid userId, Guid? documentId, float[]? questionVector)
    {
        if (questionVector == null || questionVector.Length == 0) return null;

        var scope = BuildScopeKey(userId, documentId);
        if (!_cache.TryGetValue<List<CachedAnswer>>(scope, out var entries) || entries == null) return null;

        CachedAnswer? best = null;
        double bestScore = 0;

        foreach (var entry in entries)
        {
            var score = VectorMath.CosineSimilarity(questionVector, entry.QuestionVector);
            if (score > bestScore) { bestScore = score; best = entry; }
        }

        if (best == null || bestScore < SimilarityThreshold) return null;

        _logger.LogInformation(
            "Dùng lại câu trả lời đã đệm (tương đồng {Score:F4} ≥ {Threshold}) — câu cũ: \"{Cu}\"",
            bestScore, SimilarityThreshold, best.Question);

        return best;
    }

    /// <summary>Ghi một cặp hỏi–đáp vào bộ đệm.</summary>
    public void Set(Guid userId, Guid? documentId, float[]? questionVector,
                    string question, string answer, List<string> sourceChunks)
    {
        if (questionVector == null || questionVector.Length == 0) return;
        if (string.IsNullOrWhiteSpace(answer)) return;

        var scope = BuildScopeKey(userId, documentId);
        var entries = _cache.TryGetValue<List<CachedAnswer>>(scope, out var existing) && existing != null
            ? new List<CachedAnswer>(existing)   // sao chép: danh sách cũ có thể đang được một
            : new List<CachedAnswer>();          // request khác duyệt, sửa tại chỗ sẽ nổ giữa chừng

        entries.Add(new CachedAnswer(question, questionVector, answer, sourceChunks));

        // Vượt hạn mức thì bỏ mục CŨ NHẤT (danh sách xếp theo thứ tự thêm vào).
        if (entries.Count > MaxEntriesPerScope)
            entries.RemoveRange(0, entries.Count - MaxEntriesPerScope);

        // Hết hạn theo thời điểm ghi gần nhất, không gia hạn theo lượt đọc: một câu trả lời
        // dựng từ tài liệu 30 phút trước vẫn nên bị bỏ đi, dù nó được hỏi lại liên tục.
        _cache.Set(scope, entries, new MemoryCacheEntryOptions { AbsoluteExpirationRelativeToNow = Ttl });
    }

    /// <summary>
    /// Xoá toàn bộ đệm của một phạm vi — gọi khi tài liệu vừa được xử lý lại hoặc bị xoá, vì
    /// khi đó mọi câu trả lời cũ đều có thể đã trỏ tới những đoạn không còn tồn tại.
    /// </summary>
    public void Invalidate(Guid userId, Guid? documentId)
        => _cache.Remove(BuildScopeKey(userId, documentId));
}
