using System.Text.Json;
using System.Text.RegularExpressions;
using Zenith.Application.Features.Quizzes;

namespace Zenith.Application.Features.Analysis;

/// <summary>
/// 🆕 (2026-11-30, đợt 46) NHÃN HIỂU NHẦM CỦA TỪNG PHƯƠNG ÁN SAI — đọc, ghi và so khớp. Hàm thuần, có test.
///
/// ━━ VÌ SAO ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Yếu tố "Hiểu nhầm" trước đây gom các lần sai theo VĂN BẢN phương án đã chọn, trên mọi câu. Với câu Đúng/Sai, hai
/// phương án luôn là "Đúng"/"Sai" ⇒ sai ba câu Đúng/Sai là CHẮC CHẮN (nguyên lý chuồng bồ câu) có hai lần chọn trùng
/// ⇒ hệ thống kết luận "bạn đang hiểu theo hướng «Sai»", đưa luôn câu đó vào lời giảng và lời nhắc chấm của AI.
/// Phương án chung chung ("Tất cả các đáp án trên") cũng trùng văn bản giữa các câu mà không nói lên hiểu nhầm nào.
///
/// Cách chữa tận gốc là cách của đề chẩn đoán (Eedi): mỗi phương án nhiễu được VIẾT ĐỂ lộ ra một hiểu nhầm cụ thể, và
/// mang nhãn của hiểu nhầm đó. Hai câu khác nhau, cùng chọn phương án mang nhãn "nhầm khoá ngoại với khoá chính" ⇒ đó
/// mới là bằng chứng của một hiểu nhầm. Lớp này giữ nhãn đó ở dạng JSON {"văn bản phương án": "nhãn"} trên Question.
/// </summary>
public static class DistractorNotes
{
    /// <summary>Nhãn dài hơn thế này bị cắt — nó hiện trên màn hình và đi vào lời nhắc của AI.</summary>
    public const int MaxLabelLength = 80;

    // "A. TCP", "b) UDP", "C.TCP" ⇒ "TCP". Tiền tố chữ cái làm cùng một phương án ở hai câu khác nhau trông như hai thứ
    // khác nhau ("B. UDP" và "C. UDP"), và ngược lại làm hai phương án khác nhau trông giống nhau khi so khoá chữ cái.
    private static readonly Regex TienToChuCai = new(@"^\s*[A-Ha-h]\s*[\.\):]\s*", RegexOptions.Compiled);

    // Phương án chung chung: trùng văn bản giữa các câu mà không mang nội dung — không phải bằng chứng hiểu nhầm.
    private static readonly string[] CumChung =
    {
        "tat ca", "ca a va b", "ca b va c", "ca a va c", "ca hai", "ca ba", "deu dung", "deu sai",
        "a va b", "b va c", "a va c", "dap an khac", "khong co dap an", "khong dap an nao", "khong xac dinh duoc",
        "all of the above", "none of the above",
    };

    /// <summary>Bỏ tiền tố "A. " của phương án.</summary>
    public static string StripLetter(string? option)
        => string.IsNullOrWhiteSpace(option) ? string.Empty : TienToChuCai.Replace(option.Trim(), "").Trim();

    /// <summary>Khoá so khớp: bỏ tiền tố chữ cái, bỏ dấu, chữ thường, gộp khoảng trắng.</summary>
    public static string Key(string? text) => AnswerMatcher.Normalize(StripLetter(text));

    /// <summary>
    /// Phương án KHÔNG mang nội dung riêng của câu — Đúng/Sai, "Tất cả các đáp án trên", "Cả A và B"… Trùng văn bản giữa
    /// các câu của những phương án này không nói lên hiểu nhầm nào cả.
    /// </summary>
    public static bool IsGeneric(string? option)
    {
        var k = Key(option);
        if (k.Length == 0) return true;
        if (k is "dung" or "sai" or "true" or "false" or "co" or "khong") return true;
        return CumChung.Any(c => k == c || k.StartsWith(c + " ", StringComparison.Ordinal));
    }

