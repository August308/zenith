using System.Text.Json;
using Zenith.Domain.Entities;

namespace Zenith.Application.Features.Quizzes;

/// <summary>
/// 🆕 (2026-09-01, đợt 2) KIỂM ĐỊNH CHẤT LƯỢNG câu hỏi do AI sinh, TRƯỚC khi lưu vào DB.
///
/// ━━ VẤN ĐỀ ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Bản cũ lưu THẲNG bất cứ thứ gì mô hình trả về. Mô hình ngôn ngữ vốn không bảo đảm tính
/// nhất quán logic, nên những lỗi dưới đây xảy ra thật và đã lọt vào DB:
///
///   ① Đáp án đúng KHÔNG nằm trong danh sách lựa chọn. Câu hỏi trở thành không thể trả lời
///      đúng: người học chọn gì cũng sai, điểm bị trừ oan, và WeaknessEngine kết luận nhầm
///      là họ yếu chủ đề đó.
///   ② Hai phương án trùng nội dung ⇒ nếu một trong hai là đáp án đúng thì có hai đáp án đúng.
///   ③ Đáp án đúng dài hơn hẳn ba phương án còn lại — mẹo đoán mò kinh điển, làm bài kiểm tra
///      mất giá trị đo lường.
///   ④ Thiếu phương án (3 thay vì 4), hoặc nội dung câu hỏi rỗng.
///
/// ━━ VÌ SAO KHÔNG NHỜ AI KIỂM LẠI ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Cả bốn lỗi trên đều là lỗi CẤU TRÚC, kiểm được bằng luật thuần trong vài mi-li-giây. Gọi
/// mô hình lần nữa để tự chấm bài của chính nó vừa tốn tiền, vừa thêm 3–5 giây vào mốc
/// NF-P-03 (15 giây), lại vừa không đáng tin — mô hình vừa mắc lỗi thì không có lý do gì nó
/// phát hiện ra chính lỗi đó.
///
/// Toàn bộ là hàm thuần ⇒ test được trực tiếp bằng xUnit.
/// </summary>
public static class QuestionQualityValidator
{
    /// <summary>Số phương án tối thiểu cho câu trắc nghiệm.</summary>
    public const int MinOptionsMultipleChoice = 3;

    /// <summary>Số phương án cho câu Đúng/Sai.</summary>
    public const int OptionsTrueFalse = 2;

    /// <summary>
    /// Đáp án đúng dài gấp ngần này lần trung bình các phương án SAI thì coi là "lộ đáp án".
    /// 2.0 là ngưỡng rộng rãi có chủ ý: đáp án đúng dài hơn một chút là bình thường (nó thường
    /// đầy đủ hơn), chỉ khi dài GẤP ĐÔI mới thành dấu hiệu đoán được mà không cần hiểu bài.
    /// </summary>
    public const double MaxCorrectAnswerLengthRatio = 2.0;

    /// <summary>Vì sao một câu hỏi bị loại — ghi vào log để còn biết mô hình hay hỏng ở đâu.</summary>
    public enum RejectReason
    {
        Ok = 0,
        EmptyContent,
        TooFewOptions,
        DuplicateOptions,
        CorrectAnswerNotInOptions,
        CorrectAnswerTooLong,
        EmptyOption,

        // 🆕 (2026-09-02, đợt 4) Hai lỗi riêng của câu ĐIỀN KHUYẾT.
        MissingBlankMarker,
        AnswerRevealedInQuestion
    }

    public readonly record struct Verdict(bool IsValid, RejectReason Reason)
    {
        public static Verdict Pass() => new(true, RejectReason.Ok);
        public static Verdict Fail(RejectReason reason) => new(false, reason);
    }

    /// <summary>Mô tả tiếng Việt của lý do loại — dùng cho log và thông báo.</summary>
    public static string Describe(RejectReason reason) => reason switch
    {
        RejectReason.EmptyContent              => "nội dung câu hỏi rỗng",
        RejectReason.TooFewOptions             => "không đủ số phương án",
        RejectReason.DuplicateOptions          => "có hai phương án trùng nhau",
        RejectReason.CorrectAnswerNotInOptions => "đáp án đúng không nằm trong danh sách lựa chọn",
        RejectReason.CorrectAnswerTooLong      => "đáp án đúng dài bất thường so với các phương án sai",
        RejectReason.EmptyOption               => "có phương án rỗng",
        RejectReason.MissingBlankMarker        => "câu điền khuyết không có chỗ trống ___",
        RejectReason.AnswerRevealedInQuestion  => "đáp án lộ ngay trong đề bài",
        _                                      => "hợp lệ"
    };

