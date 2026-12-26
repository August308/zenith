using Microsoft.Extensions.Logging;
using Zenith.Application.Common;
using Zenith.Application.Common.Interfaces;
using Zenith.Application.Features.Courses;
using Zenith.Domain.Enums;
using Zenith.Domain.Interfaces;

namespace Zenith.Application.Features.Documents.Commands;

/// <summary>
/// 🆕 (2026-10-21, đợt 26) Dựng (hoặc dựng lại) SƠ ĐỒ TƯ DUY của một tài liệu — xem MindMap.
///
/// Thứ tự thử:
///   1. Đã có sơ đồ lưu sẵn và không yêu cầu dựng lại ⇒ trả luôn, không gọi AI.
///   2. Gọi AI dựng từ mẫu nội dung (DocumentSampler — cùng cách bản tóm lược lấy mẫu).
///   3. AI hỏng / trả sơ đồ quá nghèo ⇒ giữ nguyên bản AI đang có; chưa có thì dựng từ MỤC LỤC (DocumentOutline) nếu tài liệu có tiêu đề
///      đánh số. Không tốn lượt AI, không bịa — chỉ kém phong phú hơn.
///   4. Cả hai đều không được ⇒ báo lỗi để người dùng thử lại sau.
///
/// Quyền: ai ĐỌC được tài liệu (chủ, Admin, sinh viên đã ghi danh khoá) đều xem và dựng được — sơ đồ
/// là của tài liệu chứ không riêng của người dựng, nên một người dựng thì cả lớp dùng chung.
/// </summary>
public class GenerateMindMapCommand
{
    public Guid UserId { get; set; }
    public Guid DocumentId { get; set; }
    public bool Force { get; set; }
}

public class GenerateMindMapCommandHandler
{
    private readonly IUnitOfWork _uow;
    private readonly IAiService _ai;
    private readonly ILogger<GenerateMindMapCommandHandler> _logger;

    public GenerateMindMapCommandHandler(IUnitOfWork uow, IAiService ai, ILogger<GenerateMindMapCommandHandler> logger)
    {
        _uow = uow; _ai = ai; _logger = logger;
    }

    public async Task<Result<MindMap.Map>> HandleAsync(GenerateMindMapCommand command, CancellationToken ct = default)
    {
        var doc = await _uow.Documents.GetWithChunksAsync(command.DocumentId, ct);
        if (doc == null || !await CourseRules.CanReadDocumentAsync(_uow, doc, command.UserId, ct))
            return Result<MindMap.Map>.NotFound("Không tìm thấy tài liệu này");
        if (doc.Status != DocumentStatus.Ready || doc.Chunks.Count == 0)
            return Result<MindMap.Map>.Failure("Tài liệu chưa xử lý xong nên chưa dựng được sơ đồ tư duy.");

        // ① Dùng lại bản đã lưu.
        if (!command.Force && MindMap.Deserialize(doc.MindMapJson) is { } daCo)
            return Result<MindMap.Map>.Success(daCo);

        var cacDoan = doc.Chunks.OrderBy(c => c.ChunkIndex).ToList();

        // ② AI.
        MindMap.Map? soDo = null;
        try
        {
            var mau = DocumentSampler.Sample(cacDoan.Select(c => c.Content).ToList(), budget: 9000);
            var raw = await _ai.GenerateTextAsync(MindMap.BuildPrompt(doc.Title, mau), MindMap.SystemPrompt, ct);
            var tuAi = MindMap.Parse(raw, doc.Title);
            if (tuAi.IsUsable) soDo = tuAi;
            else _logger.LogWarning("Sơ đồ tư duy AI cho tài liệu {Id} quá nghèo ({N} nhánh) — thử dựng từ mục lục", doc.Id, tuAi.Branches.Count);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Không gọi được AI để dựng sơ đồ tư duy cho tài liệu {Id} — thử dựng từ mục lục", doc.Id);
        }

        // 🔧 (2026-12-24, đợt 63) AI hỏng lúc DỰNG LẠI mà bản đang có là bản AI ⇒ giữ nguyên bản đó. Trước đây bản dựng từ mục lục
        // (nghèo hơn hẳn) được lưu đè lên: người học bấm "Dựng lại" để có bản tốt hơn, lại mất luôn bản tốt đang có.
        if (soDo == null && MindMap.Deserialize(doc.MindMapJson) is { Source: MindMap.SourceAi })
            return Result<MindMap.Map>.Failure("AI đang bận nên chưa dựng lại được — sơ đồ hiện tại được giữ nguyên. Thử lại sau ít phút nhé.");

        // ③ Mục lục.
        if (soDo == null)
        {
            var mucLuc = DocumentOutline.Build(
                    cacDoan.Select(c => new DocumentOutline.ChunkRef(c.ChunkIndex, c.Content)).ToList(),
                    Array.Empty<DocumentOutline.TopicResult>())
                .Select(n => new MindMap.OutlineItem(n.Label, n.Depth))
                .ToList();
            var tuMucLuc = MindMap.FromOutline(doc.Title, mucLuc);
            if (tuMucLuc.IsUsable) soDo = tuMucLuc;
        }

        // ④ Không có gì dùng được.
        if (soDo == null)
            return Result<MindMap.Map>.Failure("Chưa dựng được sơ đồ tư duy — AI đang bận và tài liệu không có mục lục đánh số. Bạn thử lại sau ít phút nhé.");

        // Lưu qua bản theo dõi riêng (GetByIdAsync) thay vì sửa thực thể đã nạp kèm hàng trăm đoạn:
        // cùng cách GenerateStudyBriefCommand làm, để lượt lưu chỉ chạm đúng một cột.
        var deGhi = await _uow.Documents.GetByIdAsync(doc.Id, ct);
        if (deGhi != null)
        {
            deGhi.MindMapJson = MindMap.Serialize(soDo);
            await _uow.SaveChangesAsync(ct);
        }

        return Result<MindMap.Map>.Success(soDo, soDo.Source == MindMap.SourceAi
            ? "Đã dựng xong sơ đồ tư duy."
            : "AI đang bận nên sơ đồ được dựng từ mục lục của tài liệu. Bấm \"Dựng lại\" sau để có bản chi tiết hơn.");
    }
}
