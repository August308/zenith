using Microsoft.Extensions.Logging;
using Zenith.Application.Common;
using Zenith.Application.Common.Interfaces;
using Zenith.Domain.Entities;
using Zenith.Domain.Interfaces;

namespace Zenith.Application.Features.Chat;

/// <summary>
/// 🆕 (2026-09-01) Toàn bộ đường truy hồi (retrieval) của RAG, gom về MỘT chỗ.
///
/// ━━ VÌ SAO PHẢI GOM ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Có hai handler gửi tin nhắn: bản thường và bản streaming. Trước nâng cấp, mỗi bản tự embed
/// và tự gọi Qdrant — 4 dòng giống nhau, tạm chấp nhận được. Nay đường truy hồi có 5 bước
/// (viết lại câu hỏi → tìm vector → tìm từ khoá → trộn RRF → xếp hạng lại), copy hai bản gần
/// như chắc chắn sẽ lệch, và triệu chứng sẽ là "hỏi cùng một câu mà bản streaming trả lời
/// khác bản thường" — cực khó lần ra. Gom một chỗ thì không thể lệch.
///
/// ━━ ĐƯỜNG ĐI ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
///  ① Viết lại câu hỏi thành câu độc lập nếu nó phụ thuộc ngữ cảnh (ConversationMemory)
///  ② Embed câu hỏi MỘT lần — dùng cho cả bước ②b lẫn bước ③
///  ②b Tra BỘ NHỚ ĐỆM NGỮ NGHĨA: hỏi lại câu đã hỏi thì trả luôn, bỏ qua toàn bộ ③→⑥
///     (SemanticAnswerCache — tiết kiệm hạn mức API, phản hồi tức thì)
///  ③ Nhánh ngữ nghĩa: Qdrant, lấy 20 ứng viên (không phải 5 như trước)
///  ④ Nhánh từ khoá : BM25 trên các đoạn của tài liệu, lấy 20 ứng viên
///  ⑤ Trộn hai nhánh bằng RRF (HybridSearch) → 12 ứng viên
///  ⑥ Xếp hạng lại bằng cross-encoder của Cohere → giữ 5 đoạn tốt nhất
/// Lấy rộng ở bước đầu rồi siết dần ở bước sau là nguyên tắc cốt lõi: bước 1 ưu tiên KHÔNG
/// BỎ SÓT (recall), bước cuối ưu tiên CHÍNH XÁC (precision). Bản cũ chỉ có một bước top-5,
/// nên đoạn đúng mà xếp hạng 7 là mất luôn, không có cơ hội nào cứu.
/// </summary>
public class RagRetrievalService
{
    // ── Các mốc số lượng, đặt tên rõ để không rải "magic number" trong thân hàm ──────────

    /// <summary>Số ứng viên lấy từ MỖI nhánh trước khi trộn.</summary>
    public const int CandidatesPerBranch = 20;

    /// <summary>Số ứng viên giữ lại sau khi trộn RRF, đem đi xếp hạng lại.</summary>
    public const int CandidatesAfterFusion = 12;

    /// <summary>Số đoạn cuối cùng đưa vào prompt. Giữ 5 như cũ để prompt không phình.</summary>
    public const int FinalChunkCount = 5;

    /// <summary>
    /// Trần số đoạn đọc lên từ SQL cho BM25. 600 đoạn ≈ một tài liệu vài trăm trang — quá mức
    /// đó thì nhánh từ khoá tự giới hạn lại thay vì làm chậm cả lượt chat.
    /// </summary>
    public const int MaxChunksForKeywordSearch = 600;

    /// <summary>
    /// Ngưỡng liên quan sau khi xếp hạng lại. Cohere trả điểm 0–1 và điểm của đoạn thực sự
    /// liên quan thường trên 0.3; để ngưỡng thấp (0.02) một cách có chủ ý — vai trò của nó chỉ
    /// là chặn những đoạn mà mô hình xác định rõ ràng là không liên quan, còn quyết định
    /// "có đủ ngữ cảnh hay không" vẫn thuộc về bước sau.
    /// </summary>
    public const double RerankRelevanceThreshold = 0.02;

    private readonly IUnitOfWork _uow;
    private readonly IAiService _ai;
    private readonly IVectorService _vector;
    private readonly IRerankService _rerank;
    private readonly ILogger<RagRetrievalService> _logger;

    // 🆕 (2026-09-01, đợt 2) Bộ nhớ đệm ngữ nghĩa — xem SemanticAnswerCache.
    private readonly SemanticAnswerCache _cache;

    public RagRetrievalService(
        IUnitOfWork uow,
        IAiService ai,
        IVectorService vector,
        IRerankService rerank,
        SemanticAnswerCache cache,
        ILogger<RagRetrievalService> logger)
    {
        _uow = uow; _ai = ai; _vector = vector; _rerank = rerank; _cache = cache; _logger = logger;
    }

