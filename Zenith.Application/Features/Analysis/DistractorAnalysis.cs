using System.Text.Json;
using Zenith.Domain.Entities;
using Zenith.Domain.Enums;

namespace Zenith.Application.Features.Analysis;

/// <summary>
/// 🆕 (2026-09-18, đợt 15) PHÂN TÍCH PHƯƠNG ÁN NHIỄU — chẩn đoán HIỂU NHẦM, không chỉ đếm sai.
///
/// ━━ Ý TƯỞNG ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Hệ thống đã lưu người học chọn phương án NÀO (AnswersJson), nhưng chưa bao giờ đọc con số
/// đó — chỉ dùng để so đúng/sai rồi bỏ. Mà trong trắc nghiệm, việc một người liên tục chọn
/// CÙNG MỘT phương án sai mới là thông tin quý nhất: nó chỉ đúng chỗ hiểu sai, chứ không chỉ
/// nói "bạn yếu 45%".
///
/// Ví dụ: sai 6 câu về khoá, trong đó 5 lần đều chọn phương án nói "khoá ngoại có thể NULL"
/// ⇒ kết luận không phải "yếu chủ đề khoá" mà là "đang nhầm khoá ngoại với khoá chính".
///
/// ━━ RANH GIỚI ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Lớp này chỉ ĐẾM và XẾP HẠNG — hoàn toàn thuần, không I/O, không AI. Việc diễn giải thành
/// lời (gọi mô hình một lần cho cả báo cáo) nằm ở nơi gọi. Tách như vậy vì phần đếm là thứ
/// phải luôn đúng và test được, còn phần diễn giải thì có thể hỏng, chậm, hoặc bị tắt.
/// </summary>
public static class DistractorAnalysis
{
    /// <summary>Số lần chọn tối thiểu để coi là một kiểu nhầm LẶP LẠI, không phải ngẫu nhiên.</summary>
    public const int MinRepeats = 3;

    /// <summary>Tỉ lệ tối thiểu trên tổng số lần sai của chủ đề — dưới mức này thì không nổi bật.</summary>
    public const double MinShare = 0.4;

    /// <summary>Số kiểu nhầm nhiều nhất trả về, để lời nhắc gửi AI không phình.</summary>
    public const int MaxPatterns = 3;

    /// <summary>Một kiểu nhầm lặp lại.</summary>
    /// <param name="Topic">Chủ đề (đã gom nhãn).</param>
    /// <param name="ChosenAnswer">Phương án sai được chọn đi chọn lại.</param>
    /// <param name="CorrectAnswer">Đáp án đúng tương ứng, để AI biết hai bên khác nhau ở đâu.</param>
    /// <param name="Times">Số lần chọn.</param>
    /// <param name="ShareOfWrong">Tỉ lệ trên tổng số lần sai của chủ đề đó.</param>
    /// <param name="SampleQuestion">Một câu hỏi tiêu biểu, làm ngữ cảnh cho AI.</param>
    public sealed record Pattern(
        string Topic, string ChosenAnswer, string CorrectAnswer,
        int Times, double ShareOfWrong, string SampleQuestion);

