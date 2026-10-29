using Zenith.Domain.Entities;
using Zenith.Domain.Enums;

namespace Zenith.Application.Tests;

/// <summary>
/// 🆕 (2026-08-29) Bộ dựng dữ liệu giả cho test.
///
/// WeaknessEngine đọc dữ liệu qua đường <c>attempt.Quiz.Questions</c> và <c>attempt.AnswersJson</c>,
/// nên muốn test được thì phải dựng cả cụm Quiz + Question + đáp án đã chọn cho khớp nhau.
/// Gom hết vào đây để mỗi bài test chỉ còn một dòng mô tả đúng tình huống nó quan tâm.
/// </summary>
internal static class TestData
{
    /// <summary>
    /// Dựng 1 lượt làm bài.
    /// </summary>
    /// <param name="daysAgo">Bài này làm cách đây bao nhiêu ngày (0 = vừa xong).</param>
    /// <param name="topicResults">
    /// Mỗi phần tử là (tên chủ đề, số câu đúng, tổng số câu) của chủ đề đó trong bài này.
    /// </param>
    /// <param name="timeTakenSeconds">Thời gian làm bài — dữ liệu sống còn cho IsSuspectedGuessing.</param>
    public static QuizAttempt Attempt(
        double daysAgo,
        (string Topic, int Correct, int Total)[] topicResults,
        int timeTakenSeconds = 300)
    {
        var quiz = new Quiz { Title = "Quiz test", IsActive = true };
        var answers = new Dictionary<Guid, string>();

        int correctTotal = 0, questionTotal = 0;

        foreach (var (topic, correct, total) in topicResults)
        {
            for (int i = 0; i < total; i++)
            {
                var q = new Question
                {
                    QuizId        = quiz.Id,
                    Type          = QuestionType.MultipleChoice,
                    Content       = $"{topic} câu {i + 1}",
                    OptionsJson   = "[\"A. dung\",\"B. sai\"]",
                    CorrectAnswer = "A. dung",
                    Topic         = topic,
                    OrderIndex    = questionTotal
                };
                quiz.Questions.Add(q);

                // i < correct  ⇒ chọn đúng đáp án; ngược lại chọn sai
                answers[q.Id] = i < correct ? "A. dung" : "B. sai";

                questionTotal++;
            }
            correctTotal += correct;
        }

        quiz.TotalQuestions = questionTotal;

        var score = questionTotal > 0
            ? (int)Math.Round((double)correctTotal / questionTotal * 100)
            : 0;

        return new QuizAttempt
        {
            QuizId           = quiz.Id,
            Quiz             = quiz,
            Score            = score,
            CorrectCount     = correctTotal,
            TotalCount       = questionTotal,
            TimeTakenSeconds = timeTakenSeconds,
            AnswersJson      = System.Text.Json.JsonSerializer.Serialize(answers),
            CompletedAt      = DateTime.UtcNow.AddDays(-daysAgo)
        };
    }

    /// <summary>
    /// Rút gọn cho trường hợp chỉ cần 1 chủ đề duy nhất.
    /// </summary>
    public static QuizAttempt Attempt(double daysAgo, string topic, int correct, int total, int timeTakenSeconds = 300)
        => Attempt(daysAgo, new[] { (topic, correct, total) }, timeTakenSeconds);

    /// <summary>
    /// BuildReport nhận danh sách đã sắp xếp CompletedAt GIẢM DẦN (mới nhất trước) — đúng như
    /// IQuizRepository.GetAllAttemptsByUserAsync trả về. Test phải tôn trọng quy ước đó, nếu
    /// không các pattern "3 lần gần nhất" sẽ đọc nhầm đầu kia của danh sách.
    /// </summary>
    public static List<QuizAttempt> Descending(params QuizAttempt[] attempts)
        => attempts.OrderByDescending(a => a.CompletedAt).ToList();
}
