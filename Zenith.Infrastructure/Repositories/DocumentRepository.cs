using Zenith.Application.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Zenith.Domain.Entities;
using Zenith.Domain.Enums;
using Zenith.Domain.Interfaces.Repositories;
using Zenith.Infrastructure.Data;

namespace Zenith.Infrastructure.Repositories;

public class DocumentRepository : BaseRepository<Document>, IDocumentRepository
{
    private readonly ILogger<DocumentRepository> _logger;

    // 🆕 (2026-11-16, đợt 41) Bộ nhớ đệm đọc của request — xem RequestReadCache.
    private readonly RequestReadCache? _cache;
    private static readonly Type[] PhuThuocTaiLieu = { typeof(Document) };

    public DocumentRepository(AppDbContext db, ILogger<DocumentRepository> logger, RequestReadCache? cache = null) : base(db)
    {
        _logger = logger;
        _cache = cache;
    }
    // 🔧 (2026-11-16, đợt 41) Nhớ trong request: Bảng điều khiển + huy hiệu, Hồ sơ + huy hiệu đều đọc danh sách này hai
    // lần. Bản theo dõi (tracked) giữ nguyên — ReprocessDocumentCommand sửa thẳng các phần tử rồi lưu; lưu xong thì
    // UnitOfWork xoá mục này (Document đổi), lần đọc sau ra bản mới.
    public Task<IReadOnlyList<Document>> GetByUserIdAsync(Guid userId, CancellationToken ct = default)
    {
        async Task<IReadOnlyList<Document>> Nap()
            => await _set.Where(d => d.UserId == userId).OrderByDescending(d => d.CreatedAt).ToListAsync(ct);
        return _cache is null ? Nap() : _cache.GetOrLoadAsync("tai-lieu-cua:" + userId.ToString("N"), PhuThuocTaiLieu, Nap);
    }
    public async Task<Document?> GetWithChunksAsync(Guid documentId, CancellationToken ct = default)
        => await _set.Include(d => d.Chunks).FirstOrDefaultAsync(d => d.Id == documentId, ct);

    /// <summary>
    /// 🆕 (2026-12-03, đợt 48) Xem IDocumentRepository.DetachDependentsAsync.
    ///
    /// ━━ VÌ SAO PHẢI TẢI KÈM THEO DÕI ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
    /// Bản cũ (trong DeleteDocumentCommandHandler) đọc bằng FindAsync — AsNoTracking — rồi gắn lại bằng Update(). Update
    /// coi giá trị HIỆN TẠI là giá trị gốc, nên EF không biết các dòng đó TỪNG trỏ vào tài liệu: không có cạnh phụ thuộc
    /// nào giữa "UPDATE Quizzes" và "DELETE Documents", và EF xếp câu DELETE lên trước. Câu DELETE chạy khi quiz vẫn còn
    /// trỏ vào tài liệu ⇒ vi phạm khoá ngoại ⇒ HTTP 500 — tức là xoá tài liệu nào đã có quiz, thẻ hay phiên hỏi đáp
    /// đều hỏng (bắt được nhờ test quét POST đợt 48). Tải KÈM theo dõi thì EF giữ giá trị gốc = documentId, thấy phụ
    /// thuộc và tự đưa UPDATE lên trước, vẫn trong MỘT lần SaveChanges (một giao dịch ngầm) — không cần giao dịch
    /// tường minh, thứ mà EnableRetryOnFailure của SQL Server không cho mở tuỳ ý.
    /// </summary>
    public async Task DetachDependentsAsync(Guid documentId, CancellationToken ct = default)
    {
        foreach (var q in await _db.Quizzes.Where(x => x.DocumentId == documentId).ToListAsync(ct)) q.DocumentId = null;
        foreach (var s in await _db.ChatSessions.Where(x => x.DocumentId == documentId).ToListAsync(ct)) s.DocumentId = null;
        foreach (var f in await _db.Flashcards.Where(x => x.DocumentId == documentId).ToListAsync(ct)) f.DocumentId = null;
    }

