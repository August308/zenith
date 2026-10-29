using System.Text.Json;
using Microsoft.Extensions.Logging;
using Zenith.Application.Common;
using Zenith.Application.Common.Interfaces;
using Zenith.Application.Features.Chat;
using Zenith.Domain.Interfaces;

namespace Zenith.Application.Features.Tutor.Commands;

/// <summary>🆕 (2026-10-21, đợt 26) Bước ② của phiên gia sư: một bài giảng ngắn về một chủ đề — xem TutorPolicy.</summary>
public class TutorTeachCommand
{
    public Guid UserId { get; set; }
    public string Topic { get; set; } = string.Empty;
    /// <summary>Giới hạn tìm đoạn trong một tài liệu (của chính người học). Null ⇒ mọi tài liệu của họ.</summary>
    public Guid? DocumentId { get; set; }
    /// <summary>Lần giảng thứ mấy (1…MaxTeachAttempts) — quyết định cách giảng.</summary>
    public int Attempt { get; set; } = 1;
    /// <summary>Các câu sai ở lần kiểm tra trước (rỗng ở lần giảng đầu).</summary>
    public List<TutorPolicy.Mistake> Mistakes { get; set; } = new();
}

public class TutorSourceDto
{
    public Guid DocumentId { get; set; }
    public int ChunkIndex { get; set; }
    public string DocumentTitle { get; set; } = string.Empty;
}

public class TutorLessonDto
{
    public string Topic { get; set; } = string.Empty;
    public int Attempt { get; set; }
    public string StyleLabel { get; set; } = string.Empty;
    public string Lesson { get; set; } = string.Empty;
    /// <summary>Theo ĐÚNG thứ tự [1]…[n] trong bài giảng.</summary>
    public List<TutorSourceDto> Sources { get; set; } = new();
    /// <summary>false khi không tìm được đoạn nào nói đúng chủ đề và phải lùi về phần đầu tài liệu — giao diện báo cho người học biết.</summary>
    public bool OnTarget { get; set; }
}

/// <summary>
/// Tìm đoạn tài liệu nói về chủ đề (cùng đường BM25 mà bài luyện nhắm chủ đề dùng — hai bước giảng
/// và kiểm tra phải bám CÙNG những đoạn đó), rồi nhờ AI giảng lại từ chính các đoạn ấy.
///
/// Vì sao không dùng thẳng đường hỏi đáp RAG: hỏi đáp tối ưu cho MỘT câu hỏi cụ thể, còn đây là "dạy
/// cả chủ đề" — cần vài đoạn bao quát, một cấu trúc bài giảng cố định và cách giảng đổi theo số lần
/// thất bại. Nhưng vẫn giữ đúng hai nguyên tắc của RAG: chỉ nói điều tài liệu nói, và trích nguồn.
/// </summary>
public class TutorTeachCommandHandler
{
    private readonly IUnitOfWork _uow;
    private readonly IAiService _ai;
    private readonly ILogger<TutorTeachCommandHandler> _logger;

    public TutorTeachCommandHandler(IUnitOfWork uow, IAiService ai, ILogger<TutorTeachCommandHandler> logger)
    {
        _uow = uow; _ai = ai; _logger = logger;
    }

    public async Task<Result<TutorLessonDto>> HandleAsync(TutorTeachCommand command, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(command.Topic))
            return Result<TutorLessonDto>.ValidationError(new List<string> { "Chọn một chủ đề để gia sư giảng." });
        var chuDe = Zenith.Application.Features.Practice.TargetedPractice.NormalizeTopic(command.Topic);
        if (chuDe.Length > 120) chuDe = chuDe[..120];
        var lan = TutorPolicy.ClampAttempt(command.Attempt);
        var cach = TutorPolicy.StyleFor(lan);

        // Mã tài liệu đến từ trình duyệt ⇒ kiểm quyền sở hữu, không hợp lệ thì tìm trên toàn bộ kho của họ.
        Guid? maTaiLieu = command.DocumentId;
        if (maTaiLieu.HasValue)
        {
            var doc = await _uow.Documents.GetByIdAsync(maTaiLieu.Value, ct);
            if (doc == null || doc.UserId != command.UserId) maTaiLieu = null;
        }

        var tuKhoa = Zenith.Application.Features.Practice.TargetedPractice.KeywordsFor(chuDe);
        var cacDoan = await _uow.Documents.GetChunksForKeywordSearchAsync(
            command.UserId, maTaiLieu, RagRetrievalService.MaxChunksForKeywordSearch, FullTextQuery.Build(tuKhoa), ct);
        if (cacDoan.Count == 0)
            cacDoan = await _uow.Documents.GetChunksForKeywordSearchAsync(
                command.UserId, maTaiLieu, RagRetrievalService.MaxChunksForKeywordSearch, null, ct);
        if (cacDoan.Count == 0)
            return Result<TutorLessonDto>.Failure("Bạn chưa có tài liệu nào đã xử lý xong — gia sư cần tài liệu để giảng. Tải một tài liệu lên trước nhé.");

        var kho = cacDoan
            .Select(c => new Bm25Ranker.Passage(HybridSearch.BuildKey(c.DocumentId, c.ChunkIndex), c.Content, c.DocumentId, c.ChunkIndex))
            .ToList();
        var xepHang = Bm25Ranker.Rank(kho, tuKhoa, TutorPolicy.MaxPassages);
        var trungDich = xepHang.Count > 0;
        var chon = trungDich
            ? xepHang.Select(r => r.Passage).ToList()
            : kho.OrderBy(p => p.DocumentId).ThenBy(p => p.ChunkIndex).Take(TutorPolicy.MaxPassages - 1).ToList();

        string baiGiang;
        try
        {
            baiGiang = await _ai.GenerateTextAsync(
                TutorPolicy.BuildLessonPrompt(chuDe, chon.Select(p => p.Content).ToList(), cach, command.Mistakes),
                TutorPolicy.SystemPrompt, ct);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Gia sư: không gọi được AI để giảng chủ đề {Topic}", chuDe);
            return Result<TutorLessonDto>.Failure("Gia sư AI đang bận — bạn thử lại sau ít giây nhé.");
        }
        if (string.IsNullOrWhiteSpace(baiGiang))
            return Result<TutorLessonDto>.Failure("Gia sư AI chưa soạn được bài giảng — bạn thử lại nhé.");

        var tenTaiLieu = (await _uow.Documents.GetByUserIdAsync(command.UserId, ct)).ToDictionary(d => d.Id, d => d.Title);

        // Nhật ký: một lượt học thật (tính vào chuỗi ngày và báo cáo tuần — xem StudyStreak.StudyActionPrefixes).
        await _uow.ActivityLogs.LogAsync(command.UserId, "TutorLesson:" + lan,
            JsonSerializer.Serialize(new { topic = chuDe, attempt = lan, style = cach.ToString(), onTarget = trungDich }), ct);
        await _uow.SaveChangesAsync(ct);

        return Result<TutorLessonDto>.Success(new TutorLessonDto
        {
            Topic = chuDe,
            Attempt = lan,
            StyleLabel = TutorPolicy.StyleLabel(cach),
            Lesson = baiGiang.Trim(),
            OnTarget = trungDich,
            Sources = chon.Select(p => new TutorSourceDto
            {
                DocumentId = p.DocumentId,
                ChunkIndex = p.ChunkIndex,
                DocumentTitle = tenTaiLieu.TryGetValue(p.DocumentId, out var t) ? t : "Tài liệu"
            }).ToList()
        });
    }
}
