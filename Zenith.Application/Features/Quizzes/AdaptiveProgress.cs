using System.Text.Json;

namespace Zenith.Application.Features.Quizzes;

/// <summary>
/// 🆕 (2026-11-25, đợt 45) TIẾN TRÌNH BÀI THÍCH ỨNG LƯU Ở MÁY CHỦ — và luật "câu đã trả lời thì chốt".
///
/// ━━ LỖ HỔNG NÓ VÁ ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Trước đợt 45, danh sách "đã trả lời gì" nằm trong một ô ẩn ở trình duyệt và đi kèm MỖI lần bấm "Câu tiếp". Máy chủ
/// chấm lại toàn bộ rồi trả về câu kế tiếp CÙNG con số năng lực ước lượng. Hệ quả: ở câu k, gửi "Câu tiếp" với đáp án
/// A, ghi lại năng lực; sửa ô ẩn rồi gửi lại với B, C… — đáp án nào làm năng lực TĂNG là đáp án đúng. Tối đa ba lần thử
/// mỗi câu là nộp được 100 điểm, mà Admin lại đang giám sát điểm quiz khoá học. Ẩn con số năng lực không đủ: nhãn độ
/// khó của câu kế tiếp cũng lộ đúng/sai (đúng ⇒ câu khó hơn).
///
/// ━━ CÁCH VÁ ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Tiến trình nằm trên dòng QuizStart của lượt đang làm (QuizStart.AdaptiveAnswersJson + ServedQuestionId):
///   • máy chủ chỉ nhận đáp án cho ĐÚNG câu nó đang phục vụ (ServedQuestionId), và chỉ nhận MỘT lần;
///   • gửi lại đáp án khác cho câu đã chốt, hay đáp án cho câu chưa từng được phục vụ ⇒ bị bỏ qua;
///   • lúc nộp, điểm chấm theo bản máy chủ giữ, chỉ lấy thêm đáp án của câu cuối đang phục vụ (<see cref="ForSubmit"/>).
/// Con số năng lực vẫn hiện như cũ: nó chỉ phản ánh những câu ĐÃ CHỐT, nên không còn là "máy dò đáp án".
/// Hai request "Câu tiếp" chạy song song (cách dò còn lại) bị chặn ở tầng CSDL: ServedQuestionId là concurrency token,
/// request đến sau không ghi được và chỉ nhận lại câu đang phục vụ — xem TakeQuizService.NextAsync.
///
/// Lớp này THUẦN (không I/O, không đồng hồ) để test được từng luật mà không cần cơ sở dữ liệu.
/// </summary>
public static class AdaptiveProgress
{
    /// <summary>Một câu đã chốt. Lưu theo THỨ TỰ trả lời — ước lượng năng lực (IRT) cần đúng thứ tự đó.</summary>
    public sealed record Answer(Guid QuestionId, string Value);

    /// <summary>
    /// Cắt đáp án tự do ở cùng ngưỡng với SubmitQuizCommandHandler.LamSachDapAn (300 ký tự). Không cắt thì một chuỗi vài MB
    /// gửi qua "Câu tiếp" sẽ nằm trong cột nvarchar(max) của QuizStart và bị đọc lại ở MỌI bước sau đó.
    /// </summary>
    public const int MaxAnswerLength = 300;

    /// <summary>Đọc tiến trình đã lưu. JSON hỏng hay rỗng ⇒ danh sách rỗng (lượt làm bắt đầu lại từ câu đầu), không ném.</summary>
    public static List<Answer> Read(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return new List<Answer>();
        try
        {
            var tho = JsonSerializer.Deserialize<List<Answer>>(json);
            if (tho == null) return new List<Answer>();
            // Bỏ dòng trùng câu (chỉ giữ lần ĐẦU): dữ liệu do chính máy chủ ghi nên bình thường không có, nhưng một câu
            // xuất hiện hai lần sẽ bị tính hai lần vào năng lực — rẻ hơn nhiều nếu chặn ngay lúc đọc.
            var daCo = new HashSet<Guid>();
            return tho.Where(a => a != null && a.QuestionId != Guid.Empty && daCo.Add(a.QuestionId))
                      .Select(a => new Answer(a.QuestionId, Clip(a.Value)))
                      .ToList();
        }
        catch (JsonException) { return new List<Answer>(); }
    }

    public static string Write(IEnumerable<Answer> answers) => JsonSerializer.Serialize(answers.ToList());

    /// <summary>
    /// Nhận đáp án cho câu đang phục vụ. Trả false (và KHÔNG đổi gì) khi:
    ///   • không có câu nào đang phục vụ, hoặc câu gửi lên không phải câu đang phục vụ (bấm Lùi rồi trả lời lại câu cũ,
    ///     gửi lại một request cũ, hay sửa tay mã câu);
    ///   • câu đó đã có đáp án — một câu chỉ được trả lời một lần.
    /// </summary>
    public static bool TryAccept(List<Answer> state, Guid? servedQuestionId, Guid questionId, string? value)
    {
        if (servedQuestionId is not Guid dangPhucVu || dangPhucVu != questionId) return false;
        if (state.Any(a => a.QuestionId == dangPhucVu)) return false;
        state.Add(new Answer(dangPhucVu, Clip(value)));
        return true;
    }

    /// <summary>
    /// Đáp án dùng để CHẤM khi nộp bài thích ứng: mọi câu đã chốt + đáp án của câu đang phục vụ (câu cuối, nộp thẳng
    /// không qua "Câu tiếp"). Mọi khoá khác trình duyệt gửi lên đều bị bỏ — đó chính là chỗ từng cho sửa đáp án cũ.
    /// </summary>
    public static Dictionary<Guid, string> ForSubmit(
        IReadOnlyList<Answer> state, Guid? servedQuestionId, IReadOnlyDictionary<Guid, string>? sent)
    {
        var kq = new Dictionary<Guid, string>();
        foreach (var a in state) kq.TryAdd(a.QuestionId, a.Value);
        if (servedQuestionId is Guid dangPhucVu && !kq.ContainsKey(dangPhucVu)
            && sent != null && sent.TryGetValue(dangPhucVu, out var giaTri))
            kq[dangPhucVu] = Clip(giaTri);
        return kq;
    }

    private static string Clip(string? v)
    {
        var s = (v ?? string.Empty).Trim();
        return s.Length <= MaxAnswerLength ? s : s[..MaxAnswerLength];
    }
}