    /// <summary>Kết quả truy hồi, đủ để hai handler dựng prompt mà không cần biết gì thêm.</summary>
    /// <param name="QueryVector">
    /// Vector của câu hỏi (đã dùng để tìm kiếm). Mang ra ngoài để ghi được vào bộ nhớ đệm sau
    /// khi có câu trả lời — nếu không, phải embed lại lần nữa chỉ để tạo khoá đệm.
    /// </param>
    /// <param name="CachedAnswer">
    /// Khác null nghĩa là câu hỏi này ĐÃ được trả lời trước đó. Người gọi dùng thẳng câu trả
    /// lời trong đây và BỎ QUA lượt gọi mô hình sinh văn bản.
    /// </param>
    public sealed record RetrievalResult(
        List<HybridSearch.FusedChunk> Chunks,
        string SearchQuery,
        bool QuestionWasRewritten,
        List<ConversationMemory.HistoryTurn> History,
        float[]? QueryVector = null,
        SemanticAnswerCache.CachedAnswer? CachedAnswer = null,
        // 🆕 (2026-09-15, đợt 14) Dấu vết truy hồi cho bảng "vì sao AI trả lời vậy".
        // Có thể null (tắt tính năng, hoặc lỗi lúc dựng) — nơi gọi phải chạy được khi thiếu.
        // Dùng // chứ KHÔNG dùng ///: chú thích XML đặt giữa danh sách tham số của record sinh
        // cảnh báo CS1587 ("không gắn vào phần tử ngôn ngữ hợp lệ").
        RetrievalExplain.Trace? Explain = null);

    public async Task<RetrievalResult> RetrieveAsync(
        Guid userId,
        ChatSession session,
        string question,
        CancellationToken ct = default)
    {
        using var _perf = PerfTimer.Start(_logger, "RAG Retrieval (lai + rerank)", 4000);

        // ── ① Lịch sử hội thoại + viết lại câu hỏi ─────────────────────────────────────────
        var history = await LoadHistoryAsync(session.Id, ct);
        var (searchQuery, wasRewritten) = await ContextualizeAsync(question, history, ct);

        // ── ② Embed câu hỏi (một lần, dùng cho cả tra đệm lẫn tìm vector) ──────────────────
        var queryVector = await EmbedAsync(searchQuery, ct);

        // ── ②b TRA BỘ NHỚ ĐỆM NGỮ NGHĨA ───────────────────────────────────────────────────
        // Đặt NGAY SAU embedding có chủ ý: trúng đệm thì bỏ qua được cả tìm vector, tìm từ
        // khoá, trộn VÀ xếp hạng lại — chứ không chỉ mỗi lượt sinh văn bản. Và việc tra không
        // tốn thêm lời gọi mạng nào, vì vector câu hỏi vừa có sẵn ở dòng trên.
        // 🔧 (2026-10-07, đợt 23) Khoá phạm vi là CacheScopeOf(session), không còn là DocumentId trần:
        // phiên hỏi cả khoá học có DocumentId = null, nên nếu vẫn dùng DocumentId thì nó dùng chung
        // ngăn đệm với phiên "mọi tài liệu của tôi" — hỏi cùng một câu ở hai nơi sẽ nhận câu trả
        // lời của nơi kia, dựng từ một tập tài liệu khác hẳn.
        var cached = _cache.TryGet(userId, CacheScopeOf(session), queryVector);
        if (cached != null)
        {
            return new RetrievalResult(
                Chunks: new List<HybridSearch.FusedChunk>(),
                SearchQuery: searchQuery,
                QuestionWasRewritten: wasRewritten,
                History: history,
                QueryVector: queryVector,
                CachedAnswer: cached,
                Explain: RetrievalExplain.FromCacheHit(question, searchQuery, wasRewritten));
        }

        // ── ②c Xác định PHẠM VI tìm: một tài liệu, cả một khoá học, hay mọi tài liệu của mình ──
        var phamVi = await ResolveScopeAsync(userId, session, ct);

        // ── ③ Nhánh ngữ nghĩa ──────────────────────────────────────────────────────────────
        var vectorRanked = await SearchByVectorAsync(queryVector, phamVi, ct);

        // ── ④ Nhánh từ khoá ────────────────────────────────────────────────────────────────
        var (keywordRanked, keywords) = await SearchByKeywordsAsync(searchQuery, phamVi, ct);

        // ── ⑤ Trộn ─────────────────────────────────────────────────────────────────────────
        var fused = HybridSearch.Fuse(vectorRanked, keywordRanked, CandidatesAfterFusion);

        _logger.LogInformation(
            "RAG lai: câu tìm=\"{Query}\" (viết lại={Rewritten}) · vector={V} đoạn · từ khoá={K} đoạn · sau trộn={F} đoạn",
            searchQuery, wasRewritten, vectorRanked.Count, keywordRanked.Count, fused.Count);

        // ── ⑥ Xếp hạng lại ─────────────────────────────────────────────────────────────────
        var final = await RerankAsync(searchQuery, fused, ct);

        var explain = RetrievalExplain.Build(
            question, searchQuery, wasRewritten, keywords,
            // "Có xếp hạng lại" phải hỏi KẾT QUẢ, không hỏi cấu hình. _rerank.IsEnabled chỉ nói
            // dịch vụ được bật; khi Cohere hết hạn mức thì RerankAsync lùi về lọc theo ngưỡng và
            // bảng vẫn khoe "cross-encoder Cohere" trong khi mọi ô điểm đều trống — đúng kiểu nói
            // sai về chính thuật toán mà bảng này sinh ra để giải thích.
            vectorRanked.Count, keywordRanked.Count, fused, final,
            // fused rỗng ⇒ chẳng có gì để xếp hạng lại, khi đó cứ báo theo cấu hình cho khỏi sai
            // lệch: nhãn "không chạy" trên một lượt không có đoạn nào là vô nghĩa với người đọc.
            fused.Count == 0 ? _rerank.IsEnabled : final.Any(c => c.RerankScore >= 0));

        return new RetrievalResult(final, searchQuery, wasRewritten, history, queryVector, Explain: explain);
    }

