using Hangfire;
using Microsoft.Extensions.Logging;
using Zenith.Application.Common.Interfaces;
using Zenith.Application.Features.Documents;   // 🆕 (2026-09-02, đợt 4) DocumentImageRules
using Zenith.Domain.Entities;
using Zenith.Domain.Enums;
using Zenith.Domain.Interfaces;

namespace Zenith.Infrastructure.Services.Background;

/// <summary>
/// Hangfire job xử lý document sau khi upload: extract → chunk → embed → Qdrant → notify.
/// 🔧 (2026-08-25) Viết lại toàn bộ pipeline — bản cũ chỉ extract text rồi tóm tắt, KHÔNG
/// chunk/embed/upsert Qdrant thật (TotalChunks là số giả text.Length/500, không có
/// DocumentChunk nào được tạo, RAG Chat vì vậy không có gì để search). Giờ pipeline làm đúng
/// 8 bước theo SRS mục "Indexing Pipeline":
/// 1. Download PDF/DOCX từ Cloudinary  2. Extract text (PdfPig/OpenXml qua IDocumentTextExtractor)
/// 3. Chunk 500/50 (IChunkingService)  4. Embed từng chunk (Cohere qua IAiService, input_type=search_document)
/// 5. Upsert Qdrant (IVectorService)   6. Lưu DocumentChunk vào SQL Server
/// 7. Update Document.Status=Ready + Summary + TotalChunks thật  8. SignalR notify group "user-{userId}"
/// </summary>
public class DocumentProcessingJob
{
    private readonly IUnitOfWork  _uow;
    private readonly IAiService   _ai;
    private readonly IStorageService _storage;
    private readonly INotificationService _notify;
    private readonly IChunkingService _chunker;
    private readonly IVectorService _vector;
    private readonly IDocumentTextExtractor _extractor;
    // 🆕 (2026-09-02, đợt 4) Rút hình trong PDF để mô tả thành chữ rồi đánh chỉ mục.
    private readonly IDocumentImageExtractor _imageExtractor;
    private readonly Microsoft.Extensions.Configuration.IConfiguration _config;
    // 🆕 (2026-09-01, đợt 2) Cần để xoá đệm câu trả lời sau khi tài liệu được đánh chỉ mục lại.
    private readonly Zenith.Application.Features.Chat.SemanticAnswerCache _answerCache;
    private readonly ILogger<DocumentProcessingJob> _logger;

    /// <summary>
    /// 🆕 (2026-12-17, đợt 55) Để hỏi ví token của chủ tài liệu GIỮA các lượt AI. Mỗi lần hỏi mở một phạm vi DI riêng:
    /// các lô ngữ cảnh chạy song song (tối đa 3), dùng chung _uow của job là hai truy vấn cùng lúc trên một DbContext —
    /// EF ném "A second operation was started on this context".
    /// </summary>
    private readonly Microsoft.Extensions.DependencyInjection.IServiceScopeFactory? _scopes;

    /// <summary>Chủ tài liệu đang trả token cho lượt xử lý này; null ⇒ không đếm (tài liệu của Admin).</summary>
    private Guid? _nguoiTra;
    private int _luotBoQuaVinhHetToken;

    public DocumentProcessingJob(
        IUnitOfWork uow,
        IAiService ai,
        IStorageService storage,
        INotificationService notify,
        IChunkingService chunker,
        IVectorService vector,
        IDocumentTextExtractor extractor,
        IDocumentImageExtractor imageExtractor,
        Microsoft.Extensions.Configuration.IConfiguration config,
        Zenith.Application.Features.Chat.SemanticAnswerCache answerCache,
        ILogger<DocumentProcessingJob> logger,
        Microsoft.Extensions.DependencyInjection.IServiceScopeFactory? scopes = null)
    {
        _uow = uow; _ai = ai; _storage = storage; _notify = notify;
        _chunker = chunker; _vector = vector; _extractor = extractor;
        _imageExtractor = imageExtractor; _config = config;
        _answerCache = answerCache; _logger = logger; _scopes = scopes;
    }

    /// <summary>
    /// 🆕 (2026-12-17, đợt 55) Chủ tài liệu có phải trả token không. Tài liệu của Admin (tài liệu khoá học) không bị đếm —
    /// cùng luật với ZenithControllerBase.
    ///
    /// Hàm này CHỈ trả lời có/không; việc đặt người trả (AiBilling.Begin) nằm ở ProcessAsync. Lý do: AsyncLocal đặt bên
    /// trong một hàm async được await thì KHÔNG chảy ngược ra hàm gọi — đặt ở đây là mọi lượt AI phía dưới thấy null và
    /// trở thành miễn phí, mà không có lỗi nào để lần ra.
    /// </summary>
    private async Task<bool> PhaiTraTokenAsync(Guid userId)
    {
        var chu = await _uow.Users.FirstOrDefaultAsync(u => u.Id == userId);
        return chu != null && chu.Role != UserRole.Admin;
    }