    /// <summary>
    /// 🆕 (2026-11-17, đợt 42) Xem IDocumentRepository.GetForReadingAsync.
    ///
    /// ━━ VÌ SAO KHÔNG DÙNG LẠI GetWithChunksAsync ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
    /// Include(Chunks) dịch thành MỘT câu JOIN: mỗi đoạn văn là một dòng, và MỖI dòng mang lại TOÀN BỘ cột của tài
    /// liệu. Tài liệu 86 đoạn (cỡ tài liệu thật của August) thì Summary, StudyBriefJson… bị gửi lặp 86 lần từ Somee về
    /// Render; tạo thêm sơ đồ tư duy (MindMapJson, tối đa hơn 40 nghìn ký tự) và tổng quan âm thanh (AudioOverviewJson,
    /// tối đa ~17 nghìn ký tự) thì mỗi lần mở trình đọc phải kéo thêm cỡ vài MB chỉ để bỏ đi — mà đó lại đúng là tài
    /// liệu được mở nhiều nhất khi demo. SQL Server gửi nvarchar 2 byte/ký tự.
    ///
    /// ĐO bằng chính hai câu SQL trên tài liệu mẫu 86 đoạn (đoạn 1.500 ký tự + ngữ cảnh 250, tóm tắt 1.000, bản tóm
    /// lược 4.000): bản cũ trả 1.207 KB, bản này 491 KB; khi tài liệu có thêm sơ đồ (15.000 ký tự) + âm thanh
    /// (10.000 ký tự): bản cũ 5.406 KB, bản này vẫn 491 KB. Các trường màn đọc dùng giống hệt nhau.
    ///
    /// Bản này chọn ĐÚNG các cột ba màn đọc dùng (đối chiếu GetDocumentReaderQuery, GetDocumentOutlineQuery,
    /// CourseRules.CanReadDocumentAsync) ⇒ vẫn MỘT lượt đi-về CSDL như cũ, nhưng phần lặp trên mỗi dòng chỉ còn vài
    /// cột ngắn + Summary. Đổi sang AsSplitQuery cũng hết lặp nhưng tốn thêm một lượt đi-về (~0,19 s đo trên Render)
    /// cho mọi lần mở — với tài liệu chưa có sơ đồ/âm thanh thì còn chậm hơn bản cũ.
    ///
    /// Không theo dõi (projection) ⇒ còn bớt được việc ChangeTracker dò 86 thực thể khi màn Đọc + hỏi gọi
    /// SaveChangesAsync cho phiên chat ngay sau đó.
    /// </summary>
    public async Task<Document?> GetForReadingAsync(Guid documentId, CancellationToken ct = default)
        => await _set
            .Where(d => d.Id == documentId)
            .Select(d => new Document
            {
                Id = d.Id,
                UserId = d.UserId,
                CourseId = d.CourseId,
                Title = d.Title,
                Summary = d.Summary,
                Status = d.Status,
                TextFormatVersion = d.TextFormatVersion,
                // 🆕 (2026-11-30, đợt 47) Màn đọc cần biết tài liệu có tệp gốc không (ReprocessRules.HasSourceFile). Một
                // đường dẫn Cloudinary ~110 ký tự lặp trên mỗi dòng: 86 đoạn ≈ 19 KB, nhỏ so với 491 KB của cả câu.
                FilePath = d.FilePath,
                Chunks = d.Chunks
                    .OrderBy(c => c.ChunkIndex)
                    .Select(c => new DocumentChunk
                    {
                        Id = c.Id,
                        DocumentId = c.DocumentId,
                        ChunkIndex = c.ChunkIndex,
                        Content = c.Content,
                        Context = c.Context
                    })
                    .ToList()
            })
            .FirstOrDefaultAsync(ct);
    public async Task AddChunkAsync(DocumentChunk chunk, CancellationToken ct = default)
        => await _db.DocumentChunks.AddAsync(chunk, ct);
    public async Task DeleteChunksAsync(Guid documentId, CancellationToken ct = default)
    {
        var chunks = await _db.DocumentChunks.Where(c => c.DocumentId == documentId).ToListAsync(ct);
        _db.DocumentChunks.RemoveRange(chunks);
    }