    /// <summary>
    /// 🆕 (2026-09-01, đợt 2) Ghi cặp hỏi–đáp vừa xong vào bộ nhớ đệm.
    ///
    /// Để ở đây (chứ không tiêm SemanticAnswerCache thẳng vào hai handler) vì vector câu hỏi
    /// nằm trong <see cref="RetrievalResult"/> do chính lớp này tạo ra — handler không cần
    /// biết bộ đệm hoạt động thế nào, và không thể vô tình dùng sai khoá phạm vi.
    /// </summary>
    /// <param name="documentId">
    /// Khoá PHẠM VI của phiên — truyền <see cref="CacheScopeOf"/>(session), không phải
    /// session.DocumentId trần (xem chú thích ở bước ②b).
    /// </param>
    public void RememberAnswer(Guid userId, Guid? documentId, float[]? queryVector,
                               string question, string answer, List<string> sourceChunks)
    {
        // KHÔNG đệm câu trả lời dự phòng "chưa tìm thấy nội dung liên quan" — nhận ra nó qua
        // việc không có đoạn nguồn nào. Lý do: người dùng hỏi lại câu đó thường là vì tài liệu
        // vừa xử lý xong; đệm lại lời từ chối thì họ sẽ nhận đúng câu đó thêm 30 phút nữa dù
        // dữ liệu đã sẵn sàng.
        if (sourceChunks == null || sourceChunks.Count == 0) return;

        _cache.Set(userId, documentId, queryVector, question, answer, sourceChunks);
    }

    // ── ① ───────────────────────────────────────────────────────────────────────────────

    private async Task<List<ConversationMemory.HistoryTurn>> LoadHistoryAsync(Guid sessionId, CancellationToken ct)
    {
        try
        {
            var messages = await _uow.Chats.GetRecentMessagesAsync(
                sessionId, ConversationMemory.MaxHistoryTurns * 2, ct);

            return ConversationMemory.TakeRecentHistory(
                messages.Select(m => new ConversationMemory.HistoryTurn(m.Role, m.Content)));
        }
        catch (Exception ex)
        {
            // Không đọc được lịch sử thì chat vẫn phải trả lời được — chỉ mất khả năng hiểu
            // câu hỏi nối tiếp, không phải lỗi chặn.
            _logger.LogWarning(ex, "Không đọc được lịch sử hội thoại — tiếp tục không có trí nhớ");
            return new List<ConversationMemory.HistoryTurn>();
        }
    }

    private async Task<(string Query, bool Rewritten)> ContextualizeAsync(
        string question,
        IReadOnlyList<ConversationMemory.HistoryTurn> history,
        CancellationToken ct)
    {
        if (!ConversationMemory.NeedsContextualization(question, history.Count))
            return (question, false);

        try
        {
            var prompt = ConversationMemory.BuildContextualizationPrompt(history, question);
            var raw = await _ai.GenerateTextAsync(prompt, ConversationMemory.ContextualizationSystemPrompt, ct);
            var rewritten = ConversationMemory.SanitizeRewritten(raw, question);

            var changed = !string.Equals(rewritten, question, StringComparison.Ordinal);
            if (changed)
                _logger.LogInformation("Viết lại câu hỏi nối tiếp: \"{Goc}\" → \"{Moi}\"", question, rewritten);

            return (rewritten, changed);
        }
        catch (Exception ex)
        {
            // Viết lại chỉ là cải thiện; hỏng thì dùng câu gốc, đúng như trước khi nâng cấp.
            _logger.LogWarning(ex, "Viết lại câu hỏi thất bại — dùng nguyên câu gốc để tìm kiếm");
            return (question, false);
        }
    }

