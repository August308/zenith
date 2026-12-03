using Zenith.Domain.Entities;
using Zenith.Domain.Enums;

namespace Zenith.Domain.Interfaces.Repositories;

public interface IDocumentRepository : IRepository<Document>
{
    Task<IReadOnlyList<Document>> GetByUserIdAsync(Guid userId, CancellationToken ct = default);
    Task<Document?> GetWithChunksAsync(Guid documentId, CancellationToken ct = default);

    /// <summary>
    /// 🆕 (2026-12-03, đợt 48) Gỡ liên kết Quiz / ChatSession / Flashcard khỏi tài liệu sắp xoá (DocumentId = null),
    /// theo cách để lần SaveChanges kế tiếp chạy UPDATE TRƯỚC DELETE. Ba khoá ngoại này là NoAction (giữ quiz,
    /// phiên hỏi đáp, thẻ lại khi xoá tài liệu), nên thứ tự câu lệnh quyết định xoá được hay lỗi khoá ngoại.
    /// </summary>
    Task DetachDependentsAsync(Guid documentId, CancellationToken ct = default);

    /// <summary>
    /// 🆕 (2026-11-17, đợt 42) Tài liệu + đoạn văn CHỈ ĐỂ ĐỌC (trình đọc, dàn ý, màn Đọc + hỏi) — vẫn một câu SQL,
    /// nhưng chỉ mang những cột các màn đó dùng.
    ///
    /// Trả về thực thể KHÔNG được theo dõi và THIẾU CỘT: chỉ có Id, UserId, CourseId, Title, Summary, Status,
    /// TextFormatVersion và đoạn văn (Id, DocumentId, ChunkIndex, Content, Context). StudyBriefJson, MindMapJson,
    /// AudioOverviewJson, FilePath… luôn rỗng ⇒ KHÔNG dùng để sửa rồi lưu, cũng không dùng cho màn cần các cột đó —
    /// những chỗ ấy vẫn gọi <see cref="GetWithChunksAsync"/>.
    /// </summary>
    Task<Document?> GetForReadingAsync(Guid documentId, CancellationToken ct = default);
    Task AddChunkAsync(DocumentChunk chunk, CancellationToken ct = default);
    Task DeleteChunksAsync(Guid documentId, CancellationToken ct = default);

    /// <summary>
    /// 🆕 (2026-09-01) Lấy kho đoạn văn để chấm điểm BM25 (nhánh từ khoá của tìm kiếm lai).
    ///
    /// Trả về ĐOẠN THÔ chứ không tìm sẵn, vì BM25 cần biết cả kho mới tính được IDF — xem
    /// giải thích trong Bm25Ranker.cs. Nếu chỉ lấy các đoạn khớp LIKE thì IDF sai lệch nặng
    /// (mọi đoạn đều chứa từ khoá ⇒ IDF ≈ 0 ⇒ điểm vô nghĩa).
    ///
    /// <paramref name="documentId"/> null nghĩa là tìm trên toàn bộ tài liệu ĐÃ SẴN SÀNG của
    /// người dùng. <paramref name="maxChunks"/> chặn trên số dòng đọc lên để một người có
    /// hàng nghìn đoạn cũng không làm treo một lượt chat.
    /// </summary>
    /// <param name="containsExpression">
    /// 🆕 (2026-09-04, đợt 6) Biểu thức cho chỉ mục toàn văn của SQL Server, do
    /// <c>FullTextQuery.Build</c> dựng. Có giá trị ⇒ kho đoạn được LỌC TRƯỚC bằng chỉ mục nên
    /// phủ được mọi tài liệu; null ⇒ giữ nguyên hành vi cũ (đọc lên rồi cắt theo tài liệu).
    ///
    /// Vì sao là tham số CÓ THỂ NULL chứ không phải một phương thức thứ hai: hai đường phải
    /// trả về CÙNG một thứ (danh sách đoạn thô cho BM25 chấm) và nơi gọi không nên phải biết
    /// máy chủ có bật toàn văn hay không — đó là chi tiết hạ tầng, đúng chỗ của repository.
    /// </param>
    Task<IReadOnlyList<DocumentChunk>> GetChunksForKeywordSearchAsync(
        Guid userId, Guid? documentId, int maxChunks,
        string? containsExpression = null, CancellationToken ct = default);

    /// <summary>
    /// 🆕 (2026-09-01, đợt 2) Lấy đúng MỘT đoạn theo (tài liệu, số thứ tự) — phục vụ tính năng
    /// bấm vào chip "Đoạn #3" dưới câu trả lời của AI để xem nguyên văn đoạn đã được dùng.
    /// Trả null nếu không có đoạn đó (tài liệu đã bị xoá, hoặc chỉ số nằm ngoài phạm vi).
    /// </summary>
    Task<DocumentChunk?> GetChunkAsync(Guid documentId, int chunkIndex, CancellationToken ct = default);

    /// <summary>
    /// 🆕 (2026-10-07, đợt 23) Kho đoạn cho nhánh từ khoá khi hỏi đáp trên CẢ MỘT KHOÁ HỌC:
    /// mọi đoạn của các tài liệu đã sẵn sàng thuộc khoá đó, bất kể ai tải lên.
    /// ⚠️ KHÔNG kiểm quyền đọc — nơi gọi (RagRetrievalService) lọc lại theo danh sách tài liệu
    /// người hỏi được phép đọc.
    /// </summary>
    Task<IReadOnlyList<DocumentChunk>> GetChunksForCourseKeywordSearchAsync(
        Guid courseId, int maxChunks, string? containsExpression = null, CancellationToken ct = default);
}
