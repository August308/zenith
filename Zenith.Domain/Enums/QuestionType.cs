namespace Zenith.Domain.Enums;

/// <summary>
/// Loại câu hỏi trong Quiz.
/// Gemini sẽ sinh câu hỏi theo type này khi generate quiz.
/// </summary>
public enum QuestionType
{
    MultipleChoice = 0,   // 4 lựa chọn A/B/C/D
    TrueFalse      = 1,   // Đúng / Sai
    FillInBlank    = 2    // Điền vào chỗ trống (Phase 2)
}
