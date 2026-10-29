using Microsoft.Extensions.Logging;
using Zenith.Application.Common;
using Zenith.Application.Common.Interfaces;
using Zenith.Application.Features.Courses;
using Zenith.Domain.Enums;
using Zenith.Domain.Interfaces;

namespace Zenith.Application.Features.Documents.Commands;

public class GenerateStudyBriefCommand
{
    public Guid UserId { get; set; }
    public Guid DocumentId { get; set; }

    /// <summary>true ⇒ sinh lại dù đã có bản lưu (nút "Soạn lại").</summary>
    public bool Force { get; set; }
}

/// <summary>
/// 🆕 (2026-10-07, đợt 23) Sinh và LƯU bản tóm lược để học của một tài liệu — xem StudyBrief.
///
/// Ai đọc được tài liệu (chủ, Admin, sinh viên đã ghi danh) đều bấm sinh được, và bản lưu là
/// CHUNG cho mọi người đọc tài liệu đó: nó là tính chất của tài liệu, không phải của người xem,
/// nên một tài liệu khoá học chỉ tốn đúng một lượt gọi mô hình cho cả lớp.
/// </summary>
public class GenerateStudyBriefCommandHandler
{
    private readonly IUnitOfWork _uow;
    private readonly IAiService _ai;
    private readonly ILogger<GenerateStudyBriefCommandHandler> _logger;

    public GenerateStudyBriefCommandHandler(IUnitOfWork uow, IAiService ai, ILogger<GenerateStudyBriefCommandHandler> logger)
    {
        _uow = uow; _ai = ai; _logger = logger;
    }

    public async Task<Result<StudyBrief.Brief>> HandleAsync(GenerateStudyBriefCommand command, CancellationToken ct = default)
    {
        var doc = await _uow.Documents.GetWithChunksAsync(command.DocumentId, ct);
        if (doc == null || !await CourseRules.CanReadDocumentAsync(_uow, doc, command.UserId, ct))
            return Result<StudyBrief.Brief>.NotFound("Không tìm thấy tài liệu này");

        if (doc.Status != DocumentStatus.Ready || doc.Chunks.Count == 0)
            return Result<StudyBrief.Brief>.Failure("Tài liệu chưa xử lý xong nên chưa soạn được bản tóm lược.");

        if (!command.Force && StudyBrief.Deserialize(doc.StudyBriefJson) is { } daCo)
            return Result<StudyBrief.Brief>.Success(daCo);

        // Lấy mẫu RẢI ĐỀU khắp tài liệu (cùng DocumentSampler với sinh quiz) — tóm lược mà chỉ đọc
        // 6 000 ký tự đầu thì "5 ý chính" là 5 ý của lời nói đầu.
        var noiDung = DocumentSampler.Sample(
            doc.Chunks.OrderBy(c => c.ChunkIndex).Select(c => c.Content).ToList(), budget: 9000);

        StudyBrief.Brief ban;
        try
        {
            var raw = await _ai.GenerateTextAsync(StudyBrief.BuildPrompt(doc.Title, noiDung), StudyBrief.SystemPrompt, ct);
            ban = StudyBrief.Parse(raw);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Không gọi được AI để soạn bản tóm lược cho tài liệu {Id}", doc.Id);
            return Result<StudyBrief.Brief>.Failure("Không gọi được AI để soạn bản tóm lược. Bạn thử lại sau ít phút nhé.");
        }

        if (!ban.IsUsable)
            return Result<StudyBrief.Brief>.Failure("AI trả về bản tóm lược không dùng được. Bạn bấm soạn lại nhé.");

        // GetWithChunksAsync có thể trả thực thể không theo dõi (tuỳ repository) — nạp lại bằng
        // khoá để chắc chắn EF ghi được đúng MỘT cột này, không đụng tới các đoạn.
        var deGhi = await _uow.Documents.GetByIdAsync(doc.Id, ct);
        if (deGhi != null)
        {
            deGhi.StudyBriefJson = StudyBrief.Serialize(ban);
            await _uow.SaveChangesAsync(ct);
        }

        return Result<StudyBrief.Brief>.Success(ban, "Đã soạn xong bản tóm lược.");
    }
}
