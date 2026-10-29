using System.Text;
using System.Text.Json;
using Zenith.Application.Features.Quizzes;
using Zenith.Domain.Entities;
using Zenith.Domain.Enums;

namespace Zenith.Application.Features.Analysis.Remediation;

/// <summary>
/// 🆕 (2026-10-26, đợt 29) Prompt + bộ đọc kết quả AI của vòng chữa: (a) KHO CÂU MỚI nhiều dạng, nhiều mức;
/// (b) CHẤM BÀI TỰ GIẢI THÍCH. Thuần — đọc JSON hỏng/cụt thì bỏ phần hỏng, không ném lỗi (đã gặp ở đợt 27: mô hình
/// trả JSON bị cắt giữa chừng khi chạm hạn mức token).
/// </summary>
public static class RemediationPrompts
{
    public const int MaxPassageChars = 6000;

    public const string PoolSystem =
        "Bạn là giảng viên ra đề kiểm tra mức HIỂU cho sinh viên Việt Nam. Chỉ dùng kiến thức có trong đoạn tài liệu được cung cấp. " +
        "Trả về DUY NHẤT một đối tượng JSON đúng định dạng yêu cầu, không lời dẫn, không bọc khối mã.";

    /// <summary>Prompt sinh kho câu: đủ ba dạng, đủ ba mức, câu mức 3 phải là TÌNH HUỐNG chứ không hỏi lại định nghĩa.</summary>
    public static string BuildPoolPrompt(string topic, string passages, int count, string? misconception)
    {
        var sb = new StringBuilder();
        sb.Append("Chủ đề: \"").Append(topic).AppendLine("\"");
        sb.Append("Hãy viết ").Append(count).AppendLine(" câu hỏi MỚI về đúng chủ đề này, dựa HOÀN TOÀN vào tài liệu dưới đây.");
        sb.AppendLine("Yêu cầu bắt buộc:");
        sb.AppendLine("- Trộn ba dạng: \"mc\" (trắc nghiệm 4 phương án), \"tf\" (Đúng/Sai — options là [\"Đúng\",\"Sai\"]), \"fill\" (câu có đúng một chỗ trống ghi là ___, người học điền 1–4 từ; options rỗng; correctAnswer có thể ghi nhiều cách viết, ngăn bằng |; đề bài KHÔNG được chứa sẵn đáp án).");
        sb.AppendLine("- Trộn ba mức nhận thức trong trường \"level\": 1 = nhớ (định nghĩa, sự kiện), 2 = hiểu (giải thích, so sánh, phân biệt), 3 = vận dụng (một TÌNH HUỐNG cụ thể, người học phải áp dụng kiến thức để chọn — KHÔNG hỏi lại định nghĩa).");
        sb.AppendLine("- Ít nhất 1/3 số câu là level 3, ít nhất 1/3 là level 2.");
        sb.AppendLine("- Mỗi câu hỏi một ý KHÁC nhau; không viết hai câu chỉ đổi chữ.");
        sb.AppendLine("- Với \"mc\": correctAnswer phải trùng NGUYÊN VĂN một phương án; các phương án sai phải hợp lý (lỗi hiểu sai thường gặp), không có \"Tất cả đều đúng\".");
        if (!string.IsNullOrWhiteSpace(misconception))
            sb.Append("- Người học đang HIỂU NHẦM theo hướng: «").Append(misconception.Trim()).AppendLine("». Hãy có ít nhất 3 câu mà người hiểu nhầm như vậy sẽ chọn sai, người hiểu đúng sẽ chọn đúng.");
        sb.AppendLine("- explanation: 1–2 câu giải thích vì sao đáp án đúng, dẫn ý từ tài liệu.");
        sb.AppendLine();
        sb.AppendLine("Định dạng:");
        sb.AppendLine("{\"questions\":[{\"type\":\"mc|tf|fill\",\"level\":1,\"content\":\"...\",\"options\":[\"...\"],\"correctAnswer\":\"...\",\"explanation\":\"...\"}]}");
        sb.AppendLine();
        sb.AppendLine("TÀI LIỆU:");
        sb.AppendLine(passages.Length <= MaxPassageChars ? passages : passages[..MaxPassageChars]);
        return sb.ToString();
    }

