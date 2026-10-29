using System.Globalization;
using System.Text;

namespace Zenith.Application.Features.Tutor;

/// <summary>
/// 🆕 (2026-10-21, đợt 26) GIA SƯ AI THEO PHIÊN — phần QUYẾT ĐỊNH, thuần (không I/O, không gọi AI).
///
/// ━━ MỘT PHIÊN GỒM NHỮNG GÌ ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
///   ① CHẨN ĐOÁN  — chọn chủ đề yếu nhất từ điểm chủ đề THẬT (cùng số liệu trang Điểm yếu)  → Diagnose
///   ② GIẢNG       — AI giảng lại chủ đề CHỈ từ các đoạn tài liệu tìm được, có trích dẫn       → BuildLessonPrompt
///   ③ KIỂM TRA    — quiz ngắn nhắm đúng chủ đề (GenerateTargetedPracticeCommand, 5 câu)
///   ④ QUYẾT ĐỊNH  — dựa trên kết quả: sang chủ đề mới / củng cố bằng thẻ / giảng lại cách khác  → Decide
///   ⑤ CỦNG CỐ     — biến câu sai thành thẻ ghi nhớ (CreateFlashcardsFromMistakesCommand)
///
/// "Agentic" ở đây nghĩa là bước tiếp theo do kết quả của bước trước quyết định, chứ không phải một
/// kịch bản cố định. Nhưng QUYẾT ĐỊNH thì không giao cho mô hình: một luật viết tay, có test, cho ra
/// cùng một bước tiếp với cùng một kết quả — người học (và hội đồng) hiểu được vì sao gia sư làm vậy.
/// Mô hình chỉ làm đúng việc nó giỏi: diễn đạt lại nội dung tài liệu cho dễ hiểu.
///
/// Bài kiểm tra ở ③ là quiz THẬT, nộp qua SubmitQuizCommand như mọi quiz khác — nên kết quả tự chảy vào
/// trang Điểm yếu, báo cáo tuần và chuỗi ngày học, không cần đường ghi riêng nào.
/// </summary>
public static class TutorPolicy
{
    public const int MaxTeachAttempts = 3;       // giảng tối đa 3 lần (1 lần đầu + 2 lần đổi cách) rồi chuyển hướng
    public const double MasteredRatio = 0.8;     // ≥ 80% câu đúng ⇒ coi là đã nắm
    public const double PassRatio = 0.6;         // 60–79% ⇒ gần nắm, củng cố bằng thẻ là đủ
    public const double MasteredPercent = 80;    // chủ đề đã ≥ 80% thì không đưa vào danh sách cần học
    public const int MinAnswered = 3;            // dưới 3 câu đã làm thì con số % chưa nói lên gì
    public const int CheckQuestionCount = 5;
    public const int MaxPassages = 4;
    public const int MaxPassageChars = 1500;
    public const int MaxLessonContextChars = 6000;
    public const int MaxMistakes = 4;

    // ── ① CHẨN ĐOÁN ───────────────────────────────────────────────────────────────────────────

    /// <summary>Điểm một chủ đề: % đã trừ may rủi (AdjustedPercent) và số câu đã làm.</summary>
    public sealed record TopicStat(string Topic, double Percent, int Answered);

    /// <summary>Một chủ đề gia sư đề nghị học, kèm câu giải thích vì sao chọn nó.</summary>
    public sealed record Candidate(string Topic, double Percent, int Answered, string Reason);

    /// <summary>
    /// Xếp các chủ đề cần học: yếu nhất trước; bằng điểm thì chủ đề có NHIỀU câu đã làm hơn trước (con
    /// số chắc chắn hơn). Bỏ chủ đề đã vững, chủ đề quá ít dữ liệu, và nhãn chung chung không dạy được.
    /// </summary>
    public static IReadOnlyList<Candidate> Diagnose(IEnumerable<TopicStat>? stats, int max = 5)
    {
        if (stats == null) return Array.Empty<Candidate>();
        return stats
            .Where(s => !string.IsNullOrWhiteSpace(s.Topic) && !LaNhanChung(s.Topic))
            .Where(s => s.Answered >= MinAnswered && s.Percent < MasteredPercent)
            .GroupBy(s => s.Topic.Trim(), StringComparer.OrdinalIgnoreCase)
            .Select(g => g.OrderByDescending(s => s.Answered).First())
            .OrderBy(s => s.Percent).ThenByDescending(s => s.Answered).ThenBy(s => s.Topic, StringComparer.Ordinal)
            .Take(Math.Max(0, max))
            .Select(s => new Candidate(s.Topic.Trim(), Math.Round(s.Percent, 1), s.Answered, LyDo(s)))
            .ToList();
    }

    private static bool LaNhanChung(string topic)
        => topic.Trim() is var t && (t.Equals("General", StringComparison.OrdinalIgnoreCase) || t.Equals("Chung", StringComparison.OrdinalIgnoreCase));