    /// <summary>
    /// 🆕 (2026-12-17, đợt 55) Chủ tài liệu còn đủ token để bắt đầu thêm MỘT lượt AI không. Hết ⇒ các bước làm GIÀU
    /// (ngữ cảnh từng đoạn, mô tả hình, tóm tắt bằng AI) bị bỏ qua, còn phần cốt lõi (đọc chữ, chia đoạn, embedding)
    /// vẫn chạy: tài liệu vẫn Ready và hỏi đáp được, chỉ kém giàu hơn. Lỗi khi hỏi ví ⇒ coi như còn (không để lỗi kỹ
    /// thuật chặn một tài liệu).
    /// </summary>
    private async Task<bool> ConTokenAsync()
    {
        if (_nguoiTra is not Guid ma || _scopes == null) return true;
        try
        {
            using var phamVi = _scopes.CreateScope();
            var vi = Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions
                .GetService<Zenith.Application.Features.Tokens.TokenService>(phamVi.ServiceProvider);
            if (vi == null) return true;
            var con = (await vi.GetSnapshotAsync(ma, DateTime.UtcNow)).CanStart;
            if (!con) Interlocked.Increment(ref _luotBoQuaVinhHetToken);
            return con;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Không đọc được ví token của {UserId} — vẫn xử lý tiếp", ma);
            return true;
        }
    }

    /// <summary>
    /// Có mô tả hình trong tài liệu không. Bật mặc định, tắt được bằng
    /// "Documents:DescribeImages": false trong appsettings — hữu ích khi cần xử lý gấp một
    /// loạt tài liệu mà không muốn tốn thêm lượt gọi mô hình.
    /// </summary>
    /// <summary>
    /// 🆕 (2026-10-07, đợt 23) Tổng số bước báo ra giao diện. Trang Tài liệu vẽ thanh tiến trình
    /// theo "bước hiện tại / tổng" — đổi số bước ở đây thì không phải sửa JavaScript.
    /// </summary>
    /// 🔧 (2026-10-22, đợt 27) 7 → 8: thêm bước "đặt từng đoạn vào ngữ cảnh" (Contextual Retrieval).
    public const int TongSoBuoc = 8;

    /// <summary>
    /// 🆕 (2026-10-07, đợt 23) Báo cho chủ tài liệu biết quy trình đang ở bước nào.
    ///
    /// Trước đây từ lúc bấm tải lên tới lúc có thông báo "đã xong" là 20–60 giây thẻ tài liệu chỉ
    /// ghi "Đang xử lý" — không phân biệt được đang chạy với đã treo, và người học tải lại trang
    /// hoặc tải lên lần nữa. Hub thông báo đã có sẵn, chỉ thiếu người gửi.
    ///
    /// NotifyUserAsync tự nuốt lỗi SignalR, nên lời gọi này không bao giờ làm hỏng việc xử lý.
    ///
    /// 🔧 (2026-12-09, đợt 50) Ghi nhớ luôn bước đang chạy vào <see cref="_buocDangChay"/>: khối catch cuối hàm cần biết
    /// hỏng ở bước nào để chọn câu báo cho người dùng (ThongBaoAi.XuLyTaiLieuHong) thay vì dán ex.Message.
    /// </summary>
    private Task BaoTienDoAsync(Zenith.Domain.Entities.Document doc, int buoc, string nhan)
    {
        _buocDangChay = buoc;
        return _notify.NotifyUserAsync(doc.UserId, "DocumentProgress", new
        {
            documentId = doc.Id,
            step = buoc,
            total = TongSoBuoc,
            label = nhan
        });
    }

    /// <summary>
    /// 🆕 (2026-12-09, đợt 50) Bước đang chạy (0 = chưa bắt đầu: còn ở phần dọn chỉ mục cũ). Trường của đối tượng là đủ:
    /// Hangfire dựng một DocumentProcessingJob mới trong phạm vi DI riêng cho MỖI lượt chạy, không dùng chung giữa hai
    /// tài liệu.
    /// </summary>
    private int _buocDangChay;

    private bool DescribeImagesEnabled =>
        !bool.TryParse(_config["Documents:DescribeImages"], out var bat) || bat;

    /// <summary>
    /// 🆕 (2026-10-22, đợt 27) Có viết câu ngữ cảnh cho từng đoạn không (Contextual Retrieval). Bật mặc
    /// định; tắt bằng "Documents:ContextualRetrieval": false — khi cần xử lý gấp một loạt tài liệu hoặc
    /// đang dùng khoá AI miễn phí sắp hết hạn mức. Tắt thì mỗi đoạn vẫn có ngữ cảnh tối thiểu (tên tài liệu).
    /// </summary>
    private bool ContextualRetrievalEnabled =>
        !bool.TryParse(_config["Documents:ContextualRetrieval"], out var bat) || bat;