    // ── ② ───────────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// Embed câu hỏi. Tách riêng khỏi bước tìm vector vì kết quả được dùng ở HAI chỗ: tra bộ
    /// nhớ đệm ngữ nghĩa và tìm kiếm trong Qdrant. Nếu để chung, phải embed hai lần — tức là
    /// tốn gấp đôi hạn mức Cohere cho đúng một câu hỏi.
    /// Hỏng thì trả null: nhánh vector bỏ qua, nhánh từ khoá vẫn chạy được.
    /// </summary>
    private async Task<float[]?> EmbedAsync(string searchQuery, CancellationToken ct)
    {
        try
        {
            return await _ai.GenerateEmbeddingAsync(searchQuery, "search_query", ct);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Embed câu hỏi thất bại — bỏ nhánh ngữ nghĩa, chỉ còn nhánh từ khoá");
            return null;
        }
    }

    // ── ②c ──────────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// 🆕 (2026-10-07, đợt 23) Phạm vi tìm của một lượt truy hồi.
    /// </summary>
    /// <param name="OwnerId">Chủ của các đoạn sẽ tìm (nhãn userId trên vector và trên bảng Documents).</param>
    /// <param name="DocumentId">Khác null ⇒ chỉ tìm trong đúng tài liệu này.</param>
    /// <param name="CourseId">Khác null ⇒ tìm trong các tài liệu của khoá học này.</param>
    /// <param name="CourseDocumentIds">Danh sách tài liệu ĐƯỢC PHÉP đọc của khoá (rỗng ⇒ không tìm gì).</param>
    public sealed record Scope(Guid OwnerId, Guid? DocumentId, Guid? CourseId, IReadOnlyList<Guid> CourseDocumentIds)
    {
        public bool IsCourse => CourseId.HasValue;
    }

    /// <summary>Khoá phạm vi dùng cho bộ nhớ đệm ngữ nghĩa: mã tài liệu, mã khoá học, hoặc null.</summary>
    public static Guid? CacheScopeOf(ChatSession session) => session.DocumentId ?? session.CourseId;

    /// <summary>
    /// Ba trường hợp, và ở cả ba QUYỀN ĐỌC được kiểm tại đây — phiên chat không kiểm gì lúc tạo
    /// (GetOrCreateChatSession), nên đây là chốt chặn cuối trước khi nội dung đi vào prompt.
    ///
    ///  ① Một tài liệu (đợt 10): vector và đoạn văn được gắn nhãn userId của NGƯỜI UPLOAD. Sinh
    ///     viên hỏi trên tài liệu khoá học mà vẫn lọc theo userId của sinh viên thì mọi nhánh trả
    ///     rỗng và AI luôn nói "chưa tìm thấy nội dung" — lỗi im lặng. Chỉ đổi sang chủ tài liệu
    ///     khi CourseRules cho phép đọc.
    ///  ② Cả khoá học (đợt 23): lấy các tài liệu ĐÃ SẴN SÀNG của khoá. Tài liệu của người khác
    ///     trong khoá chỉ được giữ khi CourseRules cho phép (đã ghi danh + khoá đã phát hành, hoặc
    ///     là Admin); không thì chỉ còn tài liệu của chính mình trong khoá đó.
    ///  ③ Không gắn gì: mọi tài liệu của chính người hỏi.
    /// </summary>
    private async Task<Scope> ResolveScopeAsync(Guid userId, ChatSession session, CancellationToken ct)
    {
        var rong = (IReadOnlyList<Guid>)Array.Empty<Guid>();

        if (session.DocumentId is Guid maTaiLieu)
        {
            var chu = userId;
            var taiLieu = await _uow.Documents.GetByIdAsync(maTaiLieu, ct);
            if (taiLieu != null && taiLieu.UserId != userId
                && await Zenith.Application.Features.Courses.CourseRules.CanReadDocumentAsync(_uow, taiLieu, userId, ct))
                chu = taiLieu.UserId;
            return new Scope(chu, maTaiLieu, null, rong);
        }

        if (session.CourseId is Guid maKhoa)
        {
            try
            {
                var cuaKhoa = (await _uow.Documents.FindAsync(
                        d => d.CourseId == maKhoa && d.Status == Zenith.Domain.Enums.DocumentStatus.Ready, ct))
                    .ToList();

                // Quyền đọc đồ của người khác trong một khoá là quyền theo KHOÁ (ghi danh + phát
                // hành), giống nhau cho mọi tài liệu của khoá — hỏi một lần trên một tài liệu đại
                // diện là đủ, không cần N lượt tra cho N tài liệu.
                var cuaNguoiKhac = cuaKhoa.FirstOrDefault(d => d.UserId != userId);
                if (cuaNguoiKhac != null
                    && !await Zenith.Application.Features.Courses.CourseRules.CanReadDocumentAsync(_uow, cuaNguoiKhac, userId, ct))
                    cuaKhoa = cuaKhoa.Where(d => d.UserId == userId).ToList();

                return new Scope(userId, null, maKhoa, cuaKhoa.Select(d => d.Id).ToList());
            }
            catch (Exception ex)
            {
                // Không xác định được phạm vi ⇒ phạm vi RỖNG (không tìm gì), tuyệt đối không lùi
                // về "mọi tài liệu": hỏng theo hướng kín.
                _logger.LogWarning(ex, "Không nạp được danh sách tài liệu của khoá {Course} — coi như khoá rỗng", maKhoa);
                return new Scope(userId, null, maKhoa, rong);
            }
        }

        return new Scope(userId, null, null, rong);
    }