    private static string LyDo(TopicStat s)
    {
        var p = So(s.Percent);
        return s.Percent < 50
            ? $"Mới đúng khoảng {p}% trên {s.Answered} câu — chỗ hổng lớn nhất hiện giờ."
            : s.Percent < 70
                ? $"Đúng {p}% trên {s.Answered} câu — đang lưng chừng, dễ quên."
                : $"Đúng {p}% trên {s.Answered} câu — sắp vững, ôn một lượt là chắc.";
    }

    // ── ② GIẢNG ───────────────────────────────────────────────────────────────────────────────

    public enum Style { Standard, Analogy, StepByStep }

    /// <summary>Lần giảng thứ mấy thì dùng cách nào. Mỗi lần thất bại là một CÁCH KHÁC, không phải nói lại to hơn.</summary>
    public static Style StyleFor(int attempt) => ClampAttempt(attempt) switch
    {
        1 => Style.Standard,
        2 => Style.Analogy,
        _ => Style.StepByStep
    };

    public static int ClampAttempt(int attempt) => Math.Clamp(attempt, 1, MaxTeachAttempts);

    public static string StyleLabel(Style s) => s switch
    {
        Style.Analogy => "So sánh đời thường",
        Style.StepByStep => "Từng bước nhỏ",
        _ => "Giảng trực tiếp"
    };

    /// <summary>Một câu đã làm sai ở lần kiểm tra trước — để lần giảng sau nhắm đúng chỗ hiểu sai.</summary>
    public sealed record Mistake(string Question, string? Chosen, string CorrectAnswer, string? Explanation);

    public const string SystemPrompt =
        "Bạn là gia sư kèm 1-1 cho sinh viên đại học Việt Nam. CHỈ giảng dựa trên các đoạn tài liệu được cung cấp; " +
        "điều gì tài liệu không nói thì nói rõ là tài liệu không đề cập, không tự bịa. Ghi số đoạn [1], [2]… ngay sau ý lấy từ đoạn đó. " +
        "Viết tiếng Việt, thân thiện, ngắn gọn, xưng \"mình\" gọi \"bạn\". Trả lời bằng Markdown, không bọc trong khối ```.";

    /// <summary>
    /// Lời nhắc cho một bài giảng. Các đoạn được đánh số [1]…[n] theo đúng thứ tự <paramref name="passages"/>
    /// — trình duyệt dùng chính thứ tự đó để biến "[2]" trong bài giảng thành nút mở đúng đoạn tài liệu.
    /// </summary>
    public static string BuildLessonPrompt(string topic, IReadOnlyList<string> passages, Style style, IReadOnlyList<Mistake>? mistakes)
    {
        var sb = new StringBuilder();
        sb.Append("Chủ đề cần dạy: \"").Append((topic ?? "").Trim()).AppendLine("\"");
        sb.Append("Cách giảng lần này: ").AppendLine(MoTaCach(style));

        var sai = (mistakes ?? Array.Empty<Mistake>()).Where(m => !string.IsNullOrWhiteSpace(m.Question)).Take(MaxMistakes).ToList();
        if (sai.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine("Ở lần kiểm tra vừa rồi bạn ấy làm sai các câu dưới đây. Hãy giải thích lại ĐÚNG chỗ hiểu sai đó (vì sao đáp án đã chọn không đúng):");
            foreach (var m in sai)
            {
                sb.Append("- Câu: ").AppendLine(Cat(m.Question, 240));
                if (!string.IsNullOrWhiteSpace(m.Chosen)) sb.Append("  Bạn ấy chọn: ").AppendLine(Cat(m.Chosen, 160));
                sb.Append("  Đáp án đúng: ").AppendLine(Cat(m.CorrectAnswer, 160));
            }
        }

        sb.AppendLine();
        sb.AppendLine("Cấu trúc bài giảng (tối đa khoảng 350 từ):");
        sb.AppendLine("### Ý cốt lõi — 2 đến 3 câu.");
        sb.AppendLine("### Ví dụ — một ví dụ cụ thể, ưu tiên ví dụ có trong tài liệu.");
        sb.AppendLine("### Hay nhầm ở đâu — 1 đến 3 gạch đầu dòng.");
        sb.AppendLine("### Tự kiểm tra nhanh — MỘT câu hỏi mở để bạn ấy tự trả lời trong đầu, KHÔNG kèm đáp án.");
        sb.AppendLine();
        sb.AppendLine("=== CÁC ĐOẠN TÀI LIỆU ===");
        var conLai = MaxLessonContextChars;
        for (var i = 0; i < passages.Count && i < MaxPassages; i++)
        {
            var doan = Cat(passages[i], Math.Min(MaxPassageChars, Math.Max(0, conLai)));
            if (doan.Length == 0) break;
            sb.Append('[').Append(i + 1).Append("] ").AppendLine(doan);
            sb.AppendLine();
            conLai -= doan.Length;
        }
        return sb.ToString();
    }

