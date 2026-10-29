namespace Zenith.Application.Common.DTOs.Quiz;
public class QuizDto
{
    public Guid Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public int TotalQuestions { get; set; }
    public string? DocumentTitle { get; set; }
    public int AttemptCount { get; set; }
    public double? LastScore { get; set; }
    public DateTime CreatedAt { get; set; }
}