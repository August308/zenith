using Zenith.Domain.Entities;

namespace Zenith.Application.Features.Analysis.Remediation;

/// <summary>
/// 🆕 (2026-10-26, đợt 29) Dựng danh sách "lần trả lời" (WeaknessDiagnosis.Answer) từ các lượt làm bài — DÙNG CHUNG
/// một luật với GetWeaknessReportQuery (gom tên chủ đề, bỏ câu chưa được hỏi trong bài thích ứng / chưa kịp làm vì
/// hết giờ, chấm bằng AnswerMatcher) để trang Phân tích và Gia sư không bao giờ nói hai con số khác nhau.
///
/// 🔧 (2026-11-30, đợt 46) Không còn tự đọc AnswersJson: lấy thẳng từ LỚP BẰNG CHỨNG (LearningEvidence, có nhớ theo
/// request) và mang theo câu gốc, xác suất đoán trúng, độ chắc chắn tự báo, nhãn hiểu nhầm, thời gian đọc — đủ để
/// chẩn đoán dùng cùng thước đo với radar.
/// </summary>
public static class WeaknessData
{
    public static List<WeaknessDiagnosis.Answer> FromAttempts(IReadOnlyList<QuizAttempt>? attempts, Func<Quiz, bool>? includeQuiz = null)
    {
        var ketQua = new List<WeaknessDiagnosis.Answer>();
        if (attempts is null || attempts.Count == 0) return ketQua;
        var bc = LearningEvidence.For(attempts);
        var quiz = attempts.Where(a => a.Quiz is not null).GroupBy(a => a.QuizId).ToDictionary(g => g.Key, g => g.First().Quiz);

        foreach (var i in bc.Items)
        {
            if (includeQuiz is not null && (!quiz.TryGetValue(i.QuizId, out var q) || !includeQuiz(q))) continue;
            ketQua.Add(FromItem(i));
        }
        return ketQua;
    }

    public static WeaknessDiagnosis.Answer FromItem(LearningEvidence.Item i) => new(
        i.Topic, i.QuestionId, i.Correct, i.Chosen, i.CorrectAnswer, i.Type, i.Difficulty, i.Seconds, i.AtUtc, i.DocumentId,
        i.QuestionText, i.Chance, i.RootQuestionId, i.Confident, i.MisconceptionTag, i.ReadSeconds, i.AttemptRapid);
}
