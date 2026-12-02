using Zenith.Application.Features.Courses;
using Zenith.Application.Common;
using Zenith.Domain.Interfaces;

namespace Zenith.Application.Features.Documents.Queries;

public class GetDocumentReaderQuery
{
    public Guid UserId { get; set; }
    public Guid DocumentId { get; set; }

    /// <summary>Trang muốn xem, bắt đầu từ 0. Ngoài phạm vi thì bị kẹp lại chứ không báo lỗi.</summary>
    public int Page { get; set; }
}

/// <summary>Một đoạn hiển thị trong trình đọc.</summary>
public class ReaderChunkDto
{
    public int ChunkIndex { get; set; }
    public string Content { get; set; } = string.Empty;

    /// <summary>
    /// 🆕 (2026-10-22, đợt 27) Câu ngữ cảnh AI viết cho đoạn này (Contextual Retrieval), hoặc null nếu chỉ
    /// có ngữ cảnh tối thiểu / đoạn cũ. Hiện thu gọn dưới đoạn: người học (và hội đồng) thấy được hệ thống
    /// "hiểu" đoạn này nằm ở đâu — và phát hiện ngay nếu AI hiểu sai.
    /// </summary>
    public string? SearchContext { get; set; }
}

/// <summary>Dữ liệu một trang của trình đọc tài liệu.</summary>
public class DocumentReaderDto
{
    public Guid DocumentId { get; set; }
    public string Title { get; set; } = string.Empty;
    public string? Summary { get; set; }
    public int Page { get; set; }
    public int TotalPages { get; set; }
    public int TotalChunks { get; set; }
    public List<ReaderChunkDto> Chunks { get; set; } = new();

    /// <summary>
    /// 🆕 (2026-09-03, đợt 5) TOÀN BỘ ghi chú của người học trên tài liệu này — không chỉ
    /// ghi chú của trang đang xem.
    ///
    /// Vì sao lấy hết: bảng ghi chú nằm cạnh trình đọc đóng vai trò MỤC LỤC do chính người
    /// học tạo ra. Chỉ hiện ghi chú của trang hiện tại thì nó mất hẳn công dụng đó, và người
    /// học phải lật từng trang mới nhớ mình đã đánh dấu những gì. Một tài liệu hiếm khi có
    /// quá vài chục ghi chú nên chi phí không đáng kể.
    /// </summary>
    public List<Zenith.Application.Common.DTOs.Document.DocumentNoteDto> Notes { get; set; } = new();

    /// <summary>Số ghi chú trên từng đoạn của TRANG NÀY — để vẽ chấm đánh dấu cạnh mỗi đoạn.</summary>
    public Dictionary<int, int> NoteCountByChunk { get; set; } = new();

    /// <summary>🆕 (2026-10-25, đợt 29) Mục lục cả tài liệu (cột phải của trình đọc) — xem ReaderFormat.BuildToc.</summary>
    public List<ReaderFormat.TocItem> Toc { get; set; } = new();

    /// <summary>🆕 (đợt 29) Tài liệu xử lý theo cách cũ (bảng/sơ đồ bị ép phẳng) ⇒ trình đọc mời "Xử lý lại".</summary>
    public bool LegacyFormat { get; set; }

    /// <summary>🆕 (đợt 29) Chỉ chủ tài liệu mới được xử lý lại (tài liệu khoá học do Admin quản).</summary>
    public bool CanReprocess { get; set; }

    public bool HasPrevious => Page > 0;
    public bool HasNext => Page < TotalPages - 1;
}

/// <summary>
/// 🆕 (2026-09-02, đợt 4) TRÌNH ĐỌC TÀI LIỆU NGAY TRONG APP.
///
/// ━━ VÌ SAO CẦN ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Trước đợt này, tài liệu đã tải lên là một thứ NGƯỜI HỌC KHÔNG BAO GIỜ NHÌN THẤY. Nó được
/// bổ thành đoạn, đem đi nhúng vector, rồi biến mất — chỉ còn lại một dòng trong danh sách
/// với tên file và số đoạn. Muốn đọc lại chính giáo trình của mình thì phải mở file gốc bằng
/// một ứng dụng khác, và lúc đó mọi thứ Zenith biết về tài liệu (chat, quiz, thẻ) đều nằm ở
/// một cửa sổ khác.
///
/// Nghịch lý ở chỗ: hệ thống ĐÃ CÓ SẴN toàn bộ văn bản sạch, đã tách đoạn, đã đánh số — đó
/// chính là thứ RAG dùng để trả lời. Chỉ là chưa từng có màn hình nào đọc nó ra.
///
/// ━━ VÌ SAO ĐỌC TỪ DocumentChunk CHỨ KHÔNG MỞ FILE GỐC ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Nhúng file PDF gốc từ Cloudinary vào một khung xem thì đơn giản hơn nhiều, nhưng lại phá
/// mất điều quan trọng nhất: đoạn văn người học BÔI ĐEN sẽ không có mối liên hệ nào với đoạn
/// mà hệ thống đã đánh chỉ mục. Đọc theo đúng DocumentChunk thì mỗi đoạn trên màn hình là một
/// đơn vị mà RAG hiểu được — bôi đen xong hỏi AI là hỏi đúng vào đoạn đó, và số hiệu đoạn
/// hiện ở lề khớp chính xác với chip nguồn "[1]" trong câu trả lời.
///
/// Hệ quả thêm: trình đọc chạy được cả khi ngoại tuyến với những trang đã xem (service worker
/// đã lưu), và không tốn một lượt tải file nào từ Cloudinary.
/// </summary>
public class GetDocumentReaderQueryHandler
{
    /// <summary>
    /// Số đoạn mỗi trang. Với cỡ đoạn ~500 token thì 5 đoạn ≈ 3–4 màn hình cuộn — đủ dài để
    /// đọc liền mạch, đủ ngắn để không phải tải cả cuốn giáo trình về trình duyệt một lượt.
    /// </summary>
    public const int ChunksPerPage = 5;