    /// <summary>
    /// Tìm các kiểu nhầm lặp lại từ lịch sử làm bài.
    /// </summary>
    /// <param name="attempts">Các lượt làm bài, đã nạp kèm Quiz.Questions.</param>
    /// <param name="topicMap">Bảng gom nhãn chủ đề (TopicCanonicalizer.BuildMap).</param>
    public static List<Pattern> Find(
        IReadOnlyList<QuizAttempt>? attempts,
        Dictionary<string, string>? topicMap)
    {
        var kq = new List<Pattern>();
        if (attempts == null || attempts.Count == 0) return kq;

        // (chủ đề, phương án đã chọn) → số lần, cùng một câu hỏi tiêu biểu và đáp án đúng.
        var dem = new Dictionary<(string Topic, string Chosen), (int Times, string Correct, string Sample)>();
        var tongSai = new Dictionary<string, int>(StringComparer.Ordinal);

        foreach (var attempt in attempts)
        {
            Dictionary<Guid, string> answers;
            try
            {
                answers = string.IsNullOrWhiteSpace(attempt.AnswersJson)
                    ? new Dictionary<Guid, string>()
                    : JsonSerializer.Deserialize<Dictionary<Guid, string>>(attempt.AnswersJson) ?? new();
            }
            catch (JsonException) { continue; }

            if (attempt.Quiz?.Questions == null) continue;

            foreach (var q in attempt.Quiz.Questions)
            {
                // Chỉ xét câu TRẮC NGHIỆM đã thực sự chọn một phương án: câu điền khuyết thì
                // mỗi người gõ một kiểu nên đếm theo chuỗi là vô nghĩa, còn câu bỏ trống thì
                // không có "phương án được chọn" nào để nói.
                if (q.Type != QuestionType.MultipleChoice) continue;
                if (!answers.TryGetValue(q.Id, out var chon) || string.IsNullOrWhiteSpace(chon)) continue;
                if (Zenith.Application.Features.Quizzes.AnswerMatcher.IsCorrect(q.Type, chon, q.CorrectAnswer)) continue;

                var topic = TopicCanonicalizer.Canonical(topicMap, q.Topic);
                tongSai[topic] = tongSai.GetValueOrDefault(topic) + 1;

                var khoa = (topic, chon.Trim());
                if (dem.TryGetValue(khoa, out var cu))
                    dem[khoa] = (cu.Times + 1, cu.Correct, cu.Sample);
                else
                    dem[khoa] = (1, q.CorrectAnswer, q.Content);
            }
        }

        foreach (var (khoa, gt) in dem)
        {
            var tong = tongSai.GetValueOrDefault(khoa.Topic);
            if (tong <= 0) continue;

            var tiLe = (double)gt.Times / tong;

            // Đòi CẢ HAI điều kiện. Chỉ số lần thì một người làm nhiều bài sẽ sinh ra vô số
            // "kiểu nhầm" chẳng nói lên gì; chỉ tỉ lệ thì sai đúng một câu đã thành 100%.
            if (gt.Times < MinRepeats || tiLe < MinShare) continue;

            kq.Add(new Pattern(khoa.Topic, khoa.Chosen, gt.Correct, gt.Times, Math.Round(tiLe, 2), gt.Sample));
        }

        return kq
            .OrderByDescending(p => p.Times)
            .ThenByDescending(p => p.ShareOfWrong)
            .ThenBy(p => p.Topic, StringComparer.Ordinal)   // hoà thì theo tên, để kết quả tái lập được
            .Take(MaxPatterns)
            .ToList();
    }

    /// <summary>Lời dặn hệ thống cho mô hình khi diễn giải các kiểu nhầm.</summary>
    public const string SystemPrompt =
        "Bạn là giáo viên đang xem bài làm của một học sinh. Bạn được cho biết học sinh đó " +
        "nhiều lần chọn cùng một phương án SAI. Nhiệm vụ: nói ra HIỂU NHẦM nằm phía sau việc " +
        "chọn lặp lại đó, bằng tiếng Việt, tối đa hai câu cho mỗi mục. Nói thẳng vào khái niệm " +
        "bị lẫn (ví dụ: \"bạn đang nhầm khoá ngoại với khoá chính\"), KHÔNG nhắc lại điểm số, " +
        "KHÔNG khuyên chung chung kiểu \"hãy ôn thêm\". Nếu không đủ căn cứ để chỉ ra hiểu nhầm " +
        "cụ thể, hãy nói thẳng là chưa đủ dữ liệu.";

    /// <summary>
    /// Dựng lời nhắc cho MỘT lượt gọi mô hình bao trọn mọi kiểu nhầm — một lượt gọi cho cả
    /// báo cáo, không phải mỗi kiểu một lượt.
    /// </summary>
    public static string BuildPrompt(IReadOnlyList<Pattern>? patterns)
    {
        if (patterns == null || patterns.Count == 0) return string.Empty;

        var sb = new System.Text.StringBuilder();
        sb.AppendLine("Dưới đây là những lần học sinh chọn lặp lại cùng một phương án sai:");
        sb.AppendLine();

        var i = 1;
        foreach (var p in patterns)
        {
            sb.AppendLine($"{i}. Chủ đề: {MotDong(p.Topic)}");
            sb.AppendLine($"   Câu hỏi tiêu biểu: {MotDong(p.SampleQuestion)}");
            sb.AppendLine($"   Học sinh đã chọn ({p.Times} lần): {MotDong(p.ChosenAnswer)}");
            sb.AppendLine($"   Đáp án đúng: {MotDong(p.CorrectAnswer)}");
            sb.AppendLine();
            i++;
        }

        sb.Append("Với mỗi mục, hãy chỉ ra hiểu nhầm phía sau. Trả lời dạng danh sách đánh số tương ứng.");
        return sb.ToString();
    }

    /// <summary>
    /// Ép về một dòng và cắt ngắn.
    ///
    /// Nội dung câu hỏi và phương án đều do AI sinh ra từ tài liệu NGƯỜI DÙNG tải lên, nên phải
    /// coi là chữ không tin được: xuống dòng trong đó có thể giả mạo cấu trúc đánh số của lời
    /// nhắc và khiến mô hình đọc sai mục nào là mục nào.
    /// </summary>
    private static string MotDong(string? s)
    {
        var t = (s ?? string.Empty).Replace('\r', ' ').Replace('\n', ' ').Trim();
        while (t.Contains("  ")) t = t.Replace("  ", " ");
        return t.Length <= 300 ? t : t[..300] + "…";
    }
}