    /// <summary>
    /// 🆕 (2026-09-04, đợt 6) Kết quả dò xem máy chủ có chỉ mục toàn văn dùng được không.
    ///
    /// Vì sao NHỚ LẠI (cache) trong một trường static: câu trả lời không đổi trong suốt vòng
    /// đời tiến trình (cài đặt Full-Text Search là việc của quản trị, không phải việc chạy
    /// lúc nào cũng được), còn repository thì Scoped — hỏi lại ở MỖI lượt chat là thêm một
    /// lượt đi cơ sở dữ liệu cho một câu trả lời đã biết.
    ///
    /// null = chưa dò lần nào. Không dùng lock: hai luồng cùng dò trong giây đầu tiên chỉ
    /// tốn thêm đúng một truy vấn rẻ và cùng ghi ra một giá trị — khoá ở đây đắt hơn cái nó
    /// bảo vệ.
    /// </summary>
    private static bool? _coChiMucToanVan;

    /// <summary>
    /// Máy chủ này có bật Full-Text Search VÀ đã tạo chỉ mục trên DocumentChunks chưa.
    ///
    /// ⚠️ PHẢI kiểm cả hai. SQL Server Express KHÔNG cài Full-Text Search mặc định — người
    /// chấm cài lại dự án trên máy của họ rất có thể không có nó. Gọi CONTAINSTABLE khi thiếu
    /// chỉ mục thì ném lỗi và LÀM HỎNG CẢ LƯỢT CHAT, chứ không phải chỉ mất một nhánh tìm
    /// kiếm. Dò trước rồi lùi về đường cũ là cách duy nhất để tính năng này không biến thành
    /// một yêu cầu cài đặt bắt buộc.
    /// </summary>
    private async Task<bool> CoChiMucToanVanAsync(CancellationToken ct)
    {
        if (_coChiMucToanVan.HasValue) return _coChiMucToanVan.Value;

        try
        {
            // Dùng SqlQueryRaw thay vì tự mở kết nối và tạo DbCommand: EF tự lo vòng đời kết
            // nối. Bản viết tay trước đó gọi OpenConnectionAsync mà không đóng lại — đúng kiểu
            // rò rỉ chỉ lộ ra khi tải nặng.
            //
            // Bí danh cột PHẢI là "Value": đó là tên mà SqlQueryRaw<T> mong đợi cho kiểu vô
            // hướng ở EF Core 8, thiếu nó thì ném lúc chạy chứ không phải lúc biên dịch.
            // 🔧 (2026-09-04) OBJECTPROPERTY thay cho sys.fulltext_indexes.
            //
            // Các khung nhìn danh mục siêu dữ liệu của SQL Server bị LỌC THEO QUYỀN: một tài
            // khoản ứng dụng không có VIEW DEFINITION trên bảng sẽ nhận về KHÔNG DÒNG NÀO —
            // không lỗi, không cảnh báo. Kết luận khi đó là "không có chỉ mục" dù chỉ mục vẫn
            // ở đó, và try/catch không giúp gì vì chẳng có ngoại lệ nào để bắt. Triển khai
            // theo nguyên tắc đặc quyền tối thiểu (đúng thứ nên làm) sẽ tự tắt tính năng này.
            // OBJECTPROPERTY trả 0/1 cho mọi tài khoản đọc được bảng.
            const string sqlDo = @"
SELECT CASE WHEN SERVERPROPERTY('IsFullTextInstalled') = 1
             AND OBJECTPROPERTY(OBJECT_ID('dbo.DocumentChunks'), 'TableHasActiveFulltextIndex') = 1
            THEN 1 ELSE 0 END AS Value";

            // 🔧 (2026-12-03, đợt 48) ToListAsync rồi mới lấy phần tử đầu: câu dò luôn trả đúng MỘT dòng, nhưng ghép
            // FirstOrDefault lên SqlQueryRaw làm EF bọc thêm TOP(1) không ORDER BY và ghi cảnh báo "unpredictable
            // results" vào nhật ký mỗi lần khởi động — cảnh báo giả dễ che mất cảnh báo thật.
            var co = (await _db.Database.SqlQueryRaw<int>(sqlDo).ToListAsync(ct)).FirstOrDefault();
            _coChiMucToanVan = co == 1;
        }
        catch (Exception ex)
        {
            // 🔧 (2026-09-04) KHÔNG ghi vào bộ nhớ đệm khi truy vấn NÉM.
            //
            // Bản trước gán _coChiMucToanVan = false trong catch. Vì trường đó là static và
            // sống hết vòng đời tiến trình, một trục trặc THOÁNG QUA — hết thời gian chờ lúc
            // máy chủ vừa khởi động, một lần rớt kết nối, một lần chuyển dự phòng — sẽ TẮT
            // VĨNH VIỄN đường nhanh cho tới lần khởi động lại sau. Và vì không có gì được
            // ghi lại, không ai biết vì sao tìm kiếm chậm đi.
            //
            // Chỉ NHỚ câu trả lời khi truy vấn thật sự chạy xong. Ném thì trả false cho lượt
            // này thôi, lượt sau dò lại — dò lại chỉ tốn một truy vấn rất rẻ.
            _logger.LogWarning(ex,
                "Không dò được chỉ mục toàn văn, lượt này dùng đường cũ (sẽ dò lại ở lượt sau)");
            return false;
        }

        // Ghi lại KẾT QUẢ THẬT chỉ khi truy vấn không ném — xem chú thích trong catch.
        if (_coChiMucToanVan == false)
            _logger.LogInformation(
                "Chỉ mục toàn văn không sẵn sàng (Full-Text Search chưa cài, hoặc migration " +
                "20260904000000_FullTextSearchIndex chạy khi tính năng chưa được cài). " +
                "Tìm theo từ khoá vẫn hoạt động bằng đường đọc-lên-rồi-chấm-BM25.");

        return _coChiMucToanVan.Value;
    }

