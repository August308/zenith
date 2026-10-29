using System.Text.Json;
using Zenith.Application.Common;
using Zenith.Application.Common.DTOs.Quiz;
using Zenith.Domain.Interfaces;

namespace Zenith.Application.Features.Quizzes.Queries;

/// <summary>
/// 🆕 (2026-08-25) Trước đây SubmitQuizCommandHandler trả QuizResultDto trực tiếp nhưng
/// QuizController.Submit chỉ redirect sang /quiz/result/{attemptId} (dữ liệu bị mất qua
/// redirect) — không có handler nào load lại kết quả theo attemptId. Query này bù vào chỗ đó:
/// đọc lại QuizAttempt.AnswersJson đã lưu + Quiz.Questions để dựng lại đúng QuizResultDto.
/// </summary>
public class GetQuizAttemptQuery { public Guid AttemptId { get; set; } public Guid UserId { get; set; } }

public class GetQuizAttemptQueryHandler
{
    private readonly IUnitOfWork _uow;
    public GetQuizAttemptQueryHandler(IUnitOfWork uow) { _uow = uow; }

    public async Task<Result<QuizResultDto>> HandleAsync(GetQuizAttemptQuery query, CancellationToken ct = default)
    {
        var attempt = await _uow.Quizzes.GetAttemptByIdAsync(query.AttemptId, ct);
        if (attempt == null || attempt.UserId != query.UserId)
            return Result<QuizResultDto>.NotFound("Không tìm thấy kết quả bài quiz");

        // 🔧 (2026-09-03) Đọc AnswersJson phải NUỐT lỗi định dạng.
        //
        // Ba nơi khác đọc đúng cột này (GetWeaknessReportQuery, GetStudyPlanQuery,
        // WeaknessSnapshotJob) đều đã bọc try/catch, và WeaknessEngineTests khoá hành vi đó
        // lại. Riêng đây thì không — nên một bản ghi cũ có JSON méo (đổi định dạng giữa các
        // đợt, ghi dở do mất kết nối) làm SẬP HẲN trang Kết quả bằng JsonException, và kéo
        // theo cả CreateRetryQuizCommand lẫn CreateFlashcardsFromMistakesCommand vì hai lệnh
        // đó gọi lại chính handler này.
        //
        // Mất phần đáp án đã chọn thì trang vẫn hiện được câu hỏi và đáp án đúng — hỏng một
        // phần vẫn hơn hỏng cả trang.
        Dictionary<Guid, string> answers;
        try
        {
            answers = string.IsNullOrWhiteSpace(attempt.AnswersJson)
                ? new Dictionary<Guid, string>()
                : (JsonSerializer.Deserialize<Dictionary<Guid, string>>(attempt.AnswersJson) ?? new Dictionary<Guid, string>());
        }
        catch (JsonException)
        {
            answers = new Dictionary<Guid, string>();
        }

        // 🆕 (2026-09-01) Bài THÍCH ỨNG: chỉ liệt kê những câu đã thực sự được hỏi.
        // Kho câu hỏi lớn hơn số câu phải làm (xem AdaptiveQuizEngine), nên nếu liệt kê cả kho
        // thì trang Kết quả sẽ trưng ra những câu người học chưa từng nhìn thấy và đánh dấu là
        // SAI — vừa sai sự thật, vừa lộ luôn đáp án của các câu dành cho lượt làm sau.
        // Phải áp dụng ở CẢ hai nơi (đây và SubmitQuizCommand) vì trang Kết quả dựng lại DTO từ
        // DB sau redirect chứ không dùng lại DTO lúc chấm.
        var servedQuestions = attempt.Quiz.IsAdaptive
            ? attempt.Quiz.Questions.Where(q => answers.ContainsKey(q.Id))
            : attempt.Quiz.Questions;

        var qResults = servedQuestions.OrderBy(q => q.OrderIndex).Select(q =>
        {
            answers.TryGetValue(q.Id, out var selected);
            return new QuestionResultDto
            {
                QuestionId = q.Id,
                Content = q.Content,
                SelectedAnswer = selected ?? "",
                // 🔧 (2026-09-02, đợt 4) Câu điền khuyết có thể lưu nhiều biến thể ngăn bằng
                // "|"; hiện nguyên chuỗi đó ra trông như lỗi dữ liệu.
                CorrectAnswer = Zenith.Application.Features.Quizzes.AnswerMatcher
                    .DisplayAnswer(q.Type, q.CorrectAnswer),
                Explanation = q.Explanation,
                Topic = q.Topic,
                // 🔧 (2026-09-02, đợt 4) Cùng luật chấm với SubmitQuizCommand. Trang Kết quả
                // dựng LẠI từ DB sau redirect chứ không dùng lại DTO lúc chấm, nên nếu hai nơi
                // chấm khác nhau thì người học thấy điểm một đằng, chi tiết từng câu một nẻo.
                IsCorrect = Zenith.Application.Features.Quizzes.AnswerMatcher
                    .IsCorrect(q.Type, selected, q.CorrectAnswer),
                DifficultyLevel = q.DifficultyLevel,
                Type = q.Type
            };
        }).ToList();

        return Result<QuizResultDto>.Success(new QuizResultDto
        {
            AttemptId = attempt.Id,
            QuizId = attempt.QuizId,
            Score = attempt.Score,
            CorrectCount = attempt.CorrectCount,
            TotalCount = attempt.TotalCount,
            TimeTakenSeconds = attempt.TimeTakenSeconds,
            Questions = qResults,

            // 🆕 (2026-09-03, đợt 5) Cờ đề thi thử phải mang theo ở CẢ HAI đường dựng
            // QuizResultDto (đây và SubmitQuizCommand) — đúng bài học từ phần bài thích ứng
            // ở trên: trang Kết quả dựng LẠI từ cơ sở dữ liệu sau redirect.
            IsMockExam = attempt.Quiz.IsMockExam

            // ⚠️ CỐ Ý KHÔNG dựng lại MockExamVerdict ở đây. Nó cần biết bài có bị HẾT GIỜ hay
            // không, mà thông tin đó chỉ trình duyệt biết tại thời điểm nộp và không được lưu
            // xuống cơ sở dữ liệu. QuizController chuyển nhận xét qua TempData cho đúng một
            // lần hiển thị ngay sau khi nộp; mở lại kết quả cũ thì không có nhận xét — thà
            // không hiện còn hơn hiện một câu đoán bừa.
        });
    }
}