    /// <summary>
    /// 🔧 (2026-09-19) GIỚI HẠN SỐ LẦN CHẠY LẠI xuống 2.
    ///
    /// Mặc định của Hangfire là chạy lại 10 lần, mà thân hàm này CỐ Ý ném lại lỗi ở khối catch
    /// ngoài cùng để đánh dấu tài liệu hỏng. Ghép hai thứ đó lại: mỗi lần Qdrant hoặc Cohere
    /// chết là một tài liệu được tải lại từ Cloudinary, rút chữ, cắt đoạn và gọi embedding
    /// MƯỜI lần — mà bản thân lời gọi embedding lại có sẵn 3 lần thử, thành ra tối đa 30 lượt
    /// tính phí cho đúng một tài liệu. Hai lần là đủ để vượt qua một trục trặc mạng thoáng qua;
    /// hỏng quá hai lần thì đó là hỏng thật, và tài liệu đã được đánh dấu Failed kèm lý do.
    ///
    /// 🔧 (2026-12-09, đợt 50) Ghi chú cho đúng mã hiện tại: khối catch cuối hàm KHÔNG còn ném lại (nó ghi Failed, dọn
    /// vector và báo người dùng), nên lượt chạy hỏng kết thúc "thành công" trong mắt Hangfire và không có lần chạy lại
    /// tự động nào. Thuộc tính này giữ làm lưới an toàn cho lỗi lọt ra ngoài khối try (ví dụ nạp tài liệu ở dòng đầu).
    /// Người dùng thử lại bằng nút "Xử lý lại".
    /// </summary>
    [AutomaticRetry(Attempts = 2, OnAttemptsExceeded = AttemptsExceededAction.Fail)]
    public async Task ProcessAsync(Guid documentId)
    {
        // 🆕 (2026-08-29) NF-P-04 — SRS đặt mốc 60 giây cho PDF ~20 trang
        using var _perf = Zenith.Application.Common.PerfTimer.Start(_logger, "NF-P-04 DocumentProcessing", 60000);

        var doc = await _uow.Documents.GetWithChunksAsync(documentId);
        if (doc == null) return;

        // 🆕 (2026-12-17, đợt 55) Mọi lượt AI từ đây trở xuống trừ token của chủ tài liệu.
        _nguoiTra = await PhaiTraTokenAsync(doc.UserId) ? doc.UserId : null;
        using var _tinhToken = _nguoiTra is Guid nguoiTra
            ? Zenith.Application.Common.AiBilling.Begin(nguoiTra, Zenith.Application.Features.Tokens.TokenCatalog.FeatureDocumentProcessing)
            : null;

        // 🆕 (2026-10-21, đợt 25) Ghi lại mã các điểm vector ĐÃ đẩy lên Qdrant trong lượt này.
        // Nếu lượt chạy hỏng giữa chừng, khối catch dưới cùng xoá đúng những điểm này. Trước đây chúng
        // nằm lại vĩnh viễn: SQL không có dòng DocumentChunk nào trỏ tới (bị ClearTracking huỷ), nên lần
        // xử lý lại sau cũng không biết mà dọn — Qdrant đầy dần các vector mồ côi, và tệ hơn, nhánh tìm
        // theo ngữ nghĩa có thể trả về đoạn của một lần chạy hỏng.
        var diemDaGhi = new List<string>();

        try
        {
            // ── 0. 🔧 (2026-09-03) DỌN KẾT QUẢ CỦA LẦN CHẠY TRƯỚC ────────────────────────
            //
            // Job này KHÔNG idempotent nếu thiếu bước này, mà Hangfire mặc định TỰ THỬ LẠI
            // tối đa 10 lần khi job ném. Mỗi lần chạy lại sinh pointId mới và AddChunkAsync
            // mới mà không xoá gì, nên một tài liệu lỗi giữa chừng để lại:
            //   • DocumentChunk TRÙNG LẶP trong SQL ⇒ RAG trả về cùng một đoạn nhiều lần,
            //     và TotalChunks hiển thị sai;
            //   • vector MỒ CÔI trong Qdrant — không thể dọn được nữa, vì DeleteDocumentCommand
            //     chỉ biết những pointId còn lưu trong DB, mà pointId của lần chạy hỏng thì
            //     không nằm ở đâu cả. Rác vĩnh viễn, tính tiền theo dung lượng.
            //
            // Dọn ngay từ đầu mỗi lần chạy thì chạy lại bao nhiêu lần cũng cho đúng một kết
            // quả. Xoá vector là best-effort: Qdrant chết không được phép chặn việc đánh chỉ
            // mục lại — cùng lập luận với DeleteDocumentCommand.
            var pointIdCu = doc.Chunks
                .Where(c => !string.IsNullOrEmpty(c.QdrantPointId))
                .Select(c => c.QdrantPointId!)
                .ToList();

            if (pointIdCu.Count > 0 || doc.Chunks.Count > 0)
            {
                _logger.LogInformation(
                    "Document {Id}: dọn {Count} đoạn của lần chạy trước để đánh chỉ mục lại từ đầu",
                    documentId, doc.Chunks.Count);

                if (pointIdCu.Count > 0)
                {
                    try { await _vector.DeleteAsync(pointIdCu); }
                    catch (Exception ex)
                    {
                        _logger.LogWarning(ex,
                            "Document {Id}: không xoá được vector cũ trên Qdrant — vẫn tiếp tục", documentId);
                    }
                }

                await _uow.Documents.DeleteChunksAsync(documentId);
                await _uow.SaveChangesAsync();
            }

            // 1. Download file từ Cloudinary
            await BaoTienDoAsync(doc, 1, "Đang tải tệp về để đọc");
            string text;
            int soTrang;
            using (var stream = await _storage.DownloadAsync(doc.FilePath))
            {
                // 2. Extract text thuần
                await BaoTienDoAsync(doc, 2, "Đang đọc chữ trong tệp");
                var rut = await _extractor.ExtractAsync(stream, doc.FileType);
                text = rut.Text;
                soTrang = rut.PageCount;
            }

            // ── 2b. 🆕 (2026-10-07, đợt 23) CHẶN TỆP KHÔNG CÓ CHỮ (PDF quét, tệp toàn hình) ───
            //
            // Trước đợt này một PDF quét đi hết quy trình với 0 đoạn và ra trạng thái "Sẵn sàng" —
            // xem ExtractionQuality. Dừng NGAY ở đây, trước mọi lượt gọi tốn tiền (mô tả hình,
            // embedding, tóm tắt), và ghi một lời giải thích mà người học làm theo được.
            //
            // Đây là kết luận về TỆP chứ không phải sự cố: không ném ngoại lệ (khối catch bên dưới
            // dành cho lỗi thật và ghi log mức Error), mà tự đặt Failed rồi thoát.
            var chatLuong = ExtractionQuality.Assess(doc.FileType, text, soTrang);
            if (chatLuong != ExtractionQuality.TextQuality.Ok)
            {
                var soChu = ExtractionQuality.CountLetters(text);
                var loiGiai = ExtractionQuality.Explain(chatLuong, doc.FileType, soTrang, soChu)
                              ?? "Không đọc được nội dung tệp.";

                _logger.LogInformation(
                    "Document {Id}: dừng xử lý — {Verdict} ({Pages} trang, {Letters} ký tự chữ)",
                    documentId, chatLuong, soTrang, soChu);

                doc.Status = DocumentStatus.Failed;
                doc.ErrorMessage = loiGiai;
                doc.TotalChunks = 0;
                await _uow.Documents.UpdateAsync(doc);
                await _uow.SaveChangesAsync();
                await _notify.NotifyDocumentFailedAsync(doc.UserId, doc.Id, loiGiai);
                return;
            }

            // 3. Chunk 500 tokens / overlap 50
            await BaoTienDoAsync(doc, 3, "Đang chia tài liệu thành các đoạn");
            var chunks = _chunker.ChunkText(text, chunkSizeTokens: 500, overlapTokens: 50);
            _logger.LogInformation("Document {Id}: extracted {Chars} chars → {Count} chunks", documentId, text.Length, chunks.Count);

            // ── 3b. 🆕 (2026-09-02, đợt 4) MÔ TẢ HÌNH ẢNH RỒI ĐÁNH CHỈ MỤC PHẦN MÔ TẢ ─────
            //
            // Với slide bài giảng — thứ sinh viên tải lên nhiều nhất — phần lớn thông tin nằm
            // trong sơ đồ và bảng biểu, mà PdfPig chỉ rút được chữ. Kết quả trước đợt này: RAG
            // trả lời "tài liệu không đề cập" cho đúng những câu mà tài liệu CÓ đề cập, chỉ là
            // bằng hình. Xem DocumentImageRules để biết vì sao mô tả thành chữ chứ không dùng
            // embedding đa phương thức.
            //
            // Toàn bộ khối này được bọc try/catch RIÊNG: hình ảnh là phần "nếu có thì tốt",
            // không được phép làm hỏng việc đánh chỉ mục phần chữ vốn đã thành công.
            if (DescribeImagesEnabled)
            {
                await BaoTienDoAsync(doc, 4, "Đang đọc hình và sơ đồ");
                try
                {
                    var moTaHinh = await DescribeImagesAsync(doc);
                    if (moTaHinh.Count > 0)
                    {
                        chunks.AddRange(moTaHinh);
                        _logger.LogInformation(
                            "Document {Id}: thêm {Count} đoạn mô tả hình vào chỉ mục", documentId, moTaHinh.Count);
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex,
                        "Document {Id}: không mô tả được hình — bỏ qua, phần chữ vẫn được đánh chỉ mục", documentId);
                }
            }

            // ── 3c. 🆕 (2026-10-22, đợt 27) CONTEXTUAL RETRIEVAL ────────────────────────────
            //
            // Viết cho mỗi đoạn một hai câu đặt nó vào toàn cảnh tài liệu, rồi nhúng vector và chấm BM25
            // trên "câu ngữ cảnh + đoạn" thay vì đoạn trơ trọi — xem ContextualRetrieval để biết vì sao và
            // con số đo được. Không bao giờ làm hỏng việc đánh chỉ mục: mọi lỗi ở đây chỉ làm đoạn rơi về
            // ngữ cảnh tối thiểu (tên tài liệu).
            await BaoTienDoAsync(doc, 5, "Đang đặt từng đoạn vào ngữ cảnh tài liệu");
            var ngucanh = await ContextualizeAsync(doc, text, chunks);
            var vanBanChiMuc = chunks.Select((c, i) => ContextualRetrieval.ForIndex(ngucanh[i], c)).ToList();

            // ── 4. 🔧 (2026-09-03) NHÚNG THEO LÔ, không phải từng đoạn một ───────────────
            //
            // Đây là thay đổi hiệu năng lớn nhất của đợt rà soát. Bản cũ gọi
            // GenerateEmbeddingAsync trong vòng lặp — mỗi đoạn một round-trip mạng tới Cohere.
            // Một PDF 20 trang ≈ 60–100 đoạn × 300–800ms = 30–80 giây CHỈ để nhúng, trong khi
            // mốc NF-P-04 cho toàn bộ quá trình là 60 giây. Nói cách khác, mốc đó gần như
            // không thể đạt được, và nguyên nhân nằm ở đúng vòng lặp này.
            //
            // API của Cohere vốn đã nhận một MẢNG text; bản cũ chỉ truyền vào một phần tử. Gộp
            // 96 đoạn mỗi lượt (giới hạn Cohere công bố) hạ 60–100 lượt gọi xuống 1–2 lượt.
            //
            // Vector trả về khớp theo CHỈ SỐ với text đưa vào — GenerateEmbeddingsAsync tự
            // kiểm số lượng và ném nếu lệch, nên phép ghép bên dưới là an toàn.
            const int KichThuocLo = 96;
            var embeddings = new List<float[]>(chunks.Count);

            for (int batchStart = 0; batchStart < chunks.Count; batchStart += KichThuocLo)
            {
                await BaoTienDoAsync(doc, 6, $"Đang tạo chỉ mục ngữ nghĩa ({batchStart}/{chunks.Count} đoạn)");
                // 🔧 (đợt 27) Nhúng "câu ngữ cảnh + đoạn" (contextual embeddings), không phải đoạn trơ trọi.
                var lo = vanBanChiMuc.Skip(batchStart).Take(KichThuocLo).ToList();
                var vectors = await _ai.GenerateEmbeddingsAsync(lo, "search_document");
                embeddings.AddRange(vectors);

                _logger.LogInformation(
                    "Document {Id}: đã nhúng {Done}/{Total} đoạn", documentId, embeddings.Count, chunks.Count);
            }

            // ── 5-6. Với mỗi chunk: upsert Qdrant → lưu DocumentChunk ──────────────────────
            //
            // 🔧 (2026-09-12, đợt 10) QDRANT SẬP KHÔNG CÒN LÀM HỎNG CẢ TÀI LIỆU.
            //
            // Trước bản này, một lỗi mạng tới Qdrant (cụm cloud miễn phí bị tạm ngưng, cổng 6334
            // bị chặn, mất mạng giữa chừng) ném thẳng ra ngoài ⇒ khối catch cuối hàm đặt trạng
            // thái Failed, và tài liệu trở nên VÔ DỤNG: không đọc được, không hỏi được, không tạo
            // quiz được — dù chữ đã rút xong và đoạn đã chia xong, tức là phần khó nhất đã làm được.
            //
            // Nhưng đường TÌM KIẾM vốn đã là LAI: RagRetrievalService chạy song song nhánh vector
            // và nhánh từ khoá, và nhánh từ khoá chỉ cần bảng DocumentChunk trong SQL. Vì vậy tài
            // liệu thiếu vector vẫn hỏi đáp được, chỉ kém phần hiểu ngữ nghĩa. Đánh sập cả tài
            // liệu vì mất một trong hai nhánh là tự vứt đi khả năng chịu lỗi mà kiến trúc đó có.
            //
            // Hỏng thì DỪNG upsert hẳn (cờ vectorHong), không thử lại từng đoạn: khi Qdrant không
            // với tới được, 100 đoạn × thời gian chờ kết nối là hàng phút treo job mà kết quả vẫn
            // vậy. Đoạn văn vẫn lưu đủ, chỉ để QdrantPointId = null — đúng nghĩa "đoạn này chưa
            // có vector", và là dấu để sau này viết lệnh đánh chỉ mục lại tìm ra chúng.
            await BaoTienDoAsync(doc, 7, "Đang lưu chỉ mục");
            var vectorHong = false;
            for (int i = 0; i < chunks.Count; i++)
            {
                var content = chunks[i];
                var embedding = embeddings[i];
                var pointId = Guid.NewGuid();

                if (!vectorHong)
                {
                    try
                    {
                        diemDaGhi.Add(pointId.ToString());   // ghi TRƯỚC khi gọi: hỏng giữa chừng vẫn dọn được
                        await _vector.UpsertAsync(pointId.ToString(), embedding, new Dictionary<string, object>
                        {
                            ["documentId"] = doc.Id.ToString(),
                            ["chunkIndex"] = i,
                            ["content"] = content,
                            // 🆕 (đợt 27) Lưu kèm để ai đọc thẳng Qdrant (gỡ lỗi, đánh giá) thấy vector được
                            // nhúng từ chuỗi nào. "content" vẫn là chữ gốc — đó là thứ hiện ra cho người học.
                            ["context"] = ngucanh[i] ?? string.Empty,
                            ["userId"] = doc.UserId.ToString()
                        });
                    }
                    catch (Exception ex)
                    {
                        vectorHong = true;
                        _logger.LogWarning(ex,
                            "Document {Id}: không ghi được vector vào Qdrant ở đoạn {Index}/{Total} — bỏ qua phần vector, "
                            + "tài liệu vẫn dùng được bằng tìm kiếm từ khoá", documentId, i + 1, chunks.Count);
                    }
                }

                await _uow.Documents.AddChunkAsync(new DocumentChunk
                {
                    DocumentId = doc.Id,
                    ChunkIndex = i,
                    Content = content,
                    Context = ngucanh[i],   // 🆕 (đợt 27) cho nhánh BM25 — xem RagRetrievalService.SearchByKeywordsAsync
                    QdrantPointId = vectorHong ? null : pointId.ToString(),
                    // Xấp xỉ token count bằng số từ (♻️ cùng quy ước với ChunkingService — dự án
                    // không dùng tokenizer thật để tránh thêm dependency ngoài).
                    TokenCount = content.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length
                });
            }

            // Tóm tắt bằng Gemini (qua OpenRouter) — GenerateTextAsync tự cắt còn 8000 ký tự đầu
            await BaoTienDoAsync(doc, 8, "Đang viết tóm tắt");
            // 🔧 (2026-10-21, đợt 25) Bọc riêng bước tóm tắt trong try/catch.
            //
            // Tới đây mọi việc nặng đã xong: tệp đã đọc, đã chia đoạn, đã nhúng vector, đã ghi Qdrant.
            // Bản cũ để lỗi tóm tắt (AI quá tải, hết hạn mức, mạng chập) rơi xuống khối catch ngoài
            // cùng — cả tài liệu bị đánh dấu Failed và toàn bộ công đánh chỉ mục bị vứt, chỉ vì thiếu
            // một đoạn tóm tắt mà hỏi đáp RAG hoàn toàn không cần tới. Nay lỗi tóm tắt chỉ làm mất
            // phần tóm tắt: tài liệu vẫn Ready, phần tóm tắt tạm dùng đoạn đầu của chính văn bản.
            string summary;
            try
            {
                // 🆕 (đợt 55) Hết token ⇒ đi thẳng sang nhánh dự phòng (đoạn đầu văn bản) — cùng kết quả như AI lỗi.
                if (text.Length > 100 && !await ConTokenAsync())
                    throw new InvalidOperationException("Chủ tài liệu đã hết token — bỏ qua tóm tắt bằng AI");
                summary = text.Length > 100
                    ? await _ai.SummarizeDocumentAsync(text)
                    : doc.Title;
            }
            catch (Exception exTomTat)
            {
                _logger.LogWarning(exTomTat,
                    "Document {Id}: không tạo được tóm tắt bằng AI — dùng đoạn đầu văn bản thay thế", documentId);
                var dauVanBan = text.Trim();
                summary = dauVanBan.Length <= 600 ? dauVanBan : dauVanBan[..600].TrimEnd() + "…";
            }

            // 7. Update status = Ready, TotalChunks = số chunk THẬT (không còn ước lượng text.Length/500)
            doc.Status  = DocumentStatus.Ready;
            doc.Summary = summary;
            doc.TotalChunks = chunks.Count;
            // 🆕 (đợt 29) Đánh dấu đoạn được rút + chia theo cách GIỮ CẤU TRÚC (bảng, sơ đồ, danh sách) — trình đọc
            // thôi hiện dải "tài liệu đọc theo cách cũ".
            doc.TextFormatVersion = Document.CurrentTextFormat;
            // Nói thật cho người dùng biết tài liệu đang chạy ở chế độ nào. Ready + ErrorMessage
            // nghe mâu thuẫn, nhưng im lặng còn tệ hơn: hỏi đáp sẽ kém hẳn mà không ai hiểu vì sao.
            // 🔧 (2026-12-02, đợt 47) Bỏ nguyên văn ngoại lệ khỏi câu hiện cho người học. Chạy thử trên web thật: trang tài liệu
            // in cả "Status(StatusCode=\"Unavailable\", Detail=\"Error starting gRPC call. HttpRequestException: The SSL
            // connection…" — người học không làm gì được với nó, còn người quản trị đã có đủ chi tiết trong nhật ký (LogWarning
            // kèm ngoại lệ ngay tại chỗ upsert hỏng ở trên). Câu mới nói việc người dùng LÀM ĐƯỢC: xử lý lại khi máy chủ chạy lại.
            doc.ErrorMessage = vectorHong
                ? "Đã đánh chỉ mục phần chữ, nhưng chưa kết nối được máy chủ tìm kiếm ngữ nghĩa nên tài liệu này đang tìm bằng từ khoá "
                  + "— hỏi đáp vẫn chạy. Khi máy chủ hoạt động lại, chọn \"Xử lý lại\" để bật tìm kiếm ngữ nghĩa."
                // 🆕 (đợt 55) Nói rõ vì sao tài liệu "nghèo" hơn bình thường, và cách làm giàu lại.
                : _luotBoQuaVinhHetToken > 0
                    ? "Đã đánh chỉ mục phần chữ, nhưng bạn hết token giữa chừng nên một phần ngữ cảnh đoạn, mô tả hình hoặc tóm tắt "
                      + "bằng AI đã được bỏ qua — hỏi đáp vẫn chạy. Nạp thêm token rồi chọn \"Xử lý lại\" để có bản đầy đủ."
                    : null;

            await _uow.Documents.UpdateAsync(doc);
            await _uow.SaveChangesAsync();

            // 🆕 (đợt 25) Đã lưu xong các đoạn trỏ tới những vector này ⇒ chúng không còn là "của lượt
            // hỏng" nữa. Xoá danh sách để lỗi ở bước SAU (gửi thông báo…) không kéo theo xoá vector tốt.
            diemDaGhi.Clear();

            if (vectorHong)
                _logger.LogWarning("Document {Id}: xong ở CHẾ ĐỘ HẠN CHẾ — {Count} đoạn trong SQL, không có vector", documentId, chunks.Count);
            else
                _logger.LogInformation("Document {Id} processed successfully — {Count} chunks indexed", documentId, chunks.Count);

            // 🆕 (2026-09-01, đợt 2) Xoá bộ nhớ đệm ngữ nghĩa liên quan tới tài liệu này.
            //
            // BẮT BUỘC, không phải dọn dẹp cho gọn: tài liệu vừa được chia đoạn và đánh chỉ mục
            // LẠI, nên mọi câu trả lời đã đệm đều trỏ tới những đoạn có thể không còn tồn tại
            // hoặc đã đổi số thứ tự. Không xoá thì suốt 30 phút sau người học vẫn nhận câu trả
            // lời cũ, và chip "Đoạn #7" của nó có thể mở ra một đoạn hoàn toàn khác.
            // Xoá cả phạm vi "chat không gắn tài liệu" vì câu hỏi ở đó cũng có thể đã lấy ngữ
            // cảnh từ chính tài liệu này.
            _answerCache.Invalidate(doc.UserId, doc.Id);
            _answerCache.Invalidate(doc.UserId, null);

            // 8. SignalR notify group "user-{userId}" → client zenith.js documentHub.on('DocumentReady', ...)
            await _notify.NotifyDocumentReadyAsync(doc.UserId, doc.Id, doc.Title, chunks.Count);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to process document {Id} (bước {Step}/{Total})", documentId, _buocDangChay, TongSoBuoc);

            // 🔧 (2026-12-09, đợt 50) Người dùng đọc câu báo theo bước hỏng, KHÔNG đọc ex.Message (tiếng Anh, lộ tên nhà
            // cung cấp — xem ThongBaoAi.XuLyTaiLieuHong). Lỗi gốc đầy đủ đã nằm ở dòng nhật ký ngay trên.
            var loiChoNguoiDung = Zenith.Application.Common.ThongBaoAi.XuLyTaiLieuHong(_buocDangChay);

            // 🆕 (2026-10-21, đợt 25) Dọn các vector của lượt hỏng (xem diemDaGhi ở đầu hàm).
            if (diemDaGhi.Count > 0)
            {
                try { await _vector.DeleteAsync(diemDaGhi); }
                catch (Exception exDon)
                {
                    _logger.LogWarning(exDon, "Document {Id}: không dọn được {Count} vector của lượt hỏng", documentId, diemDaGhi.Count);
                }
            }

            // 🔧 (2026-09-03) PHẢI dọn ChangeTracker trước khi ghi trạng thái lỗi.
            //
            // Nếu ngoại lệ đến từ CHÍNH SaveChangesAsync ở trên (deadlock SQL, hết thời gian
            // chờ, vi phạm ràng buộc), thì tại đây toàn bộ DocumentChunk vừa Add VẪN đang ở
            // trạng thái Added trong ChangeTracker. SaveChangesAsync bên dưới sẽ thử chèn lại
            // đúng những dòng vừa gây lỗi ⇒ ném lần nữa, lần này NGAY TRONG khối catch nên
            // không còn ai bắt.
            //
            // Hậu quả trước bản sửa: Document.Status kẹt vĩnh viễn ở Processing (không bao giờ
            // thành Failed), NotifyDocumentFailedAsync ở cuối không bao giờ chạy, và giao diện
            // quay vòng "Đang xử lý…" mãi mãi — người dùng không có cách nào biết đã hỏng,
            // cũng không có nút nào để thử lại.
            //
            // Clear() rồi nạp lại doc bằng truy vấn mới cho ta một thực thể sạch, chỉ mang
            // đúng hai thay đổi cần ghi.
            try
            {
                _uow.ClearTracking();

                var docLoi = await _uow.Documents.GetByIdAsync(documentId);
                if (docLoi != null)
                {
                    docLoi.Status = DocumentStatus.Failed;
                    docLoi.ErrorMessage = loiChoNguoiDung;
                    await _uow.Documents.UpdateAsync(docLoi);
                    await _uow.SaveChangesAsync();
                }
            }
            catch (Exception exGhi)
            {
                // Ghi trạng thái lỗi mà cũng hỏng nốt: chỉ còn cách ghi log rồi báo cho người
                // dùng. Không được để ngoại lệ này che mất ngoại lệ GỐC ở trên.
                _logger.LogError(exGhi,
                    "Document {Id}: không ghi được cả trạng thái Failed — xem lỗi gốc ở dòng log trước",
                    documentId);
            }

            // Thông báo nằm NGOÀI khối try trên: dù ghi trạng thái có hỏng thì người dùng vẫn
            // phải được biết là tài liệu này đã thất bại, thay vì nhìn vòng quay vô tận.
            try { await _notify.NotifyDocumentFailedAsync(doc.UserId, doc.Id, loiChoNguoiDung); }
            catch (Exception exBao) { _logger.LogWarning(exBao, "Document {Id}: không gửi được thông báo lỗi", documentId); }
        }
    }

