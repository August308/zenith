using Zenith.Application.Features.Analysis;
using Zenith.Application.Common;
using Zenith.Domain.Entities;
using Zenith.Domain.Interfaces;

namespace Zenith.Application.Features.Quizzes.Commands;

/// <summary>
/// 🆕 (2026-09-03, đợt 5) Dựng một ĐỀ THI THỬ tổng hợp từ ngân hàng câu hỏi đã có.
///
/// ━━ CỐ Ý KHÔNG GỌI AI ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Cùng ba lý do với Thử thách hằng ngày, cộng thêm một lý do RIÊNG và quan trọng hơn: mục
/// đích của bài thi thử là ĐO NĂNG LỰC, mà muốn đo được thì thước đo phải ổn định. Câu hỏi
/// mới tinh do AI sinh ra chưa ai từng làm nên chưa có độ khó đã hiệu chuẩn — dùng chúng thì
/// điểm số thu được không so sánh được với lần trước, và cả tính năng mất ý nghĩa.
///
/// Lấy từ kho câu đã có nghĩa là phần lớn câu đã qua ItemCalibration, nên tỉ lệ 30/50/20 mà
/// MockExamRules nhắm tới là tỉ lệ THẬT chứ không phải theo nhãn AI tự phong. Hai tính năng
/// của đợt 5 này bổ trợ nhau chính ở chỗ đó.
///
/// ━━ CẦN BAO NHIÊU CÂU TRONG KHO ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Không đủ MinQuestions thì TỪ CHỐI hẳn thay vì dựng một đề ngắn hơn. Một "đề thi thử" 4 câu
/// cho ra một con số điểm mà người học sẽ tin — trong khi 4 câu không nói lên được gì. Thà
/// nói thẳng là chưa đủ dữ liệu.
/// </summary>
public class GenerateMockExamCommand
{
    public Guid UserId { get; set; }
    public int QuestionCount { get; set; } = MockExamRules.DefaultQuestions;

    /// <summary>Giới hạn trong một tài liệu, hoặc null để trộn toàn bộ kho của người dùng.</summary>
    public Guid? DocumentId { get; set; }
}

public class GenerateMockExamCommandHandler
{
    private readonly IUnitOfWork _uow;
    public GenerateMockExamCommandHandler(IUnitOfWork uow) { _uow = uow; }

    public async Task<Result<Guid>> HandleAsync(
        GenerateMockExamCommand command, CancellationToken ct = default)
    {
        // ── Gom kho câu hỏi ─────────────────────────────────────────────────────────────
        var quizzes = await _uow.Quizzes.GetByUserIdAsync(command.UserId, ct);

        var pool = new List<Question>();
        foreach (var q in quizzes)
        {
            // Bỏ chính các đề thi thử cũ ra khỏi kho: nếu không, mỗi lần thi thử lại nhân bản
            // thêm một lớp câu hỏi trùng vào kho, và những câu từng vào đề sẽ ngày càng lấn át
            // — đề thi thử thứ mười sẽ chỉ toàn câu của đề thứ nhất.
            if (q.IsMockExam) continue;

            var full = await _uow.Quizzes.GetWithQuestionsAsync(q.Id, ct);
            if (full == null) continue;

            if (command.DocumentId.HasValue && full.DocumentId != command.DocumentId.Value) continue;

            pool.AddRange(full.Questions);
        }

        // 🔧 (2026-12-09, đợt 50) Bản sao từ bài làm lại / thử thách hằng ngày cùng câu gốc ⇒ chỉ giữ một câu, để một đề
        // không có câu lặp và số câu báo "trong kho" là số câu THẬT khác nhau. Xem MockExamRules.DistinctBySource.
        pool = MockExamRules.DistinctBySource(pool);

        if (pool.Count < MockExamRules.MinQuestions)
            return Result<Guid>.Failure(
                $"Cần ít nhất {MockExamRules.MinQuestions} câu hỏi trong kho để tạo đề thi thử — " +
                $"hiện mới có {pool.Count}. Hãy tạo thêm quiz từ tài liệu trước.");

        var picked = MockExamRules.PickQuestions(pool, command.QuestionCount, Random.Shared);
        if (picked.Count == 0) return Result<Guid>.Failure("Không chọn được câu hỏi nào cho đề thi");

        // ── Dựng đề ─────────────────────────────────────────────────────────────────────
        var exam = new Quiz
        {
            UserId           = command.UserId,
            DocumentId       = command.DocumentId,
            Title            = MockExamRules.BuildTitle(VietnamTime.Now),
            TotalQuestions   = picked.Count,
            IsActive         = true,
            IsMockExam       = true,
            TimeLimitSeconds = MockExamRules.TimeLimitFor(picked.Count)
        };
        await _uow.Quizzes.AddAsync(exam, ct);

        for (var i = 0; i < picked.Count; i++)
        {
            var src = picked[i];

            // NHÂN BẢN câu hỏi chứ không tham chiếu — Question gắn cứng vào một QuizId qua khoá
            // ngoại có cascade. Nhân bản giữ cho việc chấm điểm và WeaknessEngine chạy y hệt
            // quiz thường, không cần một biệt lệ nào. Cùng lập luận với Thử thách hằng ngày.
            exam.Questions.Add(new Question
            {
                QuizId          = exam.Id,
                Type            = src.Type,
                Content         = src.Content,
                OptionsJson     = src.OptionsJson,
                CorrectAnswer   = src.CorrectAnswer,
                Explanation     = src.Explanation,
                Topic           = src.Topic,
                DifficultyLevel = src.DifficultyLevel,

                // Mang theo kết quả hiệu chuẩn của câu gốc. Bản sao chưa từng được ai trả lời
                // nên tự nó không có dữ liệu, nhưng độ khó của NỘI DUNG thì không đổi khi sao
                // chép — vứt đi là mất thông tin đã tốn công học được.
                CalibratedDifficulty  = src.CalibratedDifficulty,
                CalibrationSampleSize = src.CalibrationSampleSize,
                CalibratedAt          = src.CalibratedAt,
                // 🆕 (2026-11-30, đợt 46) Câu gốc + nhãn hiểu nhầm — xem CreateRetryQuizCommand.
                SourceQuestionId      = src.SourceQuestionId ?? src.Id,
                DistractorNotesJson   = DistractorNotes.Copy(src.DistractorNotesJson),

                OrderIndex      = i
            });
        }

        await _uow.SaveChangesAsync(ct);

        await _uow.ActivityLogs.LogAsync(command.UserId, "MockExam:" + exam.Id, null, ct);
        await _uow.SaveChangesAsync(ct);

        return Result<Guid>.Success(exam.Id, $"Đã tạo đề thi thử {picked.Count} câu");
    }
}
