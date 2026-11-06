using Zenith.Application.Features.Courses;
using Zenith.Application.Common;
using Zenith.Application.Common.DTOs.Document;
using Zenith.Domain.Entities;
using Zenith.Domain.Interfaces;

namespace Zenith.Application.Features.Documents.Commands;

/// <summary>
/// 🆕 (2026-09-03, đợt 5) Tạo hoặc sửa một ghi chú.
///
/// Một lệnh cho cả hai việc: NoteId null nghĩa là tạo mới, có giá trị nghĩa là sửa. Tách thành
/// hai lệnh sẽ nhân đôi toàn bộ phần kiểm quyền và chuẩn hoá — mà hai phần đó phải giống hệt
/// nhau ở cả hai đường, nếu không thì đường sửa sẽ thành lỗ hổng bỏ qua kiểm tra.
/// </summary>
public class SaveDocumentNoteCommand
{
    public Guid UserId { get; set; }
    public Guid DocumentId { get; set; }
    public Guid? NoteId { get; set; }
    public int ChunkIndex { get; set; }
    public string SelectedText { get; set; } = string.Empty;
    public string? Content { get; set; }
    public string? ColorTag { get; set; }
}

public class SaveDocumentNoteCommandHandler
{
    private readonly IUnitOfWork _uow;
    public SaveDocumentNoteCommandHandler(IUnitOfWork uow) { _uow = uow; }

    public async Task<Result<DocumentNoteDto>> HandleAsync(
        SaveDocumentNoteCommand command, CancellationToken ct = default)
    {
        // Kiểm quyền sở hữu TÀI LIỆU trước tiên — nếu không, người dùng A tạo được ghi chú
        // trên tài liệu của B chỉ bằng cách đổi DocumentId trong request. Đây đúng là lớp lỗi
        // IDOR đã tìm thấy ở SubmitQuizCommand trong đợt rà soát.
        var doc = await _uow.Documents.GetByIdAsync(command.DocumentId, ct);
        if (doc == null || !await CourseRules.CanReadDocumentAsync(_uow, doc, command.UserId, ct))
            return Result<DocumentNoteDto>.NotFound("Không tìm thấy tài liệu");

        var boiDen = NoteRules.NormalizeSelectedText(command.SelectedText);
        var loi = NoteRules.Validate(boiDen, command.ChunkIndex);
        if (loi != null) return Result<DocumentNoteDto>.Failure(loi);

        DocumentNote note;

        if (command.NoteId.HasValue)
        {
            var hienCo = await _uow.DocumentNotes.GetByIdAsync(command.NoteId.Value, ct);

            // Kiểm CẢ HAI: ghi chú thuộc về người này VÀ thuộc về tài liệu đang mở. Thiếu vế
            // thứ hai thì có thể "chuyển" ghi chú của mình sang một tài liệu khác bằng cách
            // gửi DocumentId khác — vô hại với chính mình nhưng làm dữ liệu mâu thuẫn.
            if (hienCo == null || hienCo.UserId != command.UserId || hienCo.DocumentId != command.DocumentId)
                return Result<DocumentNoteDto>.NotFound("Không tìm thấy ghi chú");

            hienCo.Content  = NoteRules.NormalizeContent(command.Content);
            hienCo.ColorTag = NoteRules.NormalizeColorTag(command.ColorTag);
            // SelectedText và ChunkIndex KHÔNG đổi khi sửa: chúng là cái NEO. Cho phép đổi neo
            // qua đường sửa nghĩa là ghi chú có thể nhảy sang chỗ khác trong tài liệu mà người
            // dùng không hề bôi đen lại — muốn ghi chú chỗ khác thì tạo ghi chú mới.
            await _uow.DocumentNotes.UpdateAsync(hienCo, ct);
            note = hienCo;
        }
        else
        {
            note = new DocumentNote
            {
                UserId       = command.UserId,
                DocumentId   = command.DocumentId,
                ChunkIndex   = command.ChunkIndex,
                SelectedText = boiDen,
                Content      = NoteRules.NormalizeContent(command.Content),
                ColorTag     = NoteRules.NormalizeColorTag(command.ColorTag)
            };
            await _uow.DocumentNotes.AddAsync(note, ct);
        }

        await _uow.SaveChangesAsync(ct);

        return Result<DocumentNoteDto>.Success(ToDto(note, doc.TotalChunks), "Đã lưu ghi chú");
    }

    /// <summary>
    /// Dựng DTO. Đặt static + internal để GetDocumentReaderQuery dùng chung — hai nơi tự dựng
    /// DTO một kiểu là cách chắc chắn để chúng lệch nhau (bài học từ FlashcardMapper).
    /// 🔧 (2026-11-04, đợt 37) GetDocumentNotesQuery (nơi dùng chung cũ) đã xoá: đăng ký DI mà không controller nào gọi.
    /// </summary>
    internal static DocumentNoteDto ToDto(DocumentNote n, int totalChunks) => new()
    {
        Id               = n.Id,
        ChunkIndex       = n.ChunkIndex,
        SelectedText     = n.SelectedText,
        Preview          = NoteRules.Preview(n.SelectedText),
        Content          = n.Content,
        ColorTag         = n.ColorTag,
        ColorLabel       = NoteRules.ColorLabel(n.ColorTag),
        CreatedAt        = n.CreatedAt,
        AnchorStillValid = totalChunks <= 0 || n.ChunkIndex < totalChunks
    };
}

/// <summary>🆕 (2026-09-03, đợt 5) Xoá một ghi chú.</summary>
public class DeleteDocumentNoteCommand
{
    public Guid UserId { get; set; }
    public Guid NoteId { get; set; }
}

public class DeleteDocumentNoteCommandHandler
{
    private readonly IUnitOfWork _uow;
    public DeleteDocumentNoteCommandHandler(IUnitOfWork uow) { _uow = uow; }

    public async Task<Result<string>> HandleAsync(
        DeleteDocumentNoteCommand command, CancellationToken ct = default)
    {
        var note = await _uow.DocumentNotes.GetByIdAsync(command.NoteId, ct);

        // Trả NotFound chứ không phải Unauthorized khi ghi chú của người khác: nói
        // "không có quyền" là xác nhận cho kẻ dò rằng ghi chú đó tồn tại.
        if (note == null || note.UserId != command.UserId)
            return Result<string>.NotFound("Không tìm thấy ghi chú");

        await _uow.DocumentNotes.DeleteAsync(note, ct);
        await _uow.SaveChangesAsync(ct);

        return Result<string>.Success("Đã xoá ghi chú");
    }
}