    private static string MoTaCach(Style style) => style switch
    {
        Style.Analogy =>
            "Lần giảng trước chưa hiệu quả. Lần này MỞ ĐẦU bằng một phép so sánh đời thường dễ hình dung, rồi mới nối về khái niệm trong tài liệu.",
        Style.StepByStep =>
            "Hai lần giảng trước chưa hiệu quả. Lần này chia khái niệm thành các BƯỚC NHỎ đánh số, mỗi bước một câu, kèm một ví dụ làm mẫu đi qua từng bước.",
        _ => "Giảng trực tiếp: đi từ định nghĩa tới ví dụ."
    };

    // ── ④ QUYẾT ĐỊNH ──────────────────────────────────────────────────────────────────────────

    public enum TutorDecision
    {
        /// <summary>Đã nắm — sang chủ đề tiếp theo.</summary>
        Advance,
        /// <summary>Gần nắm — tạo thẻ từ câu sai để ôn ngắt quãng, rồi sang chủ đề tiếp.</summary>
        Reinforce,
        /// <summary>Chưa nắm — giảng lại bằng cách KHÁC rồi kiểm tra lại.</summary>
        Reteach,
        /// <summary>Đã giảng đủ ba cách mà vẫn chưa nắm — chuyển sang ôn dài hạn, gợi ý đọc nguyên văn.</summary>
        Escalate
    }

    /// <param name="Decision">Bước tiếp theo.</param>
    /// <param name="NextAttempt">Lần giảng kế (chỉ có nghĩa khi Reteach).</param>
    /// <param name="NextStyle">Cách giảng kế (chỉ có nghĩa khi Reteach).</param>
    /// <param name="MakeFlashcards">Có biến câu sai thành thẻ không.</param>
    public sealed record TutorVerdict(TutorDecision Decision, int NextAttempt, Style NextStyle, bool MakeFlashcards, string Title, string Message);

    /// <summary>
    /// Quyết định bước tiếp từ kết quả kiểm tra. <paramref name="teachAttempts"/> là số lần ĐÃ giảng
    /// chủ đề này (1 = mới giảng một lần). Trình duyệt gửi số này lên nên phải kẹp lại.
    /// </summary>
    public static TutorVerdict Decide(int correct, int total, int teachAttempts)
    {
        var lan = ClampAttempt(teachAttempts);
        var tong = Math.Max(0, total);
        var dung = Math.Clamp(correct, 0, tong);
        var tiLe = tong == 0 ? 0 : (double)dung / tong;
        var conSai = dung < tong;
        var diem = $"{dung}/{tong} câu";

        if (tong > 0 && tiLe >= MasteredRatio)
            return new TutorVerdict(TutorDecision.Advance, lan, StyleFor(lan), conSai,
                "Đã nắm vững",
                conSai
                    ? $"Đúng {diem}. Câu còn sai được làm thành thẻ để ôn lại sau vài ngày — giờ sang chủ đề tiếp theo."
                    : $"Đúng {diem} — trọn vẹn! Sang chủ đề tiếp theo nhé.");

        if (tong > 0 && tiLe >= PassRatio)
            return new TutorVerdict(TutorDecision.Reinforce, lan, StyleFor(lan), true,
                "Gần nắm rồi",
                $"Đúng {diem}. Mình biến các câu sai thành thẻ ghi nhớ — ôn ngắt quãng vài lần là chắc. Sau đó sang chủ đề tiếp.");

        if (lan < MaxTeachAttempts)
        {
            var ke = lan + 1;
            return new TutorVerdict(TutorDecision.Reteach, ke, StyleFor(ke), false,
                "Giảng lại theo cách khác",
                $"Đúng {diem} — chưa ổn, và đó là lỗi của cách giảng chứ không phải của bạn. Lần này mình thử kiểu \"{StyleLabel(StyleFor(ke))}\", nhắm đúng các câu vừa sai.");
        }

        return new TutorVerdict(TutorDecision.Escalate, lan, StyleFor(lan), true,
            "Chuyển sang ôn dài hạn",
            $"Đúng {diem} sau {lan} cách giảng. Chủ đề này cần thời gian thấm: mình tạo thẻ từ các câu sai để ôn theo lịch, và bạn nên đọc lại nguyên văn các đoạn nguồn bên dưới. Ta sang chủ đề khác cho đầu óc nghỉ một chút.");
    }

    // ── tiện ích ──────────────────────────────────────────────────────────────────────────────

    private static string So(double v) => Math.Round(v, MidpointRounding.AwayFromZero).ToString("0", CultureInfo.InvariantCulture);

    private static string Cat(string? s, int max)
    {
        var gon = string.Join(' ', (s ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (max <= 0) return string.Empty;
        return gon.Length <= max ? gon : gon[..max].TrimEnd() + "…";
    }
}