    /// <summary>
    /// Kiểm một câu hỏi đã dựng thành thực thể.
    /// </summary>
    public static Verdict Validate(Question question)
    {
        if (question == null) return Verdict.Fail(RejectReason.EmptyContent);
        if (string.IsNullOrWhiteSpace(question.Content)) return Verdict.Fail(RejectReason.EmptyContent);

        // 🆕 (2026-09-02, đợt 4) Câu ĐIỀN KHUYẾT đi theo bộ luật RIÊNG.
        //
        // ⚠️ Không rẽ nhánh ở đây là hỏng toàn bộ tính năng một cách âm thầm: câu điền khuyết
        // cố tình có options = [] (không có gì để chọn cả), nên bộ luật trắc nghiệm bên dưới
        // sẽ loại SẠCH mọi câu vì "không đủ số phương án". Người dùng bấm tạo quiz điền khuyết
        // và nhận thông báo "AI sinh ra câu hỏi không hợp lệ" mãi mãi, trong khi mô hình
        // không hề sai gì.
        if (question.Type == Zenith.Domain.Enums.QuestionType.FillInBlank)
            return ValidateFillInBlank(question.Content, question.CorrectAnswer);

        List<string> options;
        try
        {
            options = JsonSerializer.Deserialize<List<string>>(question.OptionsJson ?? "[]")
                      ?? new List<string>();
        }
        catch (JsonException)
        {
            // OptionsJson hỏng ⇒ view sẽ ném lỗi ngay khi render câu hỏi này. Loại từ đây.
            return Verdict.Fail(RejectReason.TooFewOptions);
        }

        return Validate(question.Content, options, question.CorrectAnswer);
    }

    /// <summary>
    /// Bản nhận dữ liệu thô — dùng được ngay lúc vừa đọc JSON của mô hình, trước khi dựng
    /// thực thể. Tách ra để test không cần tạo đối tượng Question.
    /// </summary>
    public static Verdict Validate(string? content, IReadOnlyList<string?> options, string? correctAnswer)
    {
        if (string.IsNullOrWhiteSpace(content)) return Verdict.Fail(RejectReason.EmptyContent);

        var cleaned = options?.Select(o => (o ?? string.Empty).Trim()).ToList() ?? new List<string>();

        if (cleaned.Any(o => o.Length == 0)) return Verdict.Fail(RejectReason.EmptyOption);

        // Câu Đúng/Sai chỉ có 2 phương án — hợp lệ, không phải "thiếu".
        var minOptions = cleaned.Count == OptionsTrueFalse ? OptionsTrueFalse : MinOptionsMultipleChoice;
        if (cleaned.Count < minOptions) return Verdict.Fail(RejectReason.TooFewOptions);

        // ② So sánh KHÔNG phân biệt hoa/thường và bỏ tiền tố "A. ", "B. " — vì mô hình hay
        // sinh ra hai phương án chỉ khác nhau đúng cái nhãn chữ cái ở đầu.
        var bodies = cleaned.Select(StripLabel).ToList();
        if (bodies.Distinct(StringComparer.OrdinalIgnoreCase).Count() != bodies.Count)
            return Verdict.Fail(RejectReason.DuplicateOptions);

        if (string.IsNullOrWhiteSpace(correctAnswer))
            return Verdict.Fail(RejectReason.CorrectAnswerNotInOptions);

        // ① Đáp án đúng phải THỰC SỰ có trong danh sách. So sánh sau khi bỏ nhãn để không
        // đánh trượt oan chỉ vì mô hình ghi "A. TCP" ở phương án nhưng "TCP" ở đáp án.
        var correctBody = StripLabel(correctAnswer.Trim());
        var matchIndex = bodies.FindIndex(b => string.Equals(b, correctBody, StringComparison.OrdinalIgnoreCase));
        if (matchIndex < 0) return Verdict.Fail(RejectReason.CorrectAnswerNotInOptions);

        // ③ Đáp án đúng dài bất thường so với TRUNG BÌNH các phương án sai.
        // Bỏ qua với câu Đúng/Sai (hai phương án luôn lệch độ dài, không nói lên điều gì).
        if (cleaned.Count > OptionsTrueFalse)
        {
            var wrongLengths = bodies.Where((_, i) => i != matchIndex).Select(b => (double)b.Length).ToList();
            if (wrongLengths.Count > 0)
            {
                var avgWrong = wrongLengths.Average();
                // Chỉ xét khi các phương án sai đủ dài để tỉ lệ có ý nghĩa — với phương án
                // 3–4 ký tự ("TCP" so với "UDP") thì tỉ lệ độ dài chỉ là nhiễu.
                if (avgWrong >= 10 && correctBody.Length > avgWrong * MaxCorrectAnswerLengthRatio)
                    return Verdict.Fail(RejectReason.CorrectAnswerTooLong);
            }
        }

        return Verdict.Pass();
    }

    /// <summary>Dấu hiệu chỗ trống trong câu điền khuyết.</summary>
    public const string BlankMarker = "___";