    // ── ③ ───────────────────────────────────────────────────────────────────────────────

    private async Task<List<HybridSearch.FusedChunk>> SearchByVectorAsync(
        float[]? queryVector, Scope scope, CancellationToken ct)
    {
        if (queryVector == null || queryVector.Length == 0)
            return new List<HybridSearch.FusedChunk>();

        // Khoá học chưa có tài liệu nào đọc được ⇒ không có gì để tìm. Phải chặn Ở ĐÂY: danh
        // sách rỗng mà vẫn gọi xuống thì bộ lọc "thuộc một trong các tài liệu sau" thành bộ lọc
        // RỖNG, tức là không lọc gì — đúng lỗ hổng quét cả collection mà đợt 01/09 đã vá.
        if (scope.IsCourse && scope.CourseDocumentIds.Count == 0)
            return new List<HybridSearch.FusedChunk>();

        try
        {
            var results = scope.IsCourse
                ? await _vector.SearchInDocumentsAsync(queryVector, CandidatesPerBranch, scope.CourseDocumentIds, ct)
                : await _vector.SearchAsync(
                    queryVector, topK: CandidatesPerBranch, documentId: scope.DocumentId, userId: scope.OwnerId, ct: ct);

            return results
                .Select(r => new HybridSearch.FusedChunk(
                    Key:         HybridSearch.BuildKey(r.DocumentId, r.ChunkIndex),
                    Content:     r.Content,
                    DocumentId:  r.DocumentId,
                    ChunkIndex:  r.ChunkIndex,
                    FusedScore:  0,
                    VectorRank:  0,
                    KeywordRank: 0,
                    VectorScore: r.Score))
                .ToList();
        }
        catch (Exception ex)
        {
            // Cohere hết hạn mức hoặc Qdrant sập ⇒ vẫn còn nhánh từ khoá gánh. Đây chính là
            // lợi ích phụ của kiến trúc lai: hai nhánh độc lập nên hỏng một bên không mất
            // trắng khả năng tìm kiếm như bản cũ chỉ có một nhánh.
            _logger.LogWarning(ex, "Nhánh tìm theo ngữ nghĩa thất bại — chỉ còn nhánh từ khoá");
            return new List<HybridSearch.FusedChunk>();
        }
    }

    // ── ④ ───────────────────────────────────────────────────────────────────────────────