    /// <summary>
    /// 🆕 (2026-09-01) Kho đoạn cho nhánh BM25 của tìm kiếm lai.
    ///
    /// AsNoTracking: các đoạn này chỉ để ĐỌC và chấm điểm, không bao giờ bị sửa trong luồng
    /// chat. Bật theo dõi thay đổi cho vài trăm thực thể mỗi lượt hỏi là chi phí thuần tuý
    /// lãng phí — EF phải chụp ảnh trạng thái từng thực thể để so sánh về sau.
    ///
    /// Lọc theo UserId (qua bảng Documents) là ràng buộc BẢO MẬT, không phải tối ưu: thiếu nó
    /// thì một người dùng có thể nhận về nội dung tài liệu của người khác trong câu trả lời.
    /// Nhánh vector đã có ràng buộc tương đương qua bộ lọc documentId của Qdrant, nhánh mới
    /// này phải tự bảo đảm điều đó cho chính nó. ĐƯỜNG TOÀN VĂN Ở DƯỚI PHẢI GIỮ ĐÚNG RÀNG
    /// BUỘC ĐÓ — xem mệnh đề WHERE trong LocBangToanVanAsync.
    /// </summary>
    public async Task<IReadOnlyList<DocumentChunk>> GetChunksForKeywordSearchAsync(
        Guid userId, Guid? documentId, int maxChunks,
        string? containsExpression = null, CancellationToken ct = default)
    {
        // ── Đường NHANH: lọc trước bằng chỉ mục toàn văn ───────────────────────────────────
        if (!string.IsNullOrWhiteSpace(containsExpression) && await CoChiMucToanVanAsync(ct))
        {
            var loc = await LocBangToanVanAsync(userId, documentId, maxChunks, containsExpression!, ct);

            // PHÂN BIỆT null với RỖNG — đây là chỗ dễ viết sai nhất của cả hàm:
            //   • null  = truy vấn toàn văn KHÔNG CHẠY ĐƯỢC (mọi từ khoá rơi vào danh sách từ
            //             bỏ qua của SQL Server, chỉ mục đang dựng lại...). Phải lùi về đường
            //             cũ, nếu không thì nhánh từ khoá mất hẳn mà không ai biết.
            //   • rỗng  = truy vấn CHẠY XONG và không đoạn nào chứa từ khoá. Đây là câu trả
            //             lời đúng; chạy tiếp đường cũ chỉ để BM25 chấm ra 0 điểm cho vài trăm
            //             đoạn là lãng phí thuần tuý.
            if (loc != null) return loc;
        }

        var query = from chunk in _db.DocumentChunks.AsNoTracking()
                    join doc in _set.AsNoTracking() on chunk.DocumentId equals doc.Id
                    where doc.UserId == userId && doc.Status == DocumentStatus.Ready
                    select new { chunk, doc };

        if (documentId.HasValue)
            query = query.Where(x => x.chunk.DocumentId == documentId.Value);

        // 🔧 (2026-09-03) Sắp theo NGÀY TẢI LÊN GIẢM DẦN, không theo DocumentId.
        //
        // Bản cũ sắp theo DocumentId — tức là theo thứ tự GUID, một thứ tự hoàn toàn ngẫu
        // nhiên và không có ý nghĩa gì. Vì có .Take(maxChunks) cắt phía sau, hệ quả là: người
        // dùng có nhiều tài liệu thì nhánh BM25 CHỈ BAO GIỜ nhìn thấy đoạn của vài tài liệu
        // "may mắn" đứng đầu bảng GUID, còn các tài liệu còn lại KHÔNG BAO GIỜ tìm được bằng
        // từ khoá. Lỗi này im lặng tuyệt đối: không ném, không log, chỉ là kết quả tìm kiếm
        // thiếu mà không ai biết là thiếu.
        //
        // Sắp theo CreatedAt giảm dần thì phần bị cắt là các tài liệu CŨ NHẤT — vẫn là cắt,
        // nhưng cắt theo một tiêu chí có nghĩa và đoán trước được: sinh viên gần như luôn hỏi
        // về tài liệu vừa tải lên. ThenBy(DocumentId) để hai tài liệu cùng dấu thời gian vẫn
        // cho thứ tự tất định.
        //
        // ⚠️ GIỚI HẠN CÒN LẠI (có ý thức): đây vẫn là cắt theo tài liệu chứ không phải lấy
        // đều mỗi tài liệu một ít. Muốn triệt để thì cần PARTITION BY hoặc chỉ mục full-text
        // của SQL Server — cả hai đều vượt phạm vi đồ án. Nhánh VECTOR không có giới hạn này
        // (Qdrant tìm trên toàn bộ), nên tìm kiếm lai vẫn phủ được mọi tài liệu.
        return await query
            .OrderByDescending(x => x.doc.CreatedAt)
            .ThenBy(x => x.chunk.DocumentId)
            .ThenBy(x => x.chunk.ChunkIndex)
            .Take(Math.Max(1, maxChunks))
            .Select(x => x.chunk)
            .ToListAsync(ct);
    }

