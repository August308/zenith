namespace Zenith.Application.Common.DTOs.Quiz;
public class GenerateQuizDto
{
    public Guid DocumentId { get; set; }
    public string Title { get; set; } = string.Empty;
    public int QuestionCount { get; set; } = 10;   // 5–30
    public string QuestionType { get; set; } = "multiple_choice";

    // 🆕 (2026-08-25) Độ khó — "easy" | "medium" | "hard". Wire vào prompt AI (GeminiAiService)
    // để câu hỏi sinh ra thực sự khó/dễ khác nhau, không chỉ là 1 tham số bỏ xó.
    public string Difficulty { get; set; } = "medium";
}