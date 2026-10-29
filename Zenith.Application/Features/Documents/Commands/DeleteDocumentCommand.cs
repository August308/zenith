using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using Zenith.Application.Common;
using Zenith.Application.Common.Interfaces;
using Zenith.Domain.Interfaces;

namespace Zenith.Application.Features.Documents.Commands;

public class DeleteDocumentCommand { public Guid DocumentId { get; set; } public Guid UserId { get; set; } }

public class DeleteDocumentCommandHandler
{
    private readonly IUnitOfWork _uow;
    private readonly IStorageService _storage;
    private readonly IVectorService _vector;
    private readonly ILogger<DeleteDocumentCommandHandler> _logger;
    private readonly Zenith.Application.Features.Chat.SemanticAnswerCache _cache;

    public DeleteDocumentCommandHandler(IUnitOfWork uow, IStorageService storage, IVectorService vector,
        Zenith.Application.Features.Chat.SemanticAnswerCache cache, ILogger<DeleteDocumentCommandHandler> logger)
    {
        _uow = uow; _storage = storage; _vector = vector; _cache = cache; _logger = logger;
    }

    /// <summary>
    /// 🔧 (2026-08-25) Trước đây throw NotImplementedException — controller chỉ show "Sẽ implement sau".
    /// 1. GetWithChunksAsync(documentId) → kiểm tra tồn tại + UserId match (không cho xóa doc người khác)
    /// 2. IVectorService.DeleteAsync(pointIds) — xóa vectors Qdrant (best-effort, không chặn xóa
    ///    document nếu Qdrant down — QdrantVectorService.DeleteAsync tự nuốt lỗi, log warning)
    /// 3. IStorageService.DeleteAsync(publicId) — xóa file Cloudinary (best-effort, bọc try/catch
    ///    riêng vì publicId phải suy ra ngược từ FilePath URL — xem ExtractCloudinaryPublicId)
    /// 4. Null hóa DocumentId trên Quiz/ChatSession/Flashcard liên quan TRƯỚC khi xóa Document —
    ///    bắt buộc với Quiz vì DocumentConfiguration khai báo OnDelete(NoAction) cho quan hệ
    ///    Document→Quiz (chủ đích "giữ lại quiz khi document bị xóa"), và NoAction sẽ làm SQL
    ///    Server từ chối xóa Document nếu còn Quiz nào trỏ tới nó (không tự SET NULL). Làm tương
    ///    tự cho ChatSession/Flashcard cho chắc — dù quan hệ đó dùng default (ClientSetNull) EF
    ///    Core convention, ClientSetNull CHỈ tự null hóa cho entity đang được TRACK trong context,
    ///    không tự làm ở tầng DB cho các dòng chưa load lên — load tường minh để chắc chắn không
    ///    vỡ FK constraint dù dùng behavior nào.
    /// 5. Xóa Document — Chunks cascade tự động (DocumentConfiguration: OnDelete(Cascade), Chunks
    ///    đã được track qua Include ở bước 1 nên EF cascade xóa luôn khi SaveChanges)
    /// 6. SaveChangesAsync
    /// </summary>
    public async Task<Result<string>> HandleAsync(DeleteDocumentCommand command, CancellationToken ct = default)
    {
        var document = await _uow.Documents.GetWithChunksAsync(command.DocumentId, ct);
        if (document == null) return Result<string>.NotFound("Không tìm thấy tài liệu");
        if (document.UserId != command.UserId) return Result<string>.Unauthorized("Bạn không có quyền xóa tài liệu này");

        // Bước 2: xóa vectors Qdrant (best-effort)
        var pointIds = document.Chunks.Where(c => !string.IsNullOrEmpty(c.QdrantPointId))
            .Select(c => c.QdrantPointId!).ToList();
        if (pointIds.Count > 0)
        {
            try { await _vector.DeleteAsync(pointIds, ct); }
            catch (Exception ex) { _logger.LogWarning(ex, "DeleteDocumentCommandHandler: xóa {Count} vector Qdrant thất bại cho document {DocId}", pointIds.Count, document.Id); }
        }

        // Bước 3: xóa file gốc trên Cloudinary (best-effort)
        try
        {
            var publicId = ExtractCloudinaryPublicId(document.FilePath);
            if (!string.IsNullOrEmpty(publicId))
                await _storage.DeleteAsync(publicId, ct);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "DeleteDocumentCommandHandler: xóa file Cloudinary thất bại cho document {DocId}", document.Id);
        }

