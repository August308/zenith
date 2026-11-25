using Microsoft.Extensions.Logging;
using Zenith.Application.Features.Courses;
using System.Text.Json;
using Zenith.Application.Common;
using Zenith.Application.Common.Interfaces;
using Zenith.Domain.Entities;
using Zenith.Domain.Interfaces;

namespace Zenith.Application.Features.Flashcards.Commands;

public class CreateFlashcardsFromSelectionCommand
{
    public Guid UserId { get; set; }
    public Guid DocumentId { get; set; }

    /// <summary>Đoạn văn người học vừa bôi đen trong trình đọc.</summary>
    public string SelectedText { get; set; } = string.Empty;
}

/// <summary>
/// 🆕 (2026-09-02, đợt 4) BÔI ĐEN MỘT ĐOẠN → THÀNH FLASHCARD NGAY.
///
/// ━━ VÌ SAO ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Cách tạo thẻ hiện có bắt chọn CẢ tài liệu rồi để AI tự quyết định lấy gì. Với một giáo
/// trình 300 trang, thứ nó chọn gần như chắc chắn không phải thứ người học đang vướng ngay
/// lúc đó. Còn khoảnh khắc người ta thực sự muốn ghi nhớ một điều gì đó là khoảnh khắc họ vừa
/// đọc tới nó và thấy nó quan trọng — không phải lúc ngồi trước một ô chọn tài liệu.
///
/// Bôi đen rồi bấm một nút biến đúng khoảnh khắc đó thành thẻ ôn. Đây là điểm khác biệt giữa
/// một kho thẻ do máy sinh hàng loạt và một bộ thẻ do chính người học chọn lọc — cái thứ hai
/// mới là cái người ta thực sự ôn.
///
/// ━━ GIỚI HẠN CÓ CHỦ ĐÍCH ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Đoạn bôi đen bị kẹp cả hai đầu:
///   • Quá NGẮN (dưới 40 ký tự) ⇒ từ chối. Bôi trúng vài chữ thì không đủ ngữ cảnh để làm ra
///     một tấm thẻ có nghĩa, và mô hình sẽ bịa phần định nghĩa.
///   • Quá DÀI ⇒ cắt. Người học có thể bôi đen cả trang; nhét hết vào lời nhắc vừa tốn hạn
///     mức vừa quay lại đúng vấn đề "AI tự chọn hộ" mà tính năng này sinh ra để tránh.
/// </summary>
public class CreateFlashcardsFromSelectionCommandHandler
{
    /// <summary>Dưới ngưỡng này thì không đủ ngữ cảnh để làm ra một tấm thẻ có nghĩa.</summary>
    public const int MinSelectionChars = 40;

    /// <summary>Trần độ dài đoạn bôi đen đưa vào lời nhắc.</summary>
    public const int MaxSelectionChars = 2000;

    /// <summary>Số thẻ sinh ra từ một đoạn bôi đen. Ít và đúng trọng tâm hơn là nhiều.</summary>
    public const int CardsPerSelection = 3;

    private readonly IUnitOfWork _uow;
    private readonly IAiService _ai;

    // 🔧 (2026-11-23, đợt 43) Ghi lỗi dịch vụ ngoài vào nhật ký thay vì dán ex.Message lên màn hình (xem ThongBaoAi).
    // Tuỳ chọn để các test dựng handler bằng tay không phải đổi.
    private readonly ILogger<CreateFlashcardsFromSelectionCommandHandler>? _logger;

    public CreateFlashcardsFromSelectionCommandHandler(IUnitOfWork uow, IAiService ai, ILogger<CreateFlashcardsFromSelectionCommandHandler>? logger = null)
    { _uow = uow; _ai = ai; _logger = logger; }

    public async Task<Result<int>> HandleAsync(
        CreateFlashcardsFromSelectionCommand command, CancellationToken ct = default)
    {
        var doc = await _uow.Documents.GetByIdAsync(command.DocumentId, ct);
        if (doc == null || !await CourseRules.CanReadDocumentAsync(_uow, doc, command.UserId, ct))
            return Result<int>.NotFound("Không tìm thấy tài liệu này");

        var text = (command.SelectedText ?? string.Empty).Trim();
        if (text.Length < MinSelectionChars)
            return Result<int>.ValidationError(new List<string>
            {
                $"Đoạn bạn chọn hơi ngắn (cần ít nhất {MinSelectionChars} ký tự) — hãy bôi đen trọn một câu hoặc một định nghĩa."
            });

        if (text.Length > MaxSelectionChars) text = text[..MaxSelectionChars];

        string json;
        try
        {
            json = await _ai.GenerateFlashcardsJsonAsync(text, CardsPerSelection, ct: ct);
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex, "CreateFlashcardsFromSelectionCommandHandler: lỗi dịch vụ ngoài/đọc dữ liệu");
            return Result<int>.Failure(ThongBaoAi.KhongGoiDuoc("tạo thẻ"));
        }

        var cards = new List<Flashcard>();
        try
        {
            // 🔧 (2026-10-21, đợt 25) Giữ JsonDocument trong `using` để trả bộ đệm mượn từ ArrayPool.
            using var taiLieuJson = JsonDocument.Parse(json);
            foreach (var item in taiLieuJson.RootElement.EnumerateArray())
            {
                var front = item.TryGetProperty("front", out var f) ? f.GetString() : null;
                var back  = item.TryGetProperty("back", out var b) ? b.GetString() : null;
                if (string.IsNullOrWhiteSpace(front) || string.IsNullOrWhiteSpace(back)) continue;

                cards.Add(new Flashcard
                {
                    UserId     = command.UserId,
                    DocumentId = command.DocumentId,
                    Front      = front!.Trim(),
                    Back       = back!.Trim(),

                    // Đến hạn ngay: người học vừa chủ động đánh dấu đây là thứ cần nhớ.
                    NextReviewAt = DateTime.UtcNow,
                    Interval = 1, EaseFactor = 2.5, Repetitions = 0
                });
            }
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex, "CreateFlashcardsFromSelectionCommandHandler: lỗi dịch vụ ngoài/đọc dữ liệu");
            return Result<int>.Failure(ThongBaoAi.KhongDocDuoc("thẻ"));
        }

        if (cards.Count == 0)
            return Result<int>.Failure("AI chưa rút được thuật ngữ nào từ đoạn này. Thử bôi đen một đoạn có định nghĩa rõ ràng hơn nhé.");

        // Chống trùng với thẻ đã có — người học rất hay bôi đen lại đúng đoạn đã làm.
        var existing = await _uow.Flashcards.GetByUserIdAsync(command.UserId, command.DocumentId, ct);
        var daCo = new HashSet<string>(
            existing.Select(c => (c.Front ?? string.Empty).Trim()), StringComparer.OrdinalIgnoreCase);

        var them = cards.Where(c => daCo.Add(c.Front)).ToList();
        if (them.Count == 0)
            return Result<int>.Success(0, "Những thuật ngữ trong đoạn này đã có thẻ rồi.");

        foreach (var card in them) await _uow.Flashcards.AddAsync(card, ct);
        await _uow.SaveChangesAsync(ct);

        await _uow.ActivityLogs.LogAsync(command.UserId,
            "SelectionFlashcards:" + command.DocumentId,
            JsonSerializer.Serialize(new { soThe = them.Count, doDaiDoanChon = text.Length }), ct);
        await _uow.SaveChangesAsync(ct);

        return Result<int>.Success(them.Count,
            $"Đã tạo {them.Count} flashcard từ đoạn bạn chọn — đến hạn ôn ngay hôm nay.");
    }
}