    /// <summary>
    /// 🆕 (2026-09-04, đợt 6) Lọc đoạn bằng CONTAINSTABLE.
    /// Trả null nghĩa là KHÔNG chạy được (nơi gọi phải lùi về đường cũ); rỗng nghĩa là chạy
    /// xong và không khớp đoạn nào.
    /// </summary>
    private async Task<IReadOnlyList<DocumentChunk>?> LocBangToanVanAsync(
        Guid userId, Guid? documentId, int maxChunks, string containsExpression, CancellationToken ct)
    {
        try
        {
            // ⚠️ CONTAINSTABLE KHÔNG nhận tên bảng qua tham số — tên bảng và tên cột buộc phải
            // viết thẳng vào câu lệnh. Nhưng cả hai đều là HẰNG SỐ trong mã nguồn này, không
            // có gì từ người dùng đi vào đó. Ba giá trị từ bên ngoài (biểu thức tìm kiếm, số
            // dòng, userId) đều đi qua THAM SỐ.
            //
            // Riêng biểu thức tìm kiếm còn được lọc bằng danh sách trắng ở FullTextQuery.Sanitize
            // TRƯỚC khi tới đây — không phải để chống SQL injection (tham số đã lo việc đó) mà
            // để nó không làm CONTAINSTABLE ném lỗi cú pháp, thứ sẽ giết cả lượt chat.
            const string sql = @"
SELECT TOP (@maxChunks) c.*
FROM CONTAINSTABLE(dbo.DocumentChunks, Content, @terms) AS ft
JOIN dbo.DocumentChunks AS c ON c.Id = ft.[KEY]
JOIN dbo.Documents      AS d ON d.Id = c.DocumentId
WHERE d.UserId = @userId
  AND d.Status = @readyStatus
  AND (@documentId IS NULL OR c.DocumentId = @documentId)
ORDER BY ft.RANK DESC, c.DocumentId, c.ChunkIndex";

            var thamSo = new[]
            {
                new Microsoft.Data.SqlClient.SqlParameter("@maxChunks",  Math.Max(1, maxChunks)),
                new Microsoft.Data.SqlClient.SqlParameter("@terms",      containsExpression),
                new Microsoft.Data.SqlClient.SqlParameter("@userId",     userId),
                new Microsoft.Data.SqlClient.SqlParameter("@readyStatus", (int)DocumentStatus.Ready),
                // KIỂU tường minh, không để ADO.NET tự suy. Với DBNull mà không nói kiểu,
                // nó suy ra NVarChar, trong khi lượt gọi có giá trị lại là UniqueIdentifier —
                // hai kiểu cho cùng một câu lệnh nghĩa là hai bản kế hoạch thực thi và một
                // phép ép kiểu ngầm nvarchar → uniqueidentifier. Chưa ném hôm nay, nhưng là
                // đúng loại mìn hẹn giờ không cần thiết.
                new Microsoft.Data.SqlClient.SqlParameter(
                    "@documentId", System.Data.SqlDbType.UniqueIdentifier)
                {
                    Value = documentId.HasValue ? documentId.Value : (object)DBNull.Value
                }
            };

            // AsNoTracking cùng lý do với đường cũ: các đoạn này chỉ để đọc và chấm điểm.
            // ORDER BY ft.RANK ở đây CHỈ để chọn tập ứng viên khi phải cắt — thứ hạng cuối
            // cùng vẫn do BM25 quyết định (xem FullTextQuery, phần "vì sao vẫn giữ BM25").
            return await _db.DocumentChunks
                .FromSqlRaw(sql, thamSo)
                .AsNoTracking()
                .ToListAsync(ct);
        }
        catch (Microsoft.Data.SqlClient.SqlException)
        {
            // Ca thật hay gặp nhất: MỌI từ khoá đều nằm trong danh sách từ bỏ qua của SQL
            // Server ("what is the"), khi đó CONTAINSTABLE ném lỗi 7619 thay vì trả 0 dòng.
            // Cũng có thể chỉ mục đang được dựng lại sau khi nạp tài liệu mới.
            //
            // Chỉ bắt SqlException chứ không bắt Exception: một OperationCanceledException
            // (người dùng đóng tab) PHẢI được truyền lên để lượt xử lý dừng hẳn, chứ không
            // được biến thành "lùi về đường cũ" rồi chạy tiếp một truy vấn nặng nữa.
            return null;
        }
    }

