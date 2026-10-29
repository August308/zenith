using System.Globalization;
using System.Text;
using Zenith.Domain.Enums;

namespace Zenith.Application.Features.Quizzes;

/// <summary>
/// 🆕 (2026-09-02, đợt 4) MỘT chỗ duy nhất trả lời câu hỏi: đáp án này có đúng không?
///
/// ━━ VÌ SAO PHẢI GOM VỀ MỘT CHỖ ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Trước đợt này, phép so sánh <c>selected?.Trim() == correct?.Trim()</c> được viết lại bằng
/// tay ở NĂM nơi: lúc chấm bài, lúc chọn câu tiếp theo của bài thích ứng, lúc dựng lại trang
/// Kết quả, lúc phân tích điểm yếu, và lúc lập kế hoạch ôn tập. Khi mọi câu hỏi đều là trắc
/// nghiệm thì năm bản giống hệt nhau nên không ai để ý.
///
/// Câu ĐIỀN KHUYẾT phá vỡ điều đó: người học gõ "Giao thức TCP" trong khi đáp án lưu là
/// "giao thức tcp" — đúng về mọi nghĩa nhưng so sánh chuỗi thô cho ra SAI. Sửa năm nơi bằng
/// tay thì gần như chắc chắn sót một nơi, và triệu chứng sẽ là: trang Kết quả báo đúng còn
/// biểu đồ điểm yếu lại tính là sai. Không có gì khó lần ra hơn thế.
///
/// ━━ MỨC ĐỘ KHOAN DUNG: CÓ CHỦ Ý, KHÔNG PHẢI TUỲ TIỆN ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Với câu điền khuyết, bốn thứ được bỏ qua vì chúng KHÔNG phản ánh việc người học có nhớ
/// kiến thức hay không:
///   ① Hoa/thường — gõ nhanh không ai bật Shift.
///   ② Khoảng trắng thừa và khoảng trắng lặp — lỗi gõ phím thuần tuý.
///   ③ Dấu câu ở hai đầu ("TCP." và "TCP") — thói quen chấm câu.
///   ④ Dấu tiếng Việt — người học gõ "giao thuc" trên bàn phím chưa bật bộ gõ.
///
/// ④ là điểm đáng bàn nhất. Bỏ dấu khiến "má", "mà", "ma" thành một — về lý thuyết có thể
/// chấm đúng cho một đáp án sai. Vẫn chọn bỏ qua, vì trong thực tế hai thuật ngữ chuyên ngành
/// chỉ khác nhau ở dấu gần như không tồn tại, còn chuyện gõ thiếu dấu thì xảy ra hằng ngày.
/// Bắt lỗi oan một người NHỚ BÀI là thiệt hại lớn hơn nhiều so với chấp nhận một trường hợp
/// trùng dấu cực hiếm.
///
/// ⚠️ KHÔNG áp dụng khoan dung này cho trắc nghiệm và Đúng/Sai: ở đó người học CHỌN từ danh
/// sách có sẵn nên chuỗi luôn khớp tuyệt đối, và nới lỏng chỉ tạo ra rủi ro hai lựa chọn khác
/// nhau bị coi là một.
/// </summary>
public static class AnswerMatcher
{
    /// <summary>
    /// Ký tự ngăn cách nhiều đáp án chấp nhận được của một câu điền khuyết.
    /// Ví dụ CorrectAnswer = "giao thức TCP|TCP" ⇒ gõ cách nào cũng đúng.
    /// </summary>
    public const char AlternativeSeparator = '|';

    /// <summary>
    /// Quy chuỗi loại câu hỏi từ giao diện về enum. Một chỗ duy nhất để tránh việc mỗi nơi tự
    /// so sánh chuỗi rồi bỏ sót một giá trị — đúng lỗi đã xảy ra trước đây: giao diện có nút
    /// "Đúng / Sai" nhưng phía sau ép cứng MultipleChoice, nên nút đó chỉ đổi hình chứ không
    /// đổi gì thật.
    /// </summary>
    public static QuestionType ParseType(string? raw) => (raw ?? string.Empty).Trim().ToLowerInvariant() switch
    {
        "true_false" => QuestionType.TrueFalse,
        "fill_blank" => QuestionType.FillInBlank,
        _            => QuestionType.MultipleChoice
    };