    private readonly IUnitOfWork _uow;
    public GetDocumentReaderQueryHandler(IUnitOfWork uow) { _uow = uow; }

    public async Task<Result<DocumentReaderDto>> HandleAsync(
        GetDocumentReaderQuery query, CancellationToken ct = default)
    {
        // 🔧 (2026-11-17, đợt 42) GetForReadingAsync thay GetWithChunksAsync: cùng một câu SQL nhưng không kéo lặp các cột
        // nặng của tài liệu (bản tóm lược, sơ đồ tư duy, tổng quan âm thanh) theo từng đoạn văn — xem chú thích ở
        // DocumentRepository. Màn này chỉ ĐỌC; mọi trường nó dùng đều có trong bản rút gọn.
        var doc = await _uow.Documents.GetForReadingAsync(query.DocumentId, ct);

        // Cùng một thông báo cho "không tồn tại" và "không phải của bạn" — phân biệt hai
        // trường hợp là để lộ tài liệu nào có thật trên hệ thống.
        if (doc == null || !await CourseRules.CanReadDocumentAsync(_uow, doc, query.UserId, ct))
            return Result<DocumentReaderDto>.NotFound("Không tìm thấy tài liệu này");

        var chunks = doc.Chunks.OrderBy(c => c.ChunkIndex).ToList();
        if (chunks.Count == 0)
            return Result<DocumentReaderDto>.Failure(
                "Tài liệu này chưa xử lý xong nên chưa có nội dung để đọc. Bạn quay lại sau ít phút nhé.");

        // 🆕 (2026-09-03, đợt 5) Lấy ghi chú cùng lúc với nội dung — một lượt đi cơ sở dữ liệu
        // nữa, nhưng tránh được một vòng gọi AJAX riêng và tránh cảnh ghi chú hiện trễ sau nội
        // dung (nhấp nháy rất khó chịu khi trang vừa tải).
        var ghiChu = await _uow.DocumentNotes.GetByDocumentAsync(query.UserId, query.DocumentId, ct);

        var totalPages = ReaderPagination.TotalPages(chunks.Count, ChunksPerPage);
        var page = ReaderPagination.ClampPage(query.Page, totalPages);

        return Result<DocumentReaderDto>.Success(new DocumentReaderDto
        {
            DocumentId  = doc.Id,
            Title       = doc.Title,
            Summary     = doc.Summary,
            Page        = page,
            TotalPages  = totalPages,
            TotalChunks = chunks.Count,
            Chunks      = chunks
                .Skip(page * ChunksPerPage)
                .Take(ChunksPerPage)
                .Select(c => new ReaderChunkDto
                {
                    ChunkIndex = c.ChunkIndex,
                    Content = c.Content,
                    // Ngữ cảnh tối thiểu ("Trích từ «tên tài liệu».") không nói thêm gì người đọc chưa biết ⇒ không hiện.
                    SearchContext = string.IsNullOrWhiteSpace(c.Context) || c.Context == ContextualRetrieval.Compose(doc.Title, null)
                        ? null : c.Context
                })
                .ToList(),

            // 🆕 (2026-09-03, đợt 5) Ghi chú của người học trên tài liệu này.
            Notes = ghiChu
                .Select(n => Commands.SaveDocumentNoteCommandHandler.ToDto(n, chunks.Count))
                .ToList(),

            NoteCountByChunk = ghiChu
                .GroupBy(n => n.ChunkIndex)
                .ToDictionary(g => g.Key, g => g.Count()),

            Toc = ReaderFormat.BuildToc(chunks.Select(c => (c.ChunkIndex, c.Content)).ToList(), ChunksPerPage),
            // 🔧 (2026-11-30, đợt 47) Tài liệu không có tệp gốc (tài liệu mẫu) thì không hiện dải "đọc theo cách cũ" và nút
            // "Xử lý lại": dải đó hứa một cách sửa mà tài liệu này không làm được, bấm vào chỉ biến nó thành tài liệu lỗi.
            LegacyFormat = doc.TextFormatVersion < Zenith.Domain.Entities.Document.CurrentTextFormat
                           && Commands.ReprocessRules.HasSourceFile(doc.FilePath),
            CanReprocess = doc.UserId == query.UserId && Commands.ReprocessRules.HasSourceFile(doc.FilePath)
        });
    }
}

/// <summary>
/// Phép tính phân trang, tách riêng thành hàm thuần để test được — và vì đây đúng là loại
/// phép tính hay sai lệch một đơn vị (off-by-one) mà mắt người đọc mã rất khó bắt.
/// </summary>
public static class ReaderPagination
{
    /// <summary>Số trang cần để chứa hết <paramref name="totalChunks"/> đoạn.</summary>
    public static int TotalPages(int totalChunks, int perPage)
    {
        if (totalChunks <= 0 || perPage <= 0) return 1;   // luôn có ít nhất một trang để hiển thị
        return (totalChunks + perPage - 1) / perPage;      // phép chia làm tròn LÊN
    }

    /// <summary>
    /// Kẹp số trang vào khoảng hợp lệ. Người dùng sửa tay tham số trên thanh địa chỉ là chuyện
    /// bình thường; đưa họ về trang gần nhất còn hợp lệ tốt hơn hẳn một trang lỗi.
    /// </summary>
    public static int ClampPage(int page, int totalPages)
    {
        if (totalPages <= 0) return 0;
        return Math.Clamp(page, 0, totalPages - 1);
    }
}