    /// <summary>
    /// 🆕 (2026-09-01, đợt 2) Một đoạn cụ thể của một tài liệu.
    /// ⚠️ KHÔNG kiểm quyền sở hữu ở đây — đó là việc của tầng Application
    /// (GetDocumentChunkQueryHandler), giữ đúng ranh giới: repository chỉ lấy dữ liệu.
    /// </summary>
    public async Task<DocumentChunk?> GetChunkAsync(Guid documentId, int chunkIndex, CancellationToken ct = default)
        => await _db.DocumentChunks.AsNoTracking()
            .FirstOrDefaultAsync(c => c.DocumentId == documentId && c.ChunkIndex == chunkIndex, ct);

    /// <summary>
    /// 🆕 (2026-10-07, đợt 23) Bản theo KHOÁ HỌC của GetChunksForKeywordSearchAsync — cùng hai
    /// đường (toàn văn trước, đọc-lên-rồi-cắt sau), chỉ khác điều kiện lọc: theo Documents.CourseId
    /// thay vì theo chủ sở hữu.
    ///
    /// Viết thành hàm riêng thay vì thêm tham số vào hàm cũ: hàm cũ mang ràng buộc BẢO MẬT
    /// "d.UserId = @userId" trong cả hai đường, và thêm một nhánh "hoặc theo khoá" vào đúng mệnh
    /// đề đó là cách dễ nhất để một ngày nào đó nới nhầm nó.
    /// </summary>
    public async Task<IReadOnlyList<DocumentChunk>> GetChunksForCourseKeywordSearchAsync(
        Guid courseId, int maxChunks, string? containsExpression = null, CancellationToken ct = default)
    {
        if (!string.IsNullOrWhiteSpace(containsExpression) && await CoChiMucToanVanAsync(ct))
        {
            try
            {
                const string sql = @"
SELECT TOP (@maxChunks) c.*
FROM CONTAINSTABLE(dbo.DocumentChunks, Content, @terms) AS ft
JOIN dbo.DocumentChunks AS c ON c.Id = ft.[KEY]
JOIN dbo.Documents      AS d ON d.Id = c.DocumentId
WHERE d.CourseId = @courseId
  AND d.Status = @readyStatus
ORDER BY ft.RANK DESC, c.DocumentId, c.ChunkIndex";

                var thamSo = new[]
                {
                    new Microsoft.Data.SqlClient.SqlParameter("@maxChunks",   Math.Max(1, maxChunks)),
                    new Microsoft.Data.SqlClient.SqlParameter("@terms",       containsExpression),
                    new Microsoft.Data.SqlClient.SqlParameter("@courseId",    courseId),
                    new Microsoft.Data.SqlClient.SqlParameter("@readyStatus", (int)DocumentStatus.Ready)
                };

                return await _db.DocumentChunks.FromSqlRaw(sql, thamSo).AsNoTracking().ToListAsync(ct);
            }
            catch (Microsoft.Data.SqlClient.SqlException)
            {
                // Cùng lý do với LocBangToanVanAsync: mọi từ khoá là từ bỏ qua, hoặc chỉ mục đang
                // dựng lại ⇒ rơi xuống đường đọc-lên bên dưới.
            }
        }

        var query = from chunk in _db.DocumentChunks.AsNoTracking()
                    join doc in _set.AsNoTracking() on chunk.DocumentId equals doc.Id
                    where doc.CourseId == courseId && doc.Status == DocumentStatus.Ready
                    select new { chunk, doc };

        return await query
            .OrderByDescending(x => x.doc.CreatedAt)
            .ThenBy(x => x.chunk.DocumentId)
            .ThenBy(x => x.chunk.ChunkIndex)
            .Take(Math.Max(1, maxChunks))
            .Select(x => x.chunk)
            .ToListAsync(ct);
    }
}