    /// <summary>Câu trả lời này có đúng không, theo luật của đúng loại câu hỏi đó.</summary>
    public static bool IsCorrect(QuestionType type, string? selected, string? correctAnswer)
    {
        if (correctAnswer == null) return false;

        if (type != QuestionType.FillInBlank)
            return string.Equals(selected?.Trim(), correctAnswer.Trim(), StringComparison.Ordinal);

        if (string.IsNullOrWhiteSpace(selected)) return false;

        var daGo = Normalize(selected);
        if (daGo.Length == 0) return false;

        // Nhiều đáp án chấp nhận được — chỉ cần khớp một.
        foreach (var alternative in correctAnswer.Split(AlternativeSeparator))
        {
            var chuan = Normalize(alternative);
            if (chuan.Length > 0 && string.Equals(daGo, chuan, StringComparison.Ordinal)) return true;
        }

        return false;
    }

    /// <summary>
    /// Đưa một chuỗi về dạng so sánh được: chữ thường, bỏ dấu tiếng Việt, gộp khoảng trắng,
    /// bỏ dấu câu ở hai đầu.
    ///
    /// Công khai (không private) để test khoá lại được từng bước chuẩn hoá riêng lẻ — khi một
    /// câu bị chấm sai, biết ngay lỗi nằm ở khâu chuẩn hoá hay khâu so sánh.
    /// </summary>
    public static string Normalize(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return string.Empty;

        // ── Bỏ dấu tiếng Việt ────────────────────────────────────────────────────────────
        // Tách chuỗi về dạng D (chữ cái và dấu tách rời) rồi loại mọi dấu tổ hợp. "ế" ở dạng
        // D là "e" + dấu mũ + dấu sắc, nên bỏ hết dấu tổ hợp là còn "e".
        //
        // ⚠️ Riêng "đ"/"Đ" phải thay bằng tay: nó KHÔNG phải "d" cộng dấu mà là một chữ cái
        // riêng trong Unicode, nên phép tách trên hoàn toàn không đụng tới nó. Bỏ sót chỗ này
        // là "đúng" và "dung" vẫn bị coi là khác nhau — đúng cái mà cả hàm này sinh ra để tránh.
        var thay = raw.Replace('đ', 'd').Replace('Đ', 'D');

        var decomposed = thay.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(decomposed.Length);

        foreach (var ch in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) == UnicodeCategory.NonSpacingMark) continue;

            if (char.IsLetterOrDigit(ch)) sb.Append(char.ToLowerInvariant(ch));
            else if (char.IsWhiteSpace(ch)) sb.Append(' ');
            // Mọi ký tự khác (dấu câu, ngoặc, gạch) bị bỏ hẳn — "TCP." và "(TCP)" đều về "tcp".
        }

        // Gộp khoảng trắng liên tiếp thành một và cắt hai đầu.
        return string.Join(" ", sb.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }

    /// <summary>
    /// Đáp án hiển thị cho người học ở trang Kết quả. Câu điền khuyết có thể lưu nhiều biến
    /// thể ngăn bằng "|" — hiện nguyên chuỗi đó ra thì trông như lỗi dữ liệu.
    /// </summary>
    public static string DisplayAnswer(QuestionType type, string? correctAnswer)
    {
        if (string.IsNullOrWhiteSpace(correctAnswer)) return string.Empty;
        if (type != QuestionType.FillInBlank) return correctAnswer;

        var parts = correctAnswer.Split(AlternativeSeparator, StringSplitOptions.RemoveEmptyEntries)
            .Select(x => x.Trim())
            .Where(x => x.Length > 0)
            .ToList();

        if (parts.Count == 0) return correctAnswer.Trim();
        if (parts.Count == 1) return parts[0];

        // Nêu đáp án chính rồi liệt kê các cách viết khác — người học biết mình gõ khác vẫn được.
        return $"{parts[0]} (hoặc: {string.Join(", ", parts.Skip(1))})";
    }
}
