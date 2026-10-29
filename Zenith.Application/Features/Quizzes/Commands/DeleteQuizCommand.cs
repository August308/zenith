using Zenith.Application.Common;
using Zenith.Domain.Interfaces;

namespace Zenith.Application.Features.Quizzes.Commands;

public class DeleteQuizCommand
{
    public Guid QuizId { get; set; }
    public Guid UserId { get; set; }
}

/// <summary>
/// 🆕 (2026-08-25) FIX BUG: Quiz/Index.cshtml đã có sẵn form 🗑 Xóa (asp-action="Delete") từ
/// trước, nhưng QuizController chưa từng có action "Delete" — mọi click đều 404. Theo đúng
/// pattern DeleteDocumentCommandHandler (Documents/Commands/DeleteDocumentCommand.cs): kiểm tra
/// quyền sở hữu rồi xóa. Question/QuizAttempt có FK bắt buộc tới Quiz nên EF Core mặc định cấu
/// hình cascade delete — không cần tự xóa tay từng bảng con (giống Document→Chunks).
/// </summary>
public class DeleteQuizCommandHandler
{
    private readonly IUnitOfWork _uow;
    public DeleteQuizCommandHandler(IUnitOfWork uow) { _uow = uow; }

    public async Task<Result<string>> HandleAsync(DeleteQuizCommand command, CancellationToken ct = default)
    {
        var quiz = await _uow.Quizzes.GetByIdAsync(command.QuizId, ct);
        if (quiz == null) return Result<string>.NotFound("Không tìm thấy quiz");
        if (quiz.UserId != command.UserId) return Result<string>.Unauthorized("Bạn không có quyền xóa quiz này");

        // 🔧 (2026-09-12, đợt 10) Quiz của KHOÁ HỌC hoặc quiz đã có người làm thì không xoá được.
        //
        // QuizAttempt → Quiz đặt DeleteBehavior.NoAction (xem QuizAttemptConfiguration), nên xoá
        // một quiz đã có lượt làm khiến SaveChanges ném DbUpdateException — người dùng nhận trang
        // lỗi 500 trơ trọi. Và nếu ai đó "sửa" bằng cách đổi sang CASCADE thì toàn bộ lịch sử điểm
        // của mọi sinh viên biến mất im lặng. Chặn ngay ở đây, kèm câu nói rõ phải làm gì.
        if (quiz.CourseId != null)
            return Result<string>.Failure("Quiz này đang thuộc một khoá học — hãy gỡ khỏi khoá trước khi xoá.");
        var soLuot = await _uow.Quizzes.CountAttemptsAsync(quiz.Id, ct);
        if (soLuot > 0)
            return Result<string>.Failure($"Quiz đã có {soLuot} lượt làm — xoá sẽ mất lịch sử điểm. Hãy để lại làm tư liệu ôn tập.");

        await _uow.Quizzes.DeleteAsync(quiz, ct);
        await _uow.SaveChangesAsync(ct);

        return Result<string>.Success("Đã xóa quiz");
    }
}
