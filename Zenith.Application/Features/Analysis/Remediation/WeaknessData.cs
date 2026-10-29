using System.Text.Json;
using Zenith.Application.Features.Quizzes;
using Zenith.Domain.Entities;

namespace Zenith.Application.Features.Analysis.Remediation;

/// <summary>
/// 🆕 (2026-10-26, đợt 29) Dựng danh sách "lần trả lời" (WeaknessDiagnosis.Answer) từ các lượt làm bài — DÙNG CHUNG
/// một luật với GetWeaknessReportQuery (gom tên chủ đề, bỏ câu chưa được hỏi trong bài thích ứng / chưa kịp làm vì
/// hết giờ, chấm bằng AnswerMatcher) để trang Phân tích và Gia sư không bao giờ nói hai con số khác nhau.
/// </summary>
public static class WeaknessData
{
    public static List<WeaknessDiagnosis.Answer> FromAttempts(IReadOnlyList<QuizAttempt>? attempts, Func<Quiz, bool>? includeQuiz = null)
    {
        var ketQua = new List<WeaknessDiagnosis.Answer>();
        if (attempts is null || attempts.Count == 0) return ketQua;
        var bang = TopicCanonicalizer.BuildMap(attempts.SelectMany(a => a.Quiz?.Questions ?? new List<Question>()).Select(q => q.Topic));

        foreach (var luot in attempts.OrderBy(a => a.CompletedAt))
        {
            if (luot.Quiz is null || (includeQuiz is not null && !includeQuiz(luot.Quiz))) continue;
            var traLoi = Doc<Dictionary<Guid, string>>(luot.AnswersJson) ?? new();
            var thoiGian = Doc<Dictionary<Guid, double>>(luot.QuestionTimingsJson) ?? new();
            foreach (var q in luot.Quiz.Questions)
            {
                var daTraLoi = traLoi.TryGetValue(q.Id, out var chon);
                if (!AttemptScoring.ShouldDiagnose(luot.Quiz.IsAdaptive, daTraLoi, luot.RanOutOfTime)) continue;
                double? giay = thoiGian.TryGetValue(q.Id, out var ms) && ms > 0 ? ms / 1000.0 : null;
                ketQua.Add(new WeaknessDiagnosis.Answer(
                    TopicCanonicalizer.Canonical(bang, q.Topic), q.Id,
                    AnswerMatcher.IsCorrect(q.Type, chon, q.CorrectAnswer), chon, q.CorrectAnswer, q.Type,
                    AbilityEstimator.DifficultyOf(q), giay, luot.CompletedAt, luot.Quiz.DocumentId, q.Content));
            }
        }
        return ketQua;
    }

    private static T? Doc<T>(string? json) where T : class
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try { return JsonSerializer.Deserialize<T>(json); } catch (JsonException) { return null; }
    }
}