    /// <summary>Độ dài tối đa của từ cần điền — nó là THUẬT NGỮ, không phải một câu.</summary>
    public const int MaxFillAnswerLength = 60;

    /// <summary>
    /// 🆕 (2026-09-02, đợt 4) Bộ luật cho câu ĐIỀN KHUYẾT. Ba lỗi thật mà mô hình hay mắc:
    ///
    ///   ① Quên chừa chỗ trống — câu trở thành một mệnh đề khẳng định, không có gì để điền.
    ///   ② ĐÁP ÁN LỘ NGAY TRONG ĐỀ. Ví dụ: "Giao thức TCP là giao thức ___ kết nối" với đáp án
    ///      "TCP". Người học chỉ cần chép lại từ trong đề, câu hỏi đo được đúng khả năng đọc.
    ///      Đây là lỗi nguy hiểm nhất vì nó KHÔNG lộ ra ở đâu cả: bài chấm vẫn đúng, điểm vẫn
    ///      cao, và cả người học lẫn WeaknessEngine đều tin rằng chủ đề đó đã nắm vững.
    ///   ③ Đáp án dài cả câu — không ai gõ đúng nguyên một câu, nên câu hỏi thành không thể
    ///      trả lời đúng dù có hiểu bài.
    /// </summary>
    public static Verdict ValidateFillInBlank(string? content, string? correctAnswer)
    {
        if (string.IsNullOrWhiteSpace(content)) return Verdict.Fail(RejectReason.EmptyContent);
        if (!content.Contains(BlankMarker, StringComparison.Ordinal))
            return Verdict.Fail(RejectReason.MissingBlankMarker);

        if (string.IsNullOrWhiteSpace(correctAnswer))
            return Verdict.Fail(RejectReason.CorrectAnswerNotInOptions);

        var alternatives = correctAnswer
            .Split(AnswerMatcher.AlternativeSeparator, StringSplitOptions.RemoveEmptyEntries)
            .Select(x => x.Trim())
            .Where(x => x.Length > 0)
            .ToList();

        if (alternatives.Count == 0) return Verdict.Fail(RejectReason.CorrectAnswerNotInOptions);
        if (alternatives.Any(x => x.Length > MaxFillAnswerLength))
            return Verdict.Fail(RejectReason.CorrectAnswerTooLong);

        // ② So sánh trên bản đã chuẩn hoá (bỏ dấu, chữ thường) — đề ghi "Giao Thức" mà đáp án
        // là "giao thuc" thì vẫn là lộ đáp án, dù hai chuỗi thô khác nhau.
        var deBai = AnswerMatcher.Normalize(content.Replace(BlankMarker, " "));
        foreach (var alt in alternatives)
        {
            var chuan = AnswerMatcher.Normalize(alt);
            if (chuan.Length >= 3 && deBai.Contains(chuan, StringComparison.Ordinal))
                return Verdict.Fail(RejectReason.AnswerRevealedInQuestion);
        }

        return Verdict.Pass();
    }

    /// <summary>
    /// Bỏ nhãn "A. " / "B) " / "1. " ở đầu phương án để so sánh phần nội dung thật.
    /// Chỉ cắt khi đúng dạng một ký tự nhãn + dấu phân cách + khoảng trắng — tránh cắt nhầm
    /// một câu bắt đầu bằng chữ cái rồi dấu chấm ("A. Turing là ai" thì "A." đúng là nhãn,
    /// nhưng ở đây phương án và đáp án đều bị cắt như nhau nên so sánh vẫn công bằng).
    /// </summary>
    public static string StripLabel(string? option)
    {
        var t = (option ?? string.Empty).Trim();
        if (t.Length >= 3 && char.IsLetterOrDigit(t[0]) && (t[1] == '.' || t[1] == ')') && char.IsWhiteSpace(t[2]))
            return t[3..].Trim();
        return t;
    }

    /// <summary>
    /// Lọc cả danh sách: giữ câu hợp lệ, trả kèm thống kê lý do loại để ghi log.
    /// </summary>
    public static (List<Question> Kept, Dictionary<RejectReason, int> Rejected) Filter(IEnumerable<Question> questions)
    {
        var kept = new List<Question>();
        var rejected = new Dictionary<RejectReason, int>();

        foreach (var q in questions)
        {
            var verdict = Validate(q);
            if (verdict.IsValid) kept.Add(q);
            else rejected[verdict.Reason] = rejected.TryGetValue(verdict.Reason, out var c) ? c + 1 : 1;
        }

        // Đánh số lại OrderIndex sau khi loại — nếu không, thứ tự câu hỏi sẽ có lỗ hổng
        // (0, 1, 3, 4...) và màn làm bài dùng OrderIndex để phân trang sẽ nhảy cóc.
        for (var i = 0; i < kept.Count; i++) kept[i].OrderIndex = i;

        return (kept, rejected);
    }
}