    /// <summary>
    /// Đọc trường "misconceptions" AI trả về cho một câu: mảng THẲNG HÀNG với options (phương án đúng để chuỗi rỗng),
    /// hoặc đối tượng {"văn bản phương án": "nhãn"}. Trả JSON để lưu vào Question.DistractorNotesJson, hoặc null khi không
    /// có nhãn nào dùng được. Không bao giờ ném: thiếu nhãn không được làm hỏng cả bài quiz vừa sinh.
    /// </summary>
    public static string? FromAi(JsonElement item, IReadOnlyList<string> options, string? correctAnswer)
    {
        if (!item.TryGetProperty("misconceptions", out var m)) return null;
        var bang = new Dictionary<string, string>(StringComparer.Ordinal);
        try
        {
            if (m.ValueKind == JsonValueKind.Array)
            {
                var i = 0;
                foreach (var e in m.EnumerateArray())
                {
                    if (i < options.Count && e.ValueKind == JsonValueKind.String) Them(bang, options[i], e.GetString(), correctAnswer);
                    i++;
                }
            }
            else if (m.ValueKind == JsonValueKind.Object)
            {
                foreach (var p in m.EnumerateObject())
                {
                    if (p.Value.ValueKind != JsonValueKind.String) continue;
                    // Mô hình có thể ghi khoá bằng chữ cái ("B") hoặc bằng nguyên văn phương án — nhận cả hai.
                    var phuongAn = options.FirstOrDefault(o => string.Equals(o, p.Name, StringComparison.Ordinal))
                                   ?? options.FirstOrDefault(o => Key(o) == Key(p.Name))
                                   ?? (p.Name.Trim().Length == 1 && char.IsLetter(p.Name.Trim()[0])
                                       ? options.ElementAtOrDefault(char.ToUpperInvariant(p.Name.Trim()[0]) - 'A')
                                       : null);
                    if (phuongAn is not null) Them(bang, phuongAn, p.Value.GetString(), correctAnswer);
                }
            }
        }
        catch (InvalidOperationException) { return null; }
        return bang.Count == 0 ? null : JsonSerializer.Serialize(bang);
    }

    private static void Them(Dictionary<string, string> bang, string option, string? label, string? correct)
    {
        if (string.Equals(option?.Trim(), correct?.Trim(), StringComparison.Ordinal)) return;   // phương án đúng không có "hiểu nhầm"
        var nhan = CleanLabel(label);
        if (Key(nhan).Length < 3) return;   // "", "-", "x": mô hình điền cho có, không phải một hiểu nhầm
        bang[option!] = nhan;
    }

    /// <summary>Gọn nhãn: một dòng, không thừa khoảng trắng, không quá <see cref="MaxLabelLength"/> ký tự.</summary>
    public static string CleanLabel(string? label)
    {
        var s = string.Join(' ', (label ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).Trim().Trim('.', ';');
        return s.Length <= MaxLabelLength ? s : s[..MaxLabelLength].TrimEnd() + "…";
    }

    /// <summary>Đọc bảng nhãn đã lưu; hỏng hoặc trống thì trả bảng rỗng.</summary>
    public static IReadOnlyDictionary<string, string> Read(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return Rong;
        try { return JsonSerializer.Deserialize<Dictionary<string, string>>(json) ?? Rong; }
        catch (JsonException) { return Rong; }
    }

    private static readonly IReadOnlyDictionary<string, string> Rong = new Dictionary<string, string>();

    /// <summary>Nhãn hiểu nhầm của phương án người học đã chọn (null nếu không có nhãn).</summary>
    public static string? TagFor(string? json, string? chosen)
    {
        if (string.IsNullOrWhiteSpace(chosen)) return null;
        var bang = Read(json);
        if (bang.Count == 0) return null;
        if (bang.TryGetValue(chosen, out var nhan)) return nhan;
        var k = Key(chosen);
        return bang.FirstOrDefault(p => Key(p.Key) == k).Value;
    }

    /// <summary>Sao chép bảng nhãn cho một bản sao câu hỏi (đề thi thử, thử thách, làm lại) — giữ nguyên chuỗi.</summary>
    public static string? Copy(string? json) => string.IsNullOrWhiteSpace(json) ? null : json;
}