    /// <summary>
    /// 🆕 (2026-10-22, đợt 27) Viết câu ngữ cảnh cho từng đoạn. Trả mảng CÙNG ĐỘ DÀI với
    /// <paramref name="chunks"/>; phần tử nào AI không viết được thì là ngữ cảnh tối thiểu (tên tài liệu).
    ///
    /// Chạy tối đa <see cref="ContextualRetrieval.MaxParallelCalls"/> lô cùng lúc: tuần tự thì 13 lượt × 3–5 giây
    /// là phá mốc 60 giây của NF-P-04; song song không giới hạn thì đụng giới hạn tần suất của nhà cung
    /// cấp và mọi lô cùng hỏng. Mỗi lô được phép hỏng RIÊNG — mất một lô chỉ mất ngữ cảnh của 8 đoạn.
    /// </summary>
    private async Task<string?[]> ContextualizeAsync(Zenith.Domain.Entities.Document doc, string text, List<string> chunks)
    {
        var ketQua = new string?[chunks.Count];
        for (var i = 0; i < chunks.Count; i++) ketQua[i] = ContextualRetrieval.Compose(doc.Title, null);
        if (!ContextualRetrievalEnabled || chunks.Count == 0) return ketQua;

        var dauTaiLieu = text.Length <= ContextualRetrieval.OpeningChars ? text : text[..ContextualRetrieval.OpeningChars];
        var mucLuc = ContextualRetrieval.ExtractOutline(chunks);
        var cacLo = ContextualRetrieval.PlanBatches(chunks.Count);
        var soLoThanhCong = 0;

        using var cua = new SemaphoreSlim(ContextualRetrieval.MaxParallelCalls);
        var viec = cacLo.Select(async lo =>
        {
            await cua.WaitAsync();
            try
            {
                // 🆕 (đợt 55) Hết token giữa chừng ⇒ lô này và các lô sau giữ ngữ cảnh tối thiểu (tên tài liệu).
                if (!await ConTokenAsync()) return;
                var loiNhac = ContextualRetrieval.BuildPrompt(
                    doc.Title, dauTaiLieu, mucLuc, lo.Select(i => (i, chunks[i])).ToList());
                var tra = await _ai.GenerateTextAsync(loiNhac, ContextualRetrieval.SystemPrompt);
                var docDuoc = ContextualRetrieval.Parse(tra, lo.ToHashSet());
                // Mỗi lô ghi vào những ô RIÊNG của mảng (chỉ số không trùng giữa các lô) ⇒ không cần khoá.
                foreach (var (so, cau) in docDuoc) ketQua[so] = ContextualRetrieval.Compose(doc.Title, cau);
                if (docDuoc.Count > 0) Interlocked.Increment(ref soLoThanhCong);
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "Document {Id}: lô ngữ cảnh {First}–{Last} hỏng — dùng ngữ cảnh tối thiểu",
                    doc.Id, lo[0], lo[^1]);
            }
            finally { cua.Release(); }
        });
        await Task.WhenAll(viec);

