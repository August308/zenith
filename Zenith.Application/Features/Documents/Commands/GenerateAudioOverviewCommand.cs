using Microsoft.Extensions.Logging;
using Zenith.Application.Common;
using Zenith.Application.Common.Interfaces;
using Zenith.Application.Features.Courses;
using Zenith.Domain.Enums;
using Zenith.Domain.Interfaces;

namespace Zenith.Application.Features.Documents.Commands;

/// <summary>
/// 🆕 (2026-10-22, đợt 27) Tạo (hoặc tạo lại) "Tổng quan âm thanh" của một tài liệu — xem AudioOverview.
///
/// Thứ tự:
///   1. Đã có kịch bản lưu sẵn và không yêu cầu tạo lại ⇒ trả luôn, không gọi AI.
///   2. Lấy mẫu nội dung rải đều (giữ số đoạn), gọi AI một lần với hạn mức token lớn.
///   3. Kịch bản quá nghèo (dưới 6 lượt lời hoặc chỉ một người nói) ⇒ báo lỗi, KHÔNG lưu — lưu một kịch bản
///      hỏng thì lần mở sau vẫn thấy nó và tưởng tính năng chỉ làm được đến thế.
///
/// Quyền: như sơ đồ tư duy — ai ĐỌC được tài liệu thì nghe và tạo được; một người tạo thì cả lớp dùng chung.
/// Không có phương án lùi "không cần AI" như sơ đồ tư duy: một cuộc trò chuyện dựng từ mục lục sẽ chỉ là
/// đọc tên mục — tệ hơn là không có, nên nói thật là chưa tạo được.
/// </summary>
public class GenerateAudioOverviewCommand
{
    public Guid UserId { get; set; }
    public Guid DocumentId { get; set; }
    public string? Format { get; set; }
    public string? Focus { get; set; }
    public bool Force { get; set; }
}

public class GenerateAudioOverviewCommandHandler
{
    private readonly IUnitOfWork _uow;
    private readonly IAiService _ai;
    private readonly ILogger<GenerateAudioOverviewCommandHandler> _logger;

    public GenerateAudioOverviewCommandHandler(IUnitOfWork uow, IAiService ai, ILogger<GenerateAudioOverviewCommandHandler> logger)
    {
        _uow = uow; _ai = ai; _logger = logger;
    }

    public async Task<Result<AudioOverview.Script>> HandleAsync(GenerateAudioOverviewCommand command, CancellationToken ct = default)
    {
        var doc = await _uow.Documents.GetWithChunksAsync(command.DocumentId, ct);
        if (doc == null || !await CourseRules.CanReadDocumentAsync(_uow, doc, command.UserId, ct))
            return Result<AudioOverview.Script>.NotFound("Không tìm thấy tài liệu này");
        if (doc.Status != DocumentStatus.Ready || doc.Chunks.Count == 0)
            return Result<AudioOverview.Script>.Failure("Tài liệu chưa xử lý xong nên chưa tạo được tổng quan âm thanh.");

        // ① Dùng lại bản đã lưu.
        if (!command.Force && AudioOverview.Deserialize(doc.AudioOverviewJson) is { } daCo)
            return Result<AudioOverview.Script>.Success(daCo);

        var kieu = AudioOverview.FormatOf(command.Format);
        var trongTam = AudioOverview.NormalizeFocus(command.Focus);
        var cacDoan = doc.Chunks.OrderBy(c => c.ChunkIndex).Select(c => (Index: c.ChunkIndex, Content: c.Content)).ToList();
        var mau = AudioOverview.SampleChunks(cacDoan);
        // Chỉ những đoạn THẬT SỰ có trong lời nhắc mới được làm nguồn: mô hình chưa đọc đoạn 40 thì một câu
        // "theo đoạn 40" chắc chắn là bịa số, dù đoạn 40 có tồn tại trong tài liệu.
        var nguonHopLe = mau.Select(m => m.Index).ToHashSet();

        // ② AI.
        AudioOverview.Script kichBan;
        try
        {
            var raw = await _ai.GenerateStructuredJsonAsync(
                AudioOverview.BuildPrompt(doc.Title, kieu, trongTam, mau), AudioOverview.SystemPrompt, 8192, ct);
            kichBan = AudioOverview.Parse(raw, kieu, trongTam, nguonHopLe, doc.Title);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Không gọi được AI để tạo tổng quan âm thanh cho tài liệu {Id}", doc.Id);
            return Result<AudioOverview.Script>.Failure("AI đang bận nên chưa tạo được tổng quan âm thanh. Bạn thử lại sau ít phút nhé.");
        }

        // ③ Quá nghèo thì không lưu.
        if (!kichBan.IsUsable)
        {
            _logger.LogWarning("Tổng quan âm thanh cho tài liệu {Id} quá nghèo ({N} lượt lời) — không lưu", doc.Id, kichBan.Lines.Count);
            return Result<AudioOverview.Script>.Failure("Kịch bản AI viết ra quá ngắn để thành một cuộc trò chuyện. Bạn bấm tạo lại nhé.");
        }

        // Lưu qua bản theo dõi riêng (GetByIdAsync) — cùng cách sơ đồ tư duy, để lượt lưu chỉ chạm đúng một cột.
        var deGhi = await _uow.Documents.GetByIdAsync(doc.Id, ct);
        if (deGhi != null)
        {
            deGhi.AudioOverviewJson = AudioOverview.Serialize(kichBan);
            await _uow.SaveChangesAsync(ct);
        }

        return Result<AudioOverview.Script>.Success(kichBan,
            $"Đã tạo tổng quan âm thanh \"{kichBan.Title}\" — khoảng {kichBan.EstimatedMinutes} phút nghe.");
    }
}
