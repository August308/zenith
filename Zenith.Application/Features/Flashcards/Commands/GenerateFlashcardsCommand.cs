using Microsoft.Extensions.Logging;
using Zenith.Application.Features.Courses;
using System.Text.Json;
using Zenith.Application.Common;
using Zenith.Application.Common.DTOs.Flashcard;
using Zenith.Application.Common.Interfaces;
using Zenith.Domain.Entities;
using Zenith.Domain.Interfaces;

namespace Zenith.Application.Features.Flashcards.Commands;

public class GenerateFlashcardsCommand { public Guid UserId { get; set; } public GenerateFlashcardsDto Dto { get; set; } = null!; }

public class GenerateFlashcardsCommandHandler
{
    private readonly IUnitOfWork     _uow;
    private readonly IAiService      _ai;
    private readonly IStorageService _storage;
    private readonly IDocumentTextExtractor _extractor;

    // 🔧 (2026-11-23, đợt 43) Ghi lỗi dịch vụ ngoài vào nhật ký thay vì dán ex.Message lên màn hình (xem ThongBaoAi).
    // Tuỳ chọn để các test dựng handler bằng tay không phải đổi.
    private readonly ILogger<GenerateFlashcardsCommandHandler>? _logger;

    public GenerateFlashcardsCommandHandler(IUnitOfWork uow, IAiService ai, IStorageService storage, IDocumentTextExtractor extractor, ILogger<GenerateFlashcardsCommandHandler>? logger = null)
    { _uow = uow; _ai = ai; _storage = storage; _extractor = extractor; _logger = logger; }

    public async Task<Result<List<FlashcardDto>>> HandleAsync(GenerateFlashcardsCommand command, CancellationToken ct = default)
    {
        var dto = command.Dto;
        var doc = await _uow.Documents.GetWithChunksAsync(dto.DocumentId, ct);
        if (doc == null || !await CourseRules.CanReadDocumentAsync(_uow, doc, command.UserId, ct)) return Result<List<FlashcardDto>>.NotFound("Không tìm thấy tài liệu");

        // 🔧 (2026-08-25) ♻️ cùng fix với GenerateQuizCommand: ưu tiên dùng lại DocumentChunk đã
        // index sẵn (text sạch) thay vì StreamReader đọc thẳng byte nhị phân PDF/DOCX gốc.
        string content;
        if (doc.Chunks.Any())
        {
            // 🔧 (2026-09-18) LẤY MẪU RẢI ĐỀU thay vì nối tất cả rồi để tầng AI cắt 6000 ký tự
            // đầu — xem DocumentSampler: cách cũ khiến bài sinh ra chỉ hỏi về hai trang đầu.
            content = Zenith.Application.Features.Documents.DocumentSampler.Sample(
                doc.Chunks.OrderBy(c => c.ChunkIndex).Select(c => c.Content).ToList());
        }
        else
        {
            try
            {
                using var stream = await _storage.DownloadAsync(doc.FilePath, ct);
                content = await _extractor.ExtractTextAsync(stream, doc.FileType, ct);
                if (content.Length < 50) content = doc.Summary ?? doc.Title;
            }
            catch { content = doc.Summary ?? doc.Title; }
        }

        // 🔧 (2026-09-02, đợt 3) ct truyền theo TÊN — chữ ký vừa thêm focusTopic trước ct.
        // 🔧 (2026-09-03) Xem chú thích cùng loại ở GenerateQuizCommand.
        string json;
        try
        {
            // 🔧 (2026-10-07, đợt 23) KẸP số thẻ ở máy chủ — xem GenerationLimits.
            json = await _ai.GenerateFlashcardsJsonAsync(content, GenerationLimits.ClampFlashcards(dto.Count), ct: ct);
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex, "GenerateFlashcardsCommandHandler: lỗi dịch vụ ngoài/đọc dữ liệu");
            return Result<List<FlashcardDto>>.Failure(ThongBaoAi.KhongGoiDuoc("tạo thẻ"));
        }
        var cards = new List<Flashcard>();
        try
        {
            // 🔧 (2026-09-03) `using` — JsonDocument mượn bộ đệm từ ArrayPool, không dispose
            // thì bộ đệm không được trả lại pool. Sinh flashcard là đường chạy thường xuyên.
            using var parsed = JsonDocument.Parse(json);
            foreach (var item in parsed.RootElement.EnumerateArray())
                cards.Add(new Flashcard { UserId = command.UserId, DocumentId = dto.DocumentId, Front = item.GetProperty("front").GetString() ?? "", Back = item.GetProperty("back").GetString() ?? "", NextReviewAt = DateTime.UtcNow, Interval = 1, EaseFactor = 2.5, Repetitions = 0 });
        }
        catch (Exception)
        {
            // 🔧 (2026-10-04, đợt 22) Bản cũ dán nguyên ex.Message của System.Text.Json lên màn
            // hình ("Loi parse: '<' is an invalid start of a value…"). Người học không làm gì
            // được với câu đó; thứ họ cần biết là "bấm lại".
            return Result<List<FlashcardDto>>.Failure("AI trả về dữ liệu không đọc được. Bạn bấm tạo lại một lần nữa nhé.");
        }

        foreach (var card in cards) await _uow.Flashcards.AddAsync(card, ct);
        await _uow.SaveChangesAsync(ct);
        await _uow.ActivityLogs.LogAsync(command.UserId, "GenerateFlashcards:" + dto.DocumentId, null, ct);
        await _uow.SaveChangesAsync(ct);

        // 🔧 (2026-09-03) Dựng DTO qua FlashcardMapper.ToDto thay vì gán tay.
        //
        // Bản gán tay thiếu Stability / Difficulty / State / Retrievability / PreviewIntervals,
        // nên ngay sau khi sinh thẻ, cả 4 nút xem trước đều hiện "1 ngày" — đúng triệu chứng
        // mà chú thích trong FlashcardMapper đã liệt kê và dặn phải dùng chung một hàm.
        // Đây là nơi thứ TƯ bị bỏ sót; gọi mapper thì không thể lệch nữa.
        var nowUtc = DateTime.UtcNow;
        return Result<List<FlashcardDto>>.Success(
            cards.Select(c => FlashcardMapper.ToDto(c, nowUtc)).ToList(),
            "Đã tạo " + cards.Count + " thẻ ghi nhớ");
    }
}