    /// <returns>
    /// Trả kèm DANH SÁCH TỪ KHOÁ đã dùng, không chỉ danh sách đoạn: bảng "vì sao AI trả lời vậy"
    /// cần cho người xem thấy hệ thống đã tách câu hỏi thành những từ nào — đó là chỗ hay sai
    /// nhất với tiếng Việt, và nhìn vào là hiểu ngay vì sao tìm trượt.
    /// </returns>
    private async Task<(List<HybridSearch.FusedChunk> Chunks, List<string> Keywords)> SearchByKeywordsAsync(
        string searchQuery, Scope scope, CancellationToken ct)
    {
        var keywords = new List<string>();
        try
        {
            keywords = VietnameseText.ExtractKeywords(searchQuery);
            if (keywords.Count == 0) return (new List<HybridSearch.FusedChunk>(), keywords);
            if (scope.IsCourse && scope.CourseDocumentIds.Count == 0) return (new List<HybridSearch.FusedChunk>(), keywords);

            // 🆕 (2026-09-04, đợt 6) Đưa kèm biểu thức toàn văn để repository LỌC TRƯỚC bằng
            // chỉ mục thay vì đọc lên rồi cắt theo tài liệu. Dựng từ CHÍNH danh sách từ khoá
            // mà BM25 sẽ dùng — hai nhánh phải tìm trên cùng một tập từ, nếu không thì đoạn
            // lọt qua bước lọc lại bị BM25 chấm 0 điểm và ngược lại.
            // Null (mọi từ khoá không dùng được cho toàn văn) ⇒ repository tự lùi về đường cũ.
            var bieuThuc = FullTextQuery.Build(keywords);
            IReadOnlyList<DocumentChunk> chunks;
            if (scope.IsCourse)
            {
                // Repository lọc theo khoá học; ở đây lọc THÊM theo danh sách được phép đọc — hai
                // danh sách chỉ khác nhau khi người hỏi không có quyền đọc đồ của người khác trong
                // khoá, và đó đúng là lúc không được phép bỏ sót bước này.
                var duocDoc = scope.CourseDocumentIds.ToHashSet();
                chunks = (await _uow.Documents.GetChunksForCourseKeywordSearchAsync(
                        scope.CourseId!.Value, MaxChunksForKeywordSearch, bieuThuc, ct))
                    .Where(c => duocDoc.Contains(c.DocumentId))
                    .ToList();
            }
            else
            {
                chunks = await _uow.Documents.GetChunksForKeywordSearchAsync(
                    scope.OwnerId, scope.DocumentId, MaxChunksForKeywordSearch, bieuThuc, ct);
            }
            if (chunks.Count == 0) return (new List<HybridSearch.FusedChunk>(), keywords);

            // 🔧 (2026-10-22, đợt 27) CONTEXTUAL BM25: chấm điểm trên "câu ngữ cảnh + đoạn" (xem
            // Features/Documents/ContextualRetrieval) — đoạn chỉ nhắc "nó" vẫn khớp từ khoá "OSI" nếu câu
            // ngữ cảnh đã gọi đúng tên. Nhưng thứ TRẢ RA vẫn là chữ gốc: bảng gocTheoKhoa giữ đoạn gốc để
            // trích dẫn, xếp hạng lại và khung "vì sao AI trả lời vậy" không bao giờ thấy câu ngữ cảnh.
            // Đoạn đánh chỉ mục trước đợt 27 (Context = null) ⇒ ForIndex trả nguyên đoạn: y như cũ.
            var gocTheoKhoa = new Dictionary<string, string>(StringComparer.Ordinal);
            var corpus = new List<Bm25Ranker.Passage>(chunks.Count);
            foreach (var c in chunks)
            {
                var khoa = HybridSearch.BuildKey(c.DocumentId, c.ChunkIndex);
                gocTheoKhoa[khoa] = c.Content;
                corpus.Add(new Bm25Ranker.Passage(
                    khoa, Zenith.Application.Features.Documents.ContextualRetrieval.ForIndex(c.Context, c.Content),
                    c.DocumentId, c.ChunkIndex));
            }

            return (Bm25Ranker.Rank(corpus, keywords, CandidatesPerBranch)
                .Select(s => new HybridSearch.FusedChunk(
                    Key:         s.Passage.Key,
                    Content:     gocTheoKhoa.TryGetValue(s.Passage.Key, out var goc) ? goc : s.Passage.Content,
                    DocumentId:  s.Passage.DocumentId,
                    ChunkIndex:  s.Passage.ChunkIndex,
                    FusedScore:  0,
                    VectorRank:  0,
                    KeywordRank: 0,
                    VectorScore: 0,    // không đến từ nhánh vector ⇒ chưa có điểm cosine
                    KeywordScore: s.Score))
                .ToList(), keywords);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Nhánh tìm theo từ khoá thất bại — chỉ còn nhánh ngữ nghĩa");
            return (new List<HybridSearch.FusedChunk>(), keywords);
        }
    }

    // ── ⑥ ───────────────────────────────────────────────────────────────────────────────

    private async Task<List<HybridSearch.FusedChunk>> RerankAsync(
        string searchQuery, List<HybridSearch.FusedChunk> candidates, CancellationToken ct)
        => (await RerankCoreAsync(searchQuery, candidates, ct)).Chunks;

