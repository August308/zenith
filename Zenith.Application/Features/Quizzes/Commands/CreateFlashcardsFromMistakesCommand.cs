using Zenith.Application.Common;
using Zenith.Application.Features.Quizzes.Queries;
using Zenith.Domain.Entities;
using Zenith.Domain.Interfaces;

namespace Zenith.Application.Features.Quizzes.Commands;

public class CreateFlashcardsFromMistakesCommand
{
    public Guid UserId { get; set; }
    public Guid AttemptId { get; set; }
}

/// <summary>
/// 🆕 (2026-09-02, đợt 4) Biến những câu vừa làm sai thành flashcard đến hạn ôn ngay.
///
/// Xem <see cref="MistakeFlashcards"/> để biết vì sao tính năng này tồn tại và vì sao nó là
/// một cú bấm có chủ đích chứ không tự động.
///
/// ━━ VÌ SAO DÙNG LẠI GetQuizAttemptQueryHandler ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Câu nào SAI là kết luận đã được tính ở đó rồi (qua AnswerMatcher, có xử lý cả bài thích
/// ứng lẫn câu điền khuyết). Tự đọc DB và chấm lại ở đây là tạo ra nơi thứ SÁU cùng một luật
/// chấm — đúng thứ mà AnswerMatcher vừa sinh ra để chấm dứt. Dùng lại thì trang Kết quả hiện
/// câu nào đỏ, thẻ được tạo đúng bấy nhiêu câu, không thể lệch.
/// </summary>
public class CreateFlashcardsFromMistakesCommandHandler
{
    private readonly IUnitOfWork _uow;
    private readonly GetQuizAttemptQueryHandler _getAttempt;

    public CreateFlashcardsFromMistakesCommandHandler(IUnitOfWork uow, GetQuizAttemptQueryHandler getAttempt)
    { _uow = uow; _getAttempt = getAttempt; }

    public async Task<Result<int>> HandleAsync(
        CreateFlashcardsFromMistakesCommand command, CancellationToken ct = default)
    {
        // Quyền sở hữu lượt làm bài được kiểm bên trong handler này (attemptId nằm lộ thiên
        // trong form của trang Kết quả nên không được tin).
        var attempt = await _getAttempt.HandleAsync(new GetQuizAttemptQuery
        {
            AttemptId = command.AttemptId,
            UserId    = command.UserId
        }, ct);

        if (!attempt.IsSuccess || attempt.Data == null)
            return Result<int>.NotFound(attempt.Message);

        var mistakes = MistakeFlashcards.SelectMistakes(attempt.Data.Questions);
        if (mistakes.Count == 0)
            return Result<int>.Success(0, "Bài này bạn không sai câu nào — không có gì để tạo thẻ.");

        // Tài liệu nguồn của bài quiz, để thẻ mới nằm đúng nhóm tài liệu trong trang Flashcard.
        var quiz = await _uow.Quizzes.GetByIdAsync(attempt.Data.QuizId, ct);
        var documentId = quiz?.DocumentId;

        // ── Chống tạo trùng ──────────────────────────────────────────────────────────────
        // Người học rất hay làm lại cùng một bài vài lần. Không kiểm ở đây thì mỗi lần bấm là
        // thêm một bộ thẻ y hệt, và bộ thẻ của họ nhanh chóng thành một đống lặp không dùng
        // được. So sánh trên mặt TRƯỚC vì đó là thứ định danh một thẻ đối với người học.
        var existing = await _uow.Flashcards.GetByUserIdAsync(command.UserId, null, ct);
        var daCo = new HashSet<string>(
            existing.Select(c => (c.Front ?? string.Empty).Trim()), StringComparer.OrdinalIgnoreCase);

        var created = new List<Flashcard>();
        foreach (var (_, front, back, _) in mistakes)
        {
            if (!daCo.Add(front)) continue;

            created.Add(new Flashcard
            {
                UserId       = command.UserId,
                DocumentId   = documentId,
                Front        = front,
                Back         = back,

                // Đến hạn NGAY hôm nay: đây là kiến thức người học VỪA chứng minh là chưa nắm.
                // Hẹn sang tuần thì lúc đó họ đã quên cả việc mình từng sai câu này.
                NextReviewAt = DateTime.UtcNow,
                Interval     = 1,
                EaseFactor   = 2.5,
                Repetitions  = 0
            });
        }

        if (created.Count == 0)
            return Result<int>.Success(0,
                "Những câu sai của bài này đã có thẻ trong bộ flashcard của bạn rồi.");

        foreach (var card in created) await _uow.Flashcards.AddAsync(card, ct);
        await _uow.SaveChangesAsync(ct);

        await _uow.ActivityLogs.LogAsync(command.UserId,
            "MistakeFlashcards:" + command.AttemptId,
            System.Text.Json.JsonSerializer.Serialize(new
            {
                soCauSai = mistakes.Count,
                soTheTao = created.Count
            }), ct);
        await _uow.SaveChangesAsync(ct);

        var boQua = mistakes.Count - created.Count;
        var message = boQua > 0
            ? $"Đã tạo {created.Count} flashcard từ câu sai ({boQua} câu đã có thẻ từ trước)."
            : $"Đã tạo {created.Count} flashcard từ câu sai — tất cả đều đến hạn ôn hôm nay.";

        return Result<int>.Success(created.Count, message);
    }
}