    /// <summary>Đọc kho câu AI trả về thành Question (chưa có QuizId). Câu không hợp lệ bị bỏ (QuestionQualityValidator).</summary>
    public static List<Question> ParsePool(string? json, string topic)
    {
        var ds = new List<Question>();
        if (string.IsNullOrWhiteSpace(json)) return ds;
        JsonElement mang;
        JsonDocument? doc = null;
        try
        {
            doc = JsonDocument.Parse(CatJson(json));
            mang = doc.RootElement.ValueKind == JsonValueKind.Array ? doc.RootElement
                 : doc.RootElement.TryGetProperty("questions", out var q) ? q : default;
            if (mang.ValueKind != JsonValueKind.Array) return ds;
            foreach (var it in mang.EnumerateArray())
            {
                if (it.ValueKind != JsonValueKind.Object) continue;
                var loai = Chu(it, "type").ToLowerInvariant() switch
                {
                    "tf" or "true_false" => QuestionType.TrueFalse,
                    "fill" or "fill_blank" => QuestionType.FillInBlank,
                    _ => QuestionType.MultipleChoice,
                };
                var pa = it.TryGetProperty("options", out var o) && o.ValueKind == JsonValueKind.Array
                    ? o.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString()!.Trim()).Where(x => x.Length > 0).ToList()
                    : new List<string>();
                if (loai == QuestionType.TrueFalse) pa = new List<string> { "Đúng", "Sai" };
                if (loai == QuestionType.FillInBlank) pa = new List<string>();
                var muc = it.TryGetProperty("level", out var l) && l.ValueKind == JsonValueKind.Number && l.TryGetInt32(out var m) ? Math.Clamp(m, 1, 3) : 2;
                var cau = new Question
                {
                    Type = loai,
                    Content = Chu(it, "content"),
                    OptionsJson = JsonSerializer.Serialize(pa),
                    CorrectAnswer = ChuanDapAnDungSai(loai, Chu(it, "correctAnswer")),
                    Explanation = Chu(it, "explanation") is { Length: > 0 } e ? e : null,
                    Topic = topic.Length > 64 ? topic[..64] : topic,
                    CognitiveLevel = muc,
                    DifficultyLevel = muc,   // mức nhận thức cao ⇒ thường khó hơn; hiệu chuẩn Rasch sẽ sửa lại bằng dữ liệu thật
                };
                // Trắc nghiệm: đáp án phải trùng NGUYÊN VĂN một phương án (AnswerMatcher so khớp chính xác), trong khi bộ
                // kiểm định chấp nhận "TCP" khớp "A. TCP". Đưa đáp án về đúng chuỗi của phương án tương ứng.
                if (loai == QuestionType.MultipleChoice)
                {
                    var khop = pa.FirstOrDefault(x => string.Equals(QuestionQualityValidator.StripLabel(x),
                        QuestionQualityValidator.StripLabel(cau.CorrectAnswer), StringComparison.OrdinalIgnoreCase));
                    if (khop is not null) cau.CorrectAnswer = khop;
                }
                if (QuestionQualityValidator.Validate(cau).IsValid) ds.Add(cau);
            }
        }
        catch (JsonException) { /* JSON hỏng ⇒ giữ những câu đã đọc được */ }
        finally { doc?.Dispose(); }
        for (var i = 0; i < ds.Count; i++) ds[i].OrderIndex = i;
        return ds;
    }

    // ── Chấm bài tự giải thích ──────────────────────────────────────────────────────────────────

    public const string GradeSystem =
        "Bạn là giảng viên chấm bài tự giải thích của sinh viên. Chấm theo Ý (đúng/thiếu/sai so với tài liệu), không chấm văn. " +
        "Trả về DUY NHẤT JSON đúng định dạng, tiếng Việt, ngắn gọn.";

    public static string BuildGradePrompt(string topic, string reference, string? misconception, string explanation)
    {
        var sb = new StringBuilder();
        sb.Append("Chủ đề: \"").Append(topic).AppendLine("\"");
        if (!string.IsNullOrWhiteSpace(misconception))
            sb.Append("Người học từng hiểu nhầm: «").Append(misconception.Trim()).AppendLine("». Nếu bài giải thích vẫn còn cách hiểu này, phải chỉ ra.");
        sb.AppendLine("Nội dung chuẩn (tóm từ tài liệu):");
        sb.AppendLine(reference.Length <= MaxPassageChars ? reference : reference[..MaxPassageChars]);
        sb.AppendLine();
        sb.AppendLine("Bài tự giải thích của người học:");
        sb.AppendLine(explanation);
        sb.AppendLine();
        sb.AppendLine("Liệt kê 2–4 Ý CHÍNH người học cần nêu được. score = phần trăm số ý nêu ĐÚNG (0–100); nêu sai một ý thì trừ thêm.");
        sb.AppendLine("Định dạng: {\"score\":0,\"covered\":[\"ý đã nêu đúng\"],\"missing\":[\"ý còn thiếu hoặc sai\"],\"feedback\":\"1–2 câu góp ý cụ thể\"}");
        return sb.ToString();
    }

    public sealed record Grade(int Score, IReadOnlyList<string> Covered, IReadOnlyList<string> Missing, string Feedback);

    public static Grade? ParseGrade(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            using var doc = JsonDocument.Parse(CatJson(json));
            var r = doc.RootElement;
            if (r.ValueKind != JsonValueKind.Object) return null;
            var diem = r.TryGetProperty("score", out var s) && s.ValueKind == JsonValueKind.Number && s.TryGetDouble(out var d) ? (int)Math.Round(Math.Clamp(d, 0, 100)) : -1;
            if (diem < 0) return null;
            List<string> Mang(string ten) => r.TryGetProperty(ten, out var a) && a.ValueKind == JsonValueKind.Array
                ? a.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString()!.Trim()).Where(x => x.Length > 0).Take(6).ToList()
                : new List<string>();
            return new Grade(diem, Mang("covered"), Mang("missing"), Chu(r, "feedback"));
        }
        catch (JsonException) { return null; }
    }

    // ── Phụ trợ ─────────────────────────────────────────────────────────────────────────────────

    /// <summary>Bỏ khối mã ```json … ``` và phần thừa ngoài ngoặc ngoài cùng (mô hình hay thêm lời dẫn dù đã dặn).</summary>
    public static string CatJson(string s)
    {
        var t = s.Trim();
        var dau = t.IndexOfAny(new[] { '{', '[' });
        var cuoi = Math.Max(t.LastIndexOf('}'), t.LastIndexOf(']'));
        return dau >= 0 && cuoi > dau ? t[dau..(cuoi + 1)] : t;
    }

    private static string Chu(JsonElement e, string ten)
        => e.TryGetProperty(ten, out var v) && v.ValueKind == JsonValueKind.String ? (v.GetString() ?? "").Trim() : "";

    /// <summary>Câu Đúng/Sai: AI hay trả "true"/"Đúng."/"đúng" — đưa về đúng NGUYÊN VĂN phương án "Đúng"/"Sai" (AnswerMatcher so khớp chính xác).</summary>
    private static string ChuanDapAnDungSai(QuestionType loai, string dapAn)
    {
        if (loai != QuestionType.TrueFalse) return dapAn;
        var k = AnswerMatcher.Normalize(dapAn);
        return k is "dung" or "true" or "d" ? "Đúng" : k is "sai" or "false" or "s" ? "Sai" : dapAn;
    }
}
