namespace Zenith.Application.Features.Chat;

/// <summary>
/// 🆕 (2026-09-01) Trộn kết quả hai nhánh tìm kiếm bằng RRF (Reciprocal Rank Fusion).
///
/// ━━ VẤN ĐỀ ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Nhánh vector trả về điểm cosine (0…1, thực tế Cohere hay rơi vào 0.2–0.5). Nhánh BM25 trả
/// về điểm không chặn trên (0…∞, phụ thuộc IDF và độ dài kho). Hai thang đo này KHÔNG so
/// sánh được với nhau: cộng thẳng thì BM25 nuốt chửng vector, chuẩn hoá min–max thì kết quả
/// đổi loạn xạ chỉ vì một đoạn ngoài lề có điểm cao bất thường.
///
/// ━━ CÁCH GIẢI ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// RRF vứt bỏ ĐIỂM SỐ, chỉ dùng THỨ HẠNG:
///     RRF(d) = Σ_nhánh  1 / (k + hạng_nhánh(d))        với k = 60
/// Vì chỉ dùng hạng nên hai thang đo khác nhau không còn là vấn đề. Đoạn được CẢ HAI nhánh
/// xếp hạng cao sẽ cộng dồn hai số hạng và vượt lên trên đoạn chỉ mạnh ở một nhánh — đúng
/// hành vi mong muốn. k = 60 là hằng số trong bài báo gốc (Cormack và cộng sự, 2009), có tác
/// dụng làm mềm khoảng cách giữa các hạng đầu bảng: hạng 1 và hạng 2 chênh nhau rất ít, nên
/// một nhánh nhiễu không thể tự mình quyết định kết quả cuối.
///
/// RRF được chọn thay vì "cộng có trọng số" vì không cần chỉnh tham số theo từng tập dữ liệu —
/// với một đồ án không có tập đánh giá gán nhãn, việc chỉnh trọng số bằng cảm tính còn tệ hơn
/// là không chỉnh.
///
/// Hàm thuần, không I/O ⇒ test được trực tiếp.
/// </summary>
public static class HybridSearch
{
    /// <summary>Hằng số làm mềm của RRF. 60 là giá trị trong bài báo gốc.</summary>
    public const int RrfK = 60;

    /// <summary>Một đoạn ứng viên sau khi trộn, kèm dấu vết để chẩn đoán.</summary>
    public sealed record FusedChunk(
        string Key,
        string Content,
        Guid DocumentId,
        int ChunkIndex,
        double FusedScore,
        int VectorRank,      // 0 = không xuất hiện trong nhánh vector
        int KeywordRank,     // 0 = không xuất hiện trong nhánh từ khoá
        double VectorScore,  // điểm cosine gốc, giữ lại để lọc ngưỡng và ghi log
        // 🆕 (2026-09-15, đợt 14) Hai điểm dưới đây chỉ phục vụ bảng "vì sao AI trả lời vậy".
        // Đặt giá trị mặc định để MỌI nơi dựng FusedChunk sẵn có không phải sửa — thêm tham số
        // bắt buộc vào một record đang được dựng ở bốn chỗ là cách chắc chắn làm gãy bản dựng.
        // -1 (không phải 0) nghĩa là "chưa chấm": 0 là một điểm hợp lệ của BM25 lẫn rerank.
        double KeywordScore = 0,
        double RerankScore = -1);

    /// <summary>Đóng góp của một nhánh: 1 / (k + hạng). Hạng bắt đầu từ 1.</summary>
    public static double RrfContribution(int rank, int k = RrfK)
        => rank <= 0 ? 0 : 1.0 / (k + rank);

    /// <summary>
    /// Trộn hai danh sách ĐÃ SẮP THỨ TỰ (tốt nhất đứng đầu) thành một danh sách duy nhất.
    /// Khoá ghép hai bên là <c>Key</c> — trong Zenith là "{documentId}:{chunkIndex}", nghĩa là
    /// cùng một đoạn tìm được bằng hai con đường sẽ nhận diện được là một.
    /// </summary>
    public static List<FusedChunk> Fuse(
        IReadOnlyList<FusedChunk> vectorRanked,
        IReadOnlyList<FusedChunk> keywordRanked,
        int topN = 10,
        int k = RrfK)
    {
        var merged = new Dictionary<string, (FusedChunk Chunk, double Score, int VRank, int KRank, double VScore, double KScore)>(StringComparer.Ordinal);

        for (var i = 0; i < vectorRanked.Count; i++)
        {
            var item = vectorRanked[i];
            var rank = i + 1;
            merged[item.Key] = (item, RrfContribution(rank, k), rank, 0, item.VectorScore, 0);
        }

        for (var i = 0; i < keywordRanked.Count; i++)
        {
            var item = keywordRanked[i];
            var rank = i + 1;
            var contribution = RrfContribution(rank, k);

            // Giữ LẠI điểm BM25 của bản sao đến từ nhánh từ khoá. Bản ghi được giữ là bản của
            // nhánh vector (nó có điểm cosine), nên nếu không chép điểm này sang thì một đoạn
            // tìm được bằng CẢ HAI đường lại hiện ra như thể nhánh từ khoá không chấm nó.
            if (merged.TryGetValue(item.Key, out var existing))
                merged[item.Key] = (existing.Chunk, existing.Score + contribution, existing.VRank, rank, existing.VScore, item.KeywordScore);
            else
                merged[item.Key] = (item, contribution, 0, rank, item.VectorScore, item.KeywordScore);
        }

        return merged.Values
            .Select(v => v.Chunk with
            {
                FusedScore  = v.Score,
                VectorRank  = v.VRank,
                KeywordRank = v.KRank,
                VectorScore = v.VScore,
                KeywordScore = v.KScore
            })
            .OrderByDescending(c => c.FusedScore)
            .ThenBy(c => c.ChunkIndex)   // hoà điểm thì ưu tiên đoạn xuất hiện sớm hơn ⇒ kết quả tái lập được
            .Take(Math.Max(1, topN))
            .ToList();
    }

    /// <summary>Khoá ghép chuẩn giữa hai nhánh.</summary>
    public static string BuildKey(Guid documentId, int chunkIndex) => $"{documentId}:{chunkIndex}";
}