    /// <summary>
    /// 🔧 (2026-10-07, đợt 23) Tách lõi ra để trả kèm cờ "bước xếp hạng lại CÓ CHẠY THẬT không".
    ///
    /// Nhìn vào danh sách kết quả thì không phân biệt được hai chuyện khác hẳn nhau: "Cohere chấm
    /// rồi, mọi đoạn đều dưới ngưỡng ⇒ danh sách rỗng" và "không gọi được Cohere ⇒ lùi về bộ lọc
    /// dự phòng, mà bộ lọc đó cũng cho ra rỗng". Lượt chat thường không cần phân biệt; bộ đánh
    /// giá RAG thì bắt buộc — tính nhầm một lượt lùi-về-dự-phòng vào cột "lai + xếp hạng lại" là
    /// đo sai đúng thứ đang muốn đo.
    /// </summary>
    private async Task<(List<HybridSearch.FusedChunk> Chunks, bool Ran)> RerankCoreAsync(
        string searchQuery, List<HybridSearch.FusedChunk> candidates, CancellationToken ct)
    {
        if (candidates.Count == 0) return (candidates, false);

        if (!_rerank.IsEnabled)
            return (ApplyFallbackRelevanceFilter(candidates), false);

        var documents = candidates.Select(c => c.Content).ToList();
        var hits = await _rerank.RerankAsync(searchQuery, documents, FinalChunkCount, ct);

        // Rỗng = không xếp hạng lại được (xem hợp đồng trong IRerankService) — KHÔNG phải
        // "không có đoạn nào liên quan". Phân biệt sai ở đây sẽ khiến chat im lặng mỗi khi
        // Cohere hết hạn mức.
        if (hits.Count == 0)
            return (ApplyFallbackRelevanceFilter(candidates), false);

        var reranked = hits
            .Where(h => h.RelevanceScore >= RerankRelevanceThreshold)
            .OrderByDescending(h => h.RelevanceScore)
            // 🔧 (2026-10-21, đợt 25) Đã dời .Take(FinalChunkCount) xuống SAU bước lọc chỉ số.
            // Lấy 5 trước rồi mới lọc thì mỗi chỉ số hỏng làm mất một chỗ: còn ứng viên hợp lệ
            // mà câu trả lời vẫn chỉ được 4, 3 đoạn ngữ cảnh. Lọc trước rồi mới lấy 5 thì đủ.
            // 🔧 (2026-09-03) Chặn chỉ số ngoài khoảng ngay tại đây.
            // Hiện an toàn NHỜ CohereRerankService tự lọc index không hợp lệ — nhưng đó là
            // chi tiết cài đặt của MỘT bên, hợp đồng IRerankService không hề bắt buộc. Đổi
            // sang nhà cung cấp rerank khác (hoặc bản mô phỏng trong test) là dính ngay
            // IndexOutOfRangeException giữa luồng chat. Bên GỌI phải tự bảo vệ mình.
            .Where(h => h.Index >= 0 && h.Index < candidates.Count)
            .Take(FinalChunkCount)
            // Gắn điểm xếp hạng lại vào chính đoạn đó. Trước đây điểm này chỉ dùng để sắp thứ tự
            // rồi biến mất, nên không có cách nào cho người dùng thấy VÌ SAO đoạn A được chọn
            // còn đoạn B — cùng lọt vào vòng trộn — lại bị loại.
            .Select(h => candidates[h.Index] with { RerankScore = h.RelevanceScore })
            .ToList();

        _logger.LogInformation("Xếp hạng lại: {In} ứng viên → {Out} đoạn, điểm cao nhất={Top:F3}",
            candidates.Count, reranked.Count, hits.Max(h => h.RelevanceScore));

        return (reranked, true);
    }

    /// <summary>
    /// Lọc độ liên quan khi KHÔNG có bước xếp hạng lại.
    ///
    /// Giữ nguyên luật cũ cho nhánh vector (điểm cosine phải vượt RagPromptBuilder.ScoreThreshold)
    /// để hành vi khi tắt rerank không khác gì bản trước nâng cấp. Bổ sung: đoạn đứng trong
    /// TOP 3 của nhánh từ khoá cũng được giữ dù không có điểm cosine — đó chính là loại đoạn
    /// mà bản cũ bỏ sót (mã định danh, thuật ngữ hiếm), và cũng là lý do làm tìm kiếm lai.
    /// </summary>
    private static List<HybridSearch.FusedChunk> ApplyFallbackRelevanceFilter(List<HybridSearch.FusedChunk> candidates)
        => candidates
            .Where(c => c.VectorScore > RagPromptBuilder.ScoreThreshold
                        || (c.KeywordRank > 0 && c.KeywordRank <= 3))
            .Take(FinalChunkCount)
            .ToList();

    // ── ĐÁNH GIÁ ────────────────────────────────────────────────────────────────────────

    /// <summary>🆕 (2026-10-07, đợt 23) Kết quả truy hồi của MỘT câu hỏi dưới ba cấu hình.</summary>
    /// <param name="Embedded">false ⇒ không embed được câu hỏi; cả ba danh sách vô nghĩa, phải loại câu này.</param>
    /// <param name="RerankRan">false ⇒ danh sách HybridRerank là kết quả DỰ PHÒNG, không được tính vào cột xếp hạng lại.</param>
    public sealed record EvalRetrieval(
        bool Embedded,
        IReadOnlyList<int> VectorOnly, IReadOnlyList<int> Hybrid, IReadOnlyList<int> HybridRerank,
        int VectorMs, int HybridMs, int RerankMs, bool RerankRan);