        // Bước 4: null hóa FK ở các bảng liên quan (Quiz/ChatSession/Flashcard giữ lại, chỉ gỡ liên kết)
        var quizzes = await _uow.Quizzes.FindAsync(q => q.DocumentId == document.Id, ct);
        foreach (var quiz in quizzes) { quiz.DocumentId = null; await _uow.Quizzes.UpdateAsync(quiz, ct); }

        var sessions = await _uow.Chats.FindAsync(s => s.DocumentId == document.Id, ct);
        foreach (var session in sessions) { session.DocumentId = null; await _uow.Chats.UpdateAsync(session, ct); }

        var flashcards = await _uow.Flashcards.FindAsync(f => f.DocumentId == document.Id, ct);
        foreach (var card in flashcards) { card.DocumentId = null; await _uow.Flashcards.UpdateAsync(card, ct); }

        // Bước 5-6: xóa Document (Chunks cascade tự động vì đã track qua GetWithChunksAsync's Include)
        await _uow.Documents.DeleteAsync(document, ct);
        await _uow.SaveChangesAsync(ct);

        // Bước 7: 🔧 (2026-09-03) DỌN BỘ NHỚ ĐỆM NGỮ NGHĨA — bước bị thiếu.
        //
        // SemanticAnswerCache giữ câu trả lời tối đa 30 phút và chú thích của chính nó đã dặn
        // phải gọi Invalidate "khi tài liệu được xử lý lại HOẶC BỊ XOÁ", nhưng chỉ
        // DocumentProcessingJob làm. Hệ quả trước bản sửa: xoá tài liệu xong, hỏi lại câu cũ
        // trong vòng 30 phút vẫn nhận nguyên câu trả lời cũ KÈM chip nguồn trỏ tới đoạn đã
        // biến mất — bấm vào chip là NotFound. Người dùng thấy hệ thống "vẫn còn dữ liệu đã
        // xoá", một lỗi trông rất nặng dù thực chất chỉ là quên dọn đệm.
        //
        // Gọi hai lần vì đệm có hai không gian khoá: câu hỏi giới hạn trong một tài liệu, và
        // câu hỏi trên toàn bộ kho của người dùng (documentId = null) — câu sau cũng có thể
        // đã trích dẫn đoạn của tài liệu vừa xoá.
        _cache.Invalidate(command.UserId, document.Id);
        _cache.Invalidate(command.UserId, null);

        return Result<string>.Success("Đã xóa tài liệu");
    }

    /// <summary>
    /// Suy public_id ngược từ Cloudinary secure URL để gọi Destroy().
    /// URL dạng: https://res.cloudinary.com/{cloud}/raw/upload/v{version}/{folder}/{publicId}.{ext}
    /// CloudinaryStorageService.UploadAsync set PublicId KHÔNG có extension (folder truyền riêng),
    /// nên public_id đầy đủ cần cho Destroy = "{folder}/{publicId}" (không đuôi file).
    /// ⚠️ Cloudinary's raw-resource public_id/extension handling có vài biến thể tùy version SDK —
    /// đây là suy luận tốt nhất có thể làm mà không compile/test được với tài khoản Cloudinary thật
    /// (sandbox này không truy cập được ra ngoài để verify). Nếu xóa Cloudinary thất bại trong thực
    /// tế, đây là điểm đầu tiên cần kiểm tra lại — lỗi này chỉ gây rác file mồ côi trên Cloudinary,
    /// KHÔNG chặn việc xóa Document (đã bọc try/catch ở HandleAsync).
    /// </summary>
    private static string? ExtractCloudinaryPublicId(string secureUrl)
    {
        if (string.IsNullOrWhiteSpace(secureUrl)) return null;
        var match = Regex.Match(secureUrl, @"/upload/(?:v\d+/)?(?<publicId>.+?)(?:\.[a-zA-Z0-9]{1,10})?$");
        return match.Success ? match.Groups["publicId"].Value : null;
    }
}
