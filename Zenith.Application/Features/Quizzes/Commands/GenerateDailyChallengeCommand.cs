using Zenith.Application.Features.Analysis;
using Zenith.Application.Common;
using Zenith.Application.Features.Analysis.Queries;
using Zenith.Domain.Entities;
using Zenith.Domain.Interfaces;

namespace Zenith.Application.Features.Quizzes.Commands;

public class GenerateDailyChallengeCommand { public Guid UserId { get; set; } }

/// <summary>
/// 🆕 (2026-08-29) F-LH-13 — sinh bộ 5 câu "Thử thách hằng ngày" cho 1 user.
///
/// CỐ TÌNH KHÔNG GỌI AI: thử thách lấy lại câu hỏi từ kho quiz người dùng đã có, ưu tiên chủ đề
/// đang yếu (dùng lại chính TopicStats của WeaknessEngine). Ba lý do:
///   1. Job chạy cho TOÀN BỘ user mỗi sáng — gọi Gemini cho từng người sẽ tốn tiền tuyến tính.
///   2. Ôn lại đúng câu từng làm sai mới là mục đích của spaced repetition, câu mới tinh thì không.
///   3. Job không phụ thuộc mạng ⇒ không hỏng khi provider AI chập chờn (rủi ro R-11 trong SRS).
///
/// Câu hỏi được NHÂN BẢN (tạo Question row mới) chứ không tham chiếu, vì Question gắn cứng vào
/// một QuizId (khoá ngoại + cascade). Nhân bản giữ cho việc chấm điểm và WeaknessEngine chạy y
/// như quiz thường, không cần biệt lệ nào.
/// </summary>
public class GenerateDailyChallengeCommandHandler
{
    private readonly IUnitOfWork _uow;

    public GenerateDailyChallengeCommandHandler(IUnitOfWork uow) { _uow = uow; }

    public async Task<Result<Guid>> HandleAsync(GenerateDailyChallengeCommand command, CancellationToken ct = default)
    {
        // Đã có thử thách còn hiệu lực thì thôi, không sinh trùng
        var existing = await FindActiveChallengeQuizIdAsync(_uow, command.UserId, ct);
        if (existing.HasValue) return Result<Guid>.Success(existing.Value, "Đã có thử thách cho hôm nay");

        // Gom kho câu hỏi từ các quiz cũ của user
        var quizzes = await _uow.Quizzes.GetByUserIdAsync(command.UserId, ct);
        var pool = new List<Question>();
        foreach (var q in quizzes)
        {
            var full = await _uow.Quizzes.GetWithQuestionsAsync(q.Id, ct);
            if (full != null) pool.AddRange(full.Questions);
        }

        // 🔧 (2026-12-09, đợt 50) Thử thách cũ, bài làm lại và đề thi thử đều là bản sao câu gốc — gộp theo câu gốc để
        // 5 câu hôm nay không có câu lặp, và câu từng sai nhiều lần không được bốc nhiều hơn. Xem MockExamRules.DistinctBySource.
        pool = MockExamRules.DistinctBySource(pool);

        if (pool.Count == 0)
            return Result<Guid>.Failure("Chưa có câu hỏi nào để tạo thử thách — hãy tạo quiz trước");

        // Độ chính xác theo chủ đề, lấy từ chính WeaknessEngine (hàm thuần, không I/O thêm)
        var attempts = await _uow.Quizzes.GetAllAttemptsByUserAsync(command.UserId, ct);
        var topicAccuracy = attempts.Count > 0
            ? GetWeaknessReportQueryHandler.BuildReport(attempts).TopicStats
                .ToDictionary(t => t.Topic, t => t.AccuracyPercent)
            : new Dictionary<string, double>();

        var picked = DailyChallengeRules.PickQuestions(pool, topicAccuracy, Random.Shared);
        if (picked.Count == 0)
            return Result<Guid>.Failure("Không chọn được câu hỏi nào cho thử thách");

        var challenge = new Quiz
        {
            UserId         = command.UserId,
            DocumentId     = null,                       // Thử thách trộn từ nhiều tài liệu
            Title          = DailyChallengeRules.BuildTitle(VietnamTime.Now),
            TotalQuestions = picked.Count,
            IsActive       = true
        };
        await _uow.Quizzes.AddAsync(challenge, ct);

        for (int i = 0; i < picked.Count; i++)
        {
            var src = picked[i];
            challenge.Questions.Add(new Question
            {
                QuizId        = challenge.Id,
                Type          = src.Type,
                Content       = src.Content,
                OptionsJson   = src.OptionsJson,
                CorrectAnswer = src.CorrectAnswer,
                Explanation   = src.Explanation,
                Topic         = src.Topic,
                // 🔧 (2026-09-03) Phải sao chép cả DifficultyLevel.
                // Thiếu dòng này thì mọi câu trong Thử thách hằng ngày rơi về giá trị mặc
                // định 2, dù câu gốc là 1 hay 3. Trang Kết quả dùng chính trường này để nói
                // "sai ở câu DỄ mới là điều đáng lo" — mất nó thì lời khuyên đó thành bịa.
                DifficultyLevel = src.DifficultyLevel,
                OrderIndex    = i,
                // 🆕 (2026-11-30, đợt 46) Câu gốc + nhãn hiểu nhầm + hiệu chuẩn — xem CreateRetryQuizCommand.
                SourceQuestionId      = src.SourceQuestionId ?? src.Id,
                DistractorNotesJson   = DistractorNotes.Copy(src.DistractorNotesJson),
                CalibratedDifficulty  = src.CalibratedDifficulty,
                CalibrationSampleSize = src.CalibrationSampleSize,
                CalibratedAt          = src.CalibratedAt,
                CognitiveLevel        = src.CognitiveLevel
            });
        }

        await _uow.SaveChangesAsync(ct);

        // Dấu nhận diện: log này chính là thứ Dashboard và SubmitQuiz tra cứu
        await _uow.ActivityLogs.LogAsync(
            command.UserId,
            DailyChallengeRules.BuildAction(challenge.Id),
            null,
            ct);
        await _uow.SaveChangesAsync(ct);

        return Result<Guid>.Success(challenge.Id, "Đã tạo thử thách hôm nay");
    }

    /// <summary>
    /// Tìm quiz thử thách còn hiệu lực (trong 24h) của user. Đặt static + public để Dashboard và
    /// SubmitQuiz dùng chung, khỏi mỗi nơi tự viết lại cách dò log một kiểu.
    /// </summary>
    public static async Task<Guid?> FindActiveChallengeQuizIdAsync(IUnitOfWork uow, Guid userId, CancellationToken ct = default)
    {
        var since = DateTime.UtcNow.AddHours(-24);
        var logs = await uow.ActivityLogs.FindAsync(
            x => x.UserId == userId && x.Timestamp >= since && x.Action.StartsWith(DailyChallengeRules.ActionPrefix), ct);

        var latest = logs.OrderByDescending(l => l.Timestamp).FirstOrDefault();
        if (latest == null) return null;
        if (!DailyChallengeRules.IsStillValid(latest.Timestamp, DateTime.UtcNow)) return null;

        return DailyChallengeRules.TryParseQuizId(latest.Action);
    }
}