        _logger.LogInformation("Document {Id}: Contextual Retrieval — {Ok}/{Total} lô có ngữ cảnh do AI viết ({Chunks} đoạn)",
            doc.Id, soLoThanhCong, cacLo.Count, chunks.Count);
        return ketQua;
    }

    /// <summary>
    /// 🆕 (2026-09-02, đợt 4) Rút hình từ tài liệu, mô tả từng hình thành chữ, trả về danh
    /// sách đoạn sẵn sàng đánh chỉ mục.
    ///
    /// ━━ VÌ SAO TẢI FILE LẦN THỨ HAI ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
    /// Luồng đọc phần chữ ở trên đã bị đọc tới cuối và đã được giải phóng. Có thể giữ lại toàn
    /// bộ file trong bộ nhớ để dùng cho cả hai việc, nhưng một PDF 20MB nằm trong RAM suốt cả
    /// quá trình embed (vài chục lượt gọi mạng, mỗi lượt vài giây) là cái giá đắt hơn nhiều so
    /// với một lượt tải lại từ Cloudinary — nhất là khi job này có thể chạy song song cho
    /// nhiều tài liệu.
    ///
    /// ━━ MỖI HÌNH MỘT LƯỢT GỌI, VÀ MỖI LƯỢT ĐƯỢC PHÉP HỎNG RIÊNG ━━━━━━━━━━━━━━━━━━━━━━━
    /// Một hình mô tả thất bại chỉ mất đúng hình đó. Đây là điểm khác biệt so với việc gộp
    /// nhiều hình vào một lời gọi: gộp thì nhanh hơn nhưng một lỗi làm mất cả lô, và mô hình
    /// cũng hay lẫn nội dung giữa các hình khi nhìn nhiều ảnh cùng lúc.
    /// </summary>
    private async Task<List<string>> DescribeImagesAsync(Zenith.Domain.Entities.Document doc)
    {
        var ketQua = new List<string>();

        IReadOnlyList<Zenith.Application.Common.Interfaces.DocumentImage> images;
        using (var stream = await _storage.DownloadAsync(doc.FilePath))
        {
            images = await _imageExtractor.ExtractImagesAsync(
                stream, doc.FileType, DocumentImageRules.MaxImagesPerDocument);
        }

        if (images.Count == 0) return ketQua;

        _logger.LogInformation("Document {Id}: tìm thấy {Count} hình đáng mô tả", doc.Id, images.Count);

        foreach (var image in images)
        {
            // 🆕 (đợt 55) Hết token ⇒ dừng mô tả các hình còn lại; phần chữ của tài liệu không bị ảnh hưởng.
            if (!await ConTokenAsync())
            {
                _logger.LogInformation("Document {Id}: chủ tài liệu hết token — dừng mô tả hình", doc.Id);
                break;
            }
            try
            {
                var moTa = await _ai.DescribeImageAsync(
                    image.Bytes, image.MimeType,
                    DocumentImageRules.BuildPrompt(doc.Title, image.PageNumber));

                // Mô hình trả về từ khoá bỏ qua (logo, hoa tiết trang trí) hoặc một câu cụt ⇒
                // KHÔNG đánh chỉ mục. Đưa mô tả rỗng nghĩa vào chỉ mục là làm loãng tìm kiếm
                // đúng bằng lượng nhiễu đó.
                if (!DocumentImageRules.IsUsableDescription(moTa)) continue;

                ketQua.Add(DocumentImageRules.BuildChunkContent(image.PageNumber, moTa));
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "Document {Id}: bỏ qua hình ở trang {Page} do lỗi khi mô tả",
                    doc.Id, image.PageNumber);
            }
        }

        return ketQua;
    }
}