    /// <summary>
    /// 🆕 (2026-10-07, đợt 23) Chạy đường truy hồi cho bộ đánh giá RAG và trả kết quả của CẢ BA
    /// cấu hình từ một lần chạy.
    ///
    /// ━━ VÌ SAO NẰM Ở ĐÂY CHỨ KHÔNG VIẾT RIÊNG TRONG JOB ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
    /// Bộ đánh giá chỉ có giá trị khi nó đo ĐÚNG mã mà người dùng đang chạy. Viết lại đường truy
    /// hồi ở chỗ khác "cho tiện đo" thì hai bản sẽ lệch nhau sau vài đợt sửa, và con số trong báo
    /// cáo thành con số của một hệ thống không ai dùng. Hàm này gọi đúng các hàm riêng mà
    /// RetrieveAsync gọi: cùng ngưỡng, cùng số ứng viên, cùng bộ lọc dự phòng.
    ///
    /// Ba khác biệt so với lượt chat thật, đều có chủ ý:
    ///   • không có lịch sử hội thoại, không viết lại câu hỏi — câu đánh giá tự đứng một mình;
    ///   • KHÔNG tra bộ nhớ đệm ngữ nghĩa — chạy lần hai mà trúng đệm thì độ trễ đo được là 0;
    ///   • nếu hết lượt xếp hạng lại thì CHỜ rồi thử lại (lượt chat thật thì bỏ qua luôn), vì
    ///     ở đây cần con số chứ không cần nhanh.
    ///
    /// "Chỉ vector" = nhánh vector + ngưỡng cosine, đúng cách hệ thống chạy trước đợt 01/09.
    /// "Lai" = trộn RRF + bộ lọc dự phòng, đúng cách hệ thống chạy khi tắt/hỏng xếp hạng lại.
    /// Độ trễ cộng dồn theo tầng: vector = embed + Qdrant; lai = vector + từ khoá + trộn;
    /// xếp hạng lại = lai + lượt gọi cross-encoder (không tính thời gian chờ lượt).
    /// </summary>
    /// <param name="rerankWait">Chờ tối đa bao lâu để xin được lượt xếp hạng lại. Zero = không chờ.</param>
    public async Task<EvalRetrieval> RetrieveForEvalAsync(
        Guid ownerUserId, Guid documentId, string question, TimeSpan rerankWait, CancellationToken ct = default)
    {
        var rong = (IReadOnlyList<int>)Array.Empty<int>();
        var phamVi = new Scope(ownerUserId, documentId, null, Array.Empty<Guid>());
        var dongHo = System.Diagnostics.Stopwatch.StartNew();

        var queryVector = await EmbedAsync(question, ct);
        if (queryVector == null || queryVector.Length == 0)
            return new EvalRetrieval(false, rong, rong, rong, 0, 0, 0, false);

        var vectorRanked = await SearchByVectorAsync(queryVector, phamVi, ct);
        var vectorMs = (int)dongHo.ElapsedMilliseconds;

        var chiVector = vectorRanked
            .Where(c => c.VectorScore > RagPromptBuilder.ScoreThreshold)
            .Take(FinalChunkCount)
            .Select(c => c.ChunkIndex).ToList();

        var (keywordRanked, _) = await SearchByKeywordsAsync(question, phamVi, ct);
        var fused = HybridSearch.Fuse(vectorRanked, keywordRanked, CandidatesAfterFusion);
        var lai = ApplyFallbackRelevanceFilter(fused).Select(c => c.ChunkIndex).ToList();
        var hybridMs = (int)dongHo.ElapsedMilliseconds;

        if (!_rerank.IsEnabled || fused.Count == 0)
            return new EvalRetrieval(true, chiVector, lai, lai, vectorMs, hybridMs, hybridMs, false);

        var hanChot = DateTime.UtcNow + rerankWait;
        while (true)
        {
            var dongHoRerank = System.Diagnostics.Stopwatch.StartNew();
            var (xepLai, daChay) = await RerankCoreAsync(question, fused, ct);
            if (daChay)
            {
                var rerankMs = hybridMs + (int)dongHoRerank.ElapsedMilliseconds;
                var dsXepLai = xepLai.Select(c => c.ChunkIndex).ToList();
                return new EvalRetrieval(true, chiVector, lai, dsXepLai, vectorMs, hybridMs, rerankMs, true);
            }

            if (DateTime.UtcNow >= hanChot)
                return new EvalRetrieval(true, chiVector, lai, lai, vectorMs, hybridMs, hybridMs, false);

            // 7 giây: khoá dùng thử cho 10 lượt/phút, tức trung bình 6 giây một lượt — chờ nhỉnh
            // hơn một nhịp là gần như chắc chắn có suất, mà không quay vòng vô ích.
            await Task.Delay(TimeSpan.FromSeconds(7), ct);
        }
    }
}
