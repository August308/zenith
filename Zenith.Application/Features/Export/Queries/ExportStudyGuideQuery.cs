using Zenith.Application.Common;
using Zenith.Application.Features.Analysis.Queries;
using Zenith.Application.Features.Documents;
using Zenith.Domain.Interfaces;

namespace Zenith.Application.Features.Export.Queries;

public class ExportStudyGuideQuery
{
    public Guid UserId { get; set; }
    public Guid DocumentId { get; set; }
}

/// <summary>
/// 🆕 (2026-09-07, đợt 7) Xuất ĐỀ CƯƠNG ÔN TẬP của một tài liệu ra tệp Markdown.
///
/// ━━ VÌ SAO DỰNG LẠI MỤC LỤC Ở ĐÂY THAY VÌ GỌI GetDocumentOutlineQueryHandler ━━━━━
/// Handler kia trả về <c>OutlineNodeDto</c> — bản đã quy đổi cho giao diện, trong đó chỉ số
/// đoạn ĐÃ BỊ chuyển thành số TRANG của trình đọc. Đề cương lại cần đúng chỉ số ĐOẠN để gắn
/// ghi chú vào mục (ghi chú neo theo ChunkIndex). Gọi handler kia rồi quy ngược từ số trang
/// về chỉ số đoạn là nhân một phép làm tròn với chính nó — mỗi trang gồm 5 đoạn nên phép
/// ngược ấy chỉ khôi phục được đoạn đầu trang, và mọi ghi chú ở đoạn 2-5 của trang sẽ bị gắn
/// sai mục.
///
/// Nên ở đây gọi thẳng hàm THUẦN <see cref="DocumentOutline.Build"/> — cùng một nguồn sự
/// thật, chỉ khác chỗ dừng lại. Phần dễ sót (đếm đúng/sai theo chủ đề) vẫn đi qua
/// <see cref="GetWeaknessReportQueryHandler.BuildReport"/> như mọi nơi khác.
/// </summary>
public class ExportStudyGuideQueryHandler
{
    private readonly IUnitOfWork _uow;
    public ExportStudyGuideQueryHandler(IUnitOfWork uow) { _uow = uow; }

    public async Task<Result<ExportFileDto>> HandleAsync(
        ExportStudyGuideQuery query, CancellationToken ct = default)
    {
        var doc = await _uow.Documents.GetWithChunksAsync(query.DocumentId, ct);

        // Cùng một thông báo cho "không tồn tại" và "không phải của bạn" — phân biệt hai
        // trường hợp là để lộ tài liệu nào có thật trên hệ thống.
        if (doc == null || !await Zenith.Application.Features.Courses.CourseRules.CanReadDocumentAsync(_uow, doc, query.UserId, ct))
            return Result<ExportFileDto>.NotFound("Không tìm thấy tài liệu này");

        var chunks = doc.Chunks
            .OrderBy(c => c.ChunkIndex)
            .Select(c => new DocumentOutline.ChunkRef(c.ChunkIndex, c.Content))
            .ToList();

        if (chunks.Count == 0)
            return Result<ExportFileDto>.Failure(
                "Tài liệu này chưa xử lý xong nên chưa có nội dung để dựng đề cương.");

        // Lọc theo ĐÚNG tài liệu đang xem, cùng lý do với GetDocumentOutlineQueryHandler:
        // Question.Topic do AI đặt và rất chung chung, nên bài quiz của tài liệu khác sẽ gắn
        // số liệu của nó vào đây bất cứ khi nào từ ngữ trùng nhau.
        var attempts = (await _uow.Quizzes.GetAllAttemptsByUserAsync(query.UserId, ct))
            // 🔧 (2026-09-28, đợt 18) `a.Quiz != null &&` đặt TRƯỚC — cùng lý do với hai handler
            // phân tích: một lượt làm bài không có đề thì không thuộc tài liệu nào, và truy cập
            // thẳng sẽ ném NullReferenceException làm nút xuất đề cương hỏng 500.
            .Where(a => a.Quiz != null && a.Quiz.DocumentId == query.DocumentId)
            .ToList();

        var topics = GetWeaknessReportQueryHandler.BuildReport(attempts).TopicStats
            .Select(t => new DocumentOutline.TopicResult(t.Topic, t.TotalQuestions, t.CorrectCount))
            .ToList();

        // 🔧 (2026-09-07) BuildDetailed thay cho Build: cần cả CỜ CẮT, không chỉ danh sách.
        // StudyGuideBuilder trước đây tự suy cờ bằng nodes.Count >= MaxNodes và suy sai với
        // tài liệu có đúng MaxNodes mục — xem chú thích ở DocumentOutline.BuildDetailed.
        var outline = DocumentOutline.BuildDetailed(chunks, topics);
        var nodes = outline.Nodes;

        var ghiChu = await _uow.DocumentNotes.GetByDocumentAsync(query.UserId, query.DocumentId, ct);

        var now = VietnamTime.Now;
        var guide = StudyGuideBuilder.Build(
            documentTitle: doc.Title,
            nodes:         nodes,
            notes:         ghiChu
                .Select(n => new StudyGuideBuilder.Note(
                    n.ChunkIndex, n.SelectedText, n.Content, n.ColorTag))
                .ToList(),
            totalChunks:       chunks.Count,
            outlineTruncated:  outline.Truncated,
            nowVn:             now);

        return Result<ExportFileDto>.Success(new ExportFileDto
        {
            Content     = guide.Markdown,
            FileName    = StudyGuideBuilder.SuggestFileName(doc.Title, now),
            ContentType = "text/markdown; charset=utf-8"
        });
    }
}
