using System.Text.Json;
using Zenith.Application.Features.Quizzes;
using Zenith.Domain.Enums;

namespace Zenith.Application.Features.Courses;

/// <summary>
/// 🆕 (2026-09-12, đợt 10) Luật khi Admin SỬA một câu hỏi AI sinh ra trước khi phát hành.
///
/// ━━ LỖI NGUY HIỂM NHẤT Ở ĐÂY LÀ LỖI IM LẶNG ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Admin sửa chữ trong một lựa chọn ("B. Khoá chính" → "B. Khoá chính (PK)") nhưng quên sửa ô
/// đáp án đúng. Máy chủ vẫn lưu, trang vẫn đẹp — rồi MỌI sinh viên chọn đúng đều bị chấm sai,
/// vì AnswerMatcher so khớp nguyên văn với câu trắc nghiệm. Nên luật bắt buộc đáp án đúng phải
/// khớp một lựa chọn THEO ĐÚNG hàm chấm điểm (AnswerMatcher.IsCorrect) — không tự viết phép so
/// sánh thứ hai, vì hai phép so sánh là hai luật, và lịch sử dự án cho thấy chúng sẽ lệch nhau.
/// </summary>
public static class QuizReviewRules
{
    public const int MaxContent = 2000;
    public const int MaxOption = 500;
    public const int MaxTopic = 60;

    /// <summary>Tách ô lựa chọn (mỗi dòng một lựa chọn), bỏ dòng trống.</summary>
    public static List<string> ParseOptions(string? raw)
        => (raw ?? "").Split('\n').Select(x => x.Trim().TrimEnd('\r').Trim()).Where(x => x.Length > 0).ToList();

    public static string OptionsToJson(List<string> options) => JsonSerializer.Serialize(options);

    /// <summary>Đọc OptionsJson cũ an toàn — JSON hỏng thì trả rỗng thay vì làm sập trang duyệt.</summary>
    public static List<string> OptionsFromJson(string? json)
    {
        try { return JsonSerializer.Deserialize<List<string>>(json ?? "[]") ?? new(); }
        catch (JsonException) { return new(); }
    }

    public static List<string> Validate(QuestionType type, string? content, List<string> options, string? correct, string? topic)
    {
        var loi = new List<string>();
        if (string.IsNullOrWhiteSpace(content)) loi.Add("Nội dung câu hỏi không được trống.");
        else if (content.Length > MaxContent) loi.Add($"Nội dung tối đa {MaxContent} ký tự.");
        if (string.IsNullOrWhiteSpace(correct)) loi.Add("Chưa nhập đáp án đúng.");
        if (string.IsNullOrWhiteSpace(topic)) loi.Add("Chủ đề không được trống — phân tích điểm yếu nhóm câu theo chủ đề.");
        else if (topic.Trim().Length > MaxTopic) loi.Add($"Chủ đề tối đa {MaxTopic} ký tự.");

        if (type != QuestionType.FillInBlank)
        {
            if (options.Count < 2) loi.Add("Câu trắc nghiệm cần ít nhất 2 lựa chọn.");
            if (options.Any(o => o.Length > MaxOption)) loi.Add($"Mỗi lựa chọn tối đa {MaxOption} ký tự.");
            if (options.Distinct(StringComparer.Ordinal).Count() != options.Count) loi.Add("Có hai lựa chọn trùng nhau.");
            if (!string.IsNullOrWhiteSpace(correct) && !options.Any(o => AnswerMatcher.IsCorrect(type, o, correct)))
                loi.Add("Đáp án đúng phải trùng NGUYÊN VĂN một lựa chọn — nếu không, mọi sinh viên chọn đúng sẽ bị chấm sai.");
        }
        return loi;
    }
}
