namespace Zenith.Application.Features.Chat;

/// <summary>
/// 🆕 (2026-09-01) BM25 (Okapi BM25) — hàm xếp hạng theo từ khoá, chuẩn công nghiệp của
/// Lucene/Elasticsearch. Đây là nhánh THỨ HAI của tìm kiếm lai, bổ khuyết cho nhánh vector.
///
/// ━━ CÔNG THỨC ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
///   score(D, Q) = Σ_q  IDF(q) · ( f(q,D) · (k1 + 1) ) / ( f(q,D) + k1·(1 − b + b·|D|/avgdl) )
///   IDF(q)      = ln( 1 + (N − n(q) + 0.5) / (n(q) + 0.5) )
/// trong đó f(q,D) là số lần từ q xuất hiện trong đoạn D, |D| là độ dài đoạn, avgdl là độ dài
/// trung bình, N là số đoạn, n(q) là số đoạn có chứa q.
///
/// Ý nghĩa của hai tham số (giữ nguyên giá trị chuẩn của Lucene):
///   • k1 = 1.2 — mức BÃO HOÀ tần suất. Từ khoá xuất hiện 20 lần không "đáng giá" gấp 20 lần
///     so với xuất hiện 1 lần; BM25 chặn đà tăng lại, khác hẳn TF-IDF ngây thơ.
///   • b = 0.75 — mức chuẩn hoá theo độ dài. Đoạn dài đương nhiên chứa nhiều từ hơn; không
///     chuẩn hoá thì đoạn dài luôn thắng dù không liên quan hơn.
///
/// ━━ VỀ KÍCH THƯỚC KHO ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// IDF phải tính trên TOÀN BỘ kho đang xét, nên hàm này nhận cả danh sách đoạn chứ không
/// chấm từng đoạn rời rạc. Trong Zenith, "kho" = các đoạn của đúng tài liệu đang chat (vài
/// chục đến vài trăm đoạn) nên tính trong bộ nhớ là hợp lý.
/// ⚠️ Nếu sau này kho lớn lên hàng chục nghìn đoạn thì đây là chỗ cần đổi sang chỉ mục
/// toàn văn của SQL Server (CONTAINSTABLE/FREETEXTTABLE) hoặc Elasticsearch — ghi rõ để
/// người bảo trì biết giới hạn, chứ không phải lỗi thiết kế bị bỏ quên.
///
/// Toàn bộ là hàm thuần ⇒ test được bằng xUnit không cần DB (xem HybridSearchTests.cs).
/// </summary>
public static class Bm25Ranker
{
    public const double K1 = 1.2;
    public const double B  = 0.75;

    /// <summary>Một đoạn văn bản ứng viên, kèm định danh để ghép lại với kết quả vector.</summary>
    public sealed record Passage(string Key, string Content, Guid DocumentId, int ChunkIndex);

    /// <summary>Đoạn kèm điểm BM25.</summary>
    public sealed record ScoredPassage(Passage Passage, double Score);

    /// <summary>
    /// Chấm điểm BM25 cho toàn bộ <paramref name="corpus"/> theo <paramref name="keywords"/>,
    /// trả về danh sách đã sắp giảm dần và đã loại các đoạn 0 điểm.
    /// </summary>
    /// <param name="topN">Chỉ giữ lại bấy nhiêu đoạn đầu.</param>
    public static List<ScoredPassage> Rank(
        IReadOnlyList<Passage> corpus,
        IReadOnlyList<string> keywords,
        int topN = 20)
    {
        var results = new List<ScoredPassage>();
        if (corpus.Count == 0 || keywords.Count == 0) return results;

        // ── Bước 1: tách từ một lần cho mỗi đoạn (tránh tách lại cho từng từ khoá) ──────────
        var termFrequencies = new List<Dictionary<string, int>>(corpus.Count);
        var lengths = new int[corpus.Count];

        for (var i = 0; i < corpus.Count; i++)
        {
            var tokens = VietnameseText.Tokenize(corpus[i].Content);
            lengths[i] = tokens.Count;

            var frequency = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var token in tokens)
                frequency[token] = frequency.TryGetValue(token, out var c) ? c + 1 : 1;
            termFrequencies.Add(frequency);
        }

        var avgLength = lengths.Average();
        if (avgLength <= 0) return results;

        // ── Bước 2: IDF cho từng từ khoá, tính trên toàn kho ───────────────────────────────
        var n = corpus.Count;
        var idf = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (var keyword in keywords)
        {
            if (idf.ContainsKey(keyword)) continue;
            var docsContaining = termFrequencies.Count(f => f.ContainsKey(keyword));
            // Công thức IDF "có làm trơn" của BM25 — luôn dương, kể cả khi từ có ở mọi đoạn.
            idf[keyword] = Math.Log(1.0 + (n - docsContaining + 0.5) / (docsContaining + 0.5));
        }

        // ── Bước 3: chấm điểm ──────────────────────────────────────────────────────────────
        for (var i = 0; i < corpus.Count; i++)
        {
            double score = 0;
            var frequency = termFrequencies[i];
            var normalizedLength = K1 * (1 - B + B * lengths[i] / avgLength);

            foreach (var keyword in keywords)
            {
                if (!frequency.TryGetValue(keyword, out var f) || f == 0) continue;
                score += idf[keyword] * (f * (K1 + 1)) / (f + normalizedLength);
            }

            if (score > 0) results.Add(new ScoredPassage(corpus[i], score));
        }

        return results
            .OrderByDescending(r => r.Score)
            .ThenBy(r => r.Passage.ChunkIndex)   // hoà điểm thì lấy đoạn xuất hiện sớm hơn — cho kết quả ổn định, test lặp lại được
            .Take(Math.Max(1, topN))
            .ToList();
    }
}
