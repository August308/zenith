using System.Text.Json;
using Zenith.Application.Features.Quizzes;
using Zenith.Domain.Entities;
using Zenith.Domain.Enums;

namespace Zenith.Application.Features.Exams;

/// <summary>
/// 🆕 (2026-10-08, đợt 24) LUẬT CỦA NGÂN HÀNG CÂU HỎI — thuần, không chạm CSDL.
///
/// Một câu hỏi đi vào ngân hàng theo hai đường (giảng viên gõ tay · sao từ quiz AI đã sinh) và cả hai
/// đều phải qua <see cref="Validate"/>. Lý do có một cổng duy nhất: mọi thứ phía sau — rút đề, hoán
/// vị, chấm, phân tích — đều GIẢ ĐỊNH ba điều mà cổng này bảo đảm:
///   ① câu trắc nghiệm có đúng MỘT phương án trùng khít với đáp án;
///   ② các phương án đôi một khác nhau (nếu không, hoán vị xong không biết ô nào là đáp án);
///   ③ câu có phương án kiểu "Cả A và B" bị khoá thứ tự phương án.
/// </summary>
public static class BankRules
{
    public const int MinLevel = 1;
    public const int MaxLevel = 4;

    public const int MaxTopicChars = 120;
    public const int MinContentChars = 10;
    public const int MaxContentChars = 2000;
    public const int MaxOptionChars = 500;
    public const int MinOptions = 2;
    public const int MaxOptions = 6;
    public const int MaxAnswerChars = 1000;
    public const int MaxExplanationChars = 2000;

    public const string DefaultTopic = "Chung";
    public const string TrueText = "Đúng";
    public const string FalseText = "Sai";

    /// <summary>
    /// Bốn mức theo thang đang dùng trong nhà trường Việt Nam (nhận biết → vận dụng cao). Thang này
    /// là trục "mức độ" của ma trận đề; nó KHÔNG phải độ khó đo được (đó là chỉ số p của ItemAnalysis).
    /// </summary>
    public static string LevelLabel(int level) => level switch
    {
        1 => "Nhận biết",
        2 => "Thông hiểu",
        3 => "Vận dụng",
        4 => "Vận dụng cao",
        _ => "Chưa phân loại"
    };

    /// <summary>Nhãn ngắn cho tiêu đề cột của bảng ma trận.</summary>
    public static string LevelShort(int level) => level switch
    {
        1 => "NB",
        2 => "TH",
        3 => "VD",
        4 => "VDC",
        _ => "?"
    };

    public static int ClampLevel(int level) => Math.Clamp(level, MinLevel, MaxLevel);

    public static string StatusLabel(string? status) => status switch
    {
        BankQuestionStatus.Approved => "Đã duyệt",
        BankQuestionStatus.Retired  => "Ngừng dùng",
        _                           => "Chờ duyệt"
    };

    public static string TypeLabel(QuestionType type) => type switch
    {
        QuestionType.TrueFalse   => "Đúng / Sai",
        QuestionType.FillInBlank => "Điền khuyết",
        _                        => "Trắc nghiệm"
    };

    /// <summary>Gọn khoảng trắng, cắt độ dài, rỗng thì về "Chung". Chủ đề là KHOÁ ghép câu hỏi với ô ma trận nên phải chuẩn một cách.</summary>
    public static string NormalizeTopic(string? topic)
    {
        var t = string.Join(" ", (topic ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (t.Length == 0) return DefaultTopic;
        return t.Length <= MaxTopicChars ? t : t[..MaxTopicChars].TrimEnd();
    }

    /// <summary>
    /// Khoá so khớp chủ đề: bỏ dấu, bỏ hoa thường. "Định tuyến", "định tuyến" và "Dinh tuyen" là MỘT
    /// ô của ma trận — nếu không, giảng viên gõ lệch một dấu là ô đó báo "0 câu" dù kho đầy.
    ///
    /// 🔧 (2026-10-08, đợt 24 — soát lỗi) Trước đây chỉ dùng AnswerMatcher.Normalize, mà hàm đó BỎ HẲN
    /// mọi ký hiệu ⇒ ba chủ đề "C", "C++", "C#" (và "Chương 1.1" với "Chương 11") rơi vào một ô. Nay
    /// khoá giữ lại ký hiệu (xem <see cref="DistinctKey"/>).
    /// </summary>
    public static string TopicKey(string? topic) => DistinctKey(NormalizeTopic(topic));

    private static readonly char[] _dauCauCuoi = { '.', ',', ';', ':', '!', '?', '…' };

    /// <summary>
    /// 🆕 (2026-10-08, đợt 24 — soát lỗi) KHOÁ PHÂN BIỆT: bỏ dấu tiếng Việt, bỏ hoa thường, gộp khoảng
    /// trắng như AnswerMatcher.Normalize, NHƯNG GIỮ NGUYÊN KÝ HIỆU TẠI CHỖ. Dùng cho mọi phép "hai
    /// chuỗi này có phải là một không" của ngân hàng: phương án trùng nhau, chủ đề, câu hỏi nhập trùng.
    ///
    /// Vì sao không dùng thẳng Normalize: nó sinh ra để CHẤM câu điền khuyết (rộng lượng với dấu câu),
    /// còn ở đây rộng lượng là sai — "C" / "C++" / "C#", "x &gt; 0" / "x &lt; 0", "i++" / "++i",
    /// "10.5" / "105", "-5" / "5" đều về một chuỗi, và một câu hỏi lập trình hợp lệ bị từ chối với lý
    /// do "các phương án phải khác nhau".
    ///
    /// Ký hiệu phải giữ ĐÚNG VỊ TRÍ, không gom về cuối: gom lại thì "i++" và "++i" vẫn trùng nhau.
    ///
    /// Dấu câu ở CUỐI chuỗi (chấm hết câu, dấu hỏi) vẫn bị bỏ: "TCP." và "TCP" là một, "X là gì?" và
    /// "X là gì" là một. Chỉ cắt ở cuối, không cắt ở đầu — ".NET" và "NET" là hai thứ khác nhau.
    /// Chuỗi CHỈ gồm dấu câu ("?", "...") thì giữ nguyên, nếu không hai phương án "?" và "!" trùng khoá.
    /// Khi so PHƯƠNG ÁN với nhau thì KHÔNG cắt (<paramref name="trimTrailingPunctuation"/> = false):
    /// "int" / "int?", "5" / "5!" là những cặp phương án hoàn toàn hợp lệ.
    ///
    /// Dấu tổ hợp chỉ bị bỏ khi nó đứng trên một CHỮ CÁI (dấu tiếng Việt). Đứng trên ký hiệu thì giữ:
    /// "≠" tách ra là "=" + gạch chéo tổ hợp, bỏ gạch đi thì "x ≠ 0" thành "x = 0".
    /// </summary>
    public static string DistinctKey(string? raw, bool trimTrailingPunctuation = true)
    {
        var nguyen = (raw ?? string.Empty).Trim();
        var s = trimTrailingPunctuation ? nguyen.TrimEnd(_dauCauCuoi).TrimEnd() : nguyen;
        if (s.Length == 0) s = nguyen;

        // "đ" không phải "d" + dấu nên phép tách FormD không đụng tới nó — thay tay (xem AnswerMatcher.Normalize).
        var tach = s.Replace('đ', 'd').Replace('Đ', 'D').Normalize(System.Text.NormalizationForm.FormD);
        var sb = new System.Text.StringBuilder(tach.Length);
        var truocLaChu = false;
        foreach (var ch in tach)
        {
            if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(ch) == System.Globalization.UnicodeCategory.NonSpacingMark)
            {
                if (!truocLaChu) sb.Append(ch);   // dấu trên KÝ HIỆU là một phần của ký hiệu
                continue;
            }
            truocLaChu = char.IsLetter(ch);
            if (char.IsWhiteSpace(ch)) sb.Append(' ');
            else sb.Append(char.ToLowerInvariant(ch));   // chữ, số VÀ ký hiệu đều giữ, đúng chỗ
        }
        return string.Join(" ", sb.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }

    /// <summary>Dữ liệu thô của một câu hỏi trước khi kiểm.</summary>
    public sealed record Draft(
        QuestionType Type, string? Content, IReadOnlyList<string>? Options, string? CorrectAnswer,
        string? Topic, int Level, string? Explanation, bool FixedOptionOrder);

    /// <summary>Câu hỏi đã qua kiểm — mọi trường đã chuẩn hoá, sẵn sàng ghi xuống.</summary>
    public sealed record Clean(
        QuestionType Type, string Content, List<string> Options, string CorrectAnswer,
        string Topic, int Level, string? Explanation, bool FixedOptionOrder);

    public sealed record Checked(Clean? Value, List<string> Errors)
    {
        public bool IsValid => Value != null && Errors.Count == 0;
    }

    public static Checked Validate(Draft d)
    {
        var loi = new List<string>();

        var noiDung = (d.Content ?? string.Empty).Trim();
        if (noiDung.Length < MinContentChars) loi.Add($"Nội dung câu hỏi cần ít nhất {MinContentChars} ký tự.");
        if (noiDung.Length > MaxContentChars) loi.Add($"Nội dung câu hỏi dài tối đa {MaxContentChars} ký tự.");

        var giaiThich = string.IsNullOrWhiteSpace(d.Explanation) ? null : d.Explanation.Trim();
        if (giaiThich != null && giaiThich.Length > MaxExplanationChars) giaiThich = giaiThich[..MaxExplanationChars];

        var phuongAn = new List<string>();
        var dapAn = (d.CorrectAnswer ?? string.Empty).Trim();
        var khoaThuTu = d.FixedOptionOrder;

        switch (d.Type)
        {
            case QuestionType.TrueFalse:
            {
                // Chấp nhận mọi cách ghi thường gặp (Đúng/đúng/true/T…) rồi quy về đúng hai chữ chuẩn,
                // để phép so Ordinal lúc chấm không trượt vì một chữ hoa.
                var chuan = TrueFalseOf(dapAn);
                if (chuan == null) loi.Add("Câu Đúng / Sai phải có đáp án là \"Đúng\" hoặc \"Sai\".");
                else dapAn = chuan;
                phuongAn.Add(TrueText);
                phuongAn.Add(FalseText);
                khoaThuTu = true;   // "Đúng" luôn đứng trước "Sai" — đảo lại chỉ làm rối người thi
                break;
            }

            case QuestionType.FillInBlank:
            {
                var cacDapAn = dapAn.Split(AnswerMatcher.AlternativeSeparator, StringSplitOptions.RemoveEmptyEntries)
                    .Select(x => x.Trim()).Where(x => x.Length > 0).ToList();
                if (cacDapAn.Count == 0 || cacDapAn.All(x => AnswerMatcher.Normalize(x).Length == 0))
                    loi.Add("Câu điền khuyết cần ít nhất một đáp án (nhiều đáp án chấp nhận được thì ngăn bằng dấu |).");
                dapAn = string.Join(AnswerMatcher.AlternativeSeparator.ToString(), cacDapAn);
                if (dapAn.Length > MaxAnswerChars) loi.Add($"Đáp án dài tối đa {MaxAnswerChars} ký tự.");
                khoaThuTu = false;
                break;
            }

            default:
            {
                phuongAn = (d.Options ?? Array.Empty<string>())
                    .Select(x => (x ?? string.Empty).Trim()).Where(x => x.Length > 0).ToList();

                if (phuongAn.Count < MinOptions) loi.Add($"Câu trắc nghiệm cần ít nhất {MinOptions} phương án.");
                if (phuongAn.Count > MaxOptions) loi.Add($"Câu trắc nghiệm có tối đa {MaxOptions} phương án.");
                if (phuongAn.Any(x => x.Length > MaxOptionChars)) loi.Add($"Mỗi phương án dài tối đa {MaxOptionChars} ký tự.");

                // ② Trùng nhau sau khi bỏ dấu/hoa thường cũng tính là trùng: "TCP" và "tcp" trên giấy
                // là hai ô giống hệt, người thi không thể biết ô nào được chấm đúng.
                var daThay = new HashSet<string>(StringComparer.Ordinal);
                if (phuongAn.Any(x => !daThay.Add(DistinctKey(x, false))))
                    loi.Add("Các phương án phải khác nhau.");

                // ① Tìm phương án trùng đáp án: ưu tiên khớp nguyên văn, rồi mới khớp sau chuẩn hoá —
                // và khi khớp kiểu thứ hai thì LẤY NGUYÊN VĂN CỦA PHƯƠNG ÁN làm đáp án, để lúc chấm
                // (so Ordinal) hai chuỗi chắc chắn bằng nhau.
                var viTri = phuongAn.FindIndex(x => string.Equals(x, dapAn, StringComparison.Ordinal));
                if (viTri < 0 && dapAn.Length > 0)
                {
                    var khoa = DistinctKey(dapAn, false);
                    viTri = phuongAn.FindIndex(x => DistinctKey(x, false) == khoa);
                }
                if (viTri < 0) loi.Add("Đáp án đúng phải trùng với một trong các phương án.");
                else dapAn = phuongAn[viTri];

                // ③
                if (NeedsFixedOrder(phuongAn)) khoaThuTu = true;
                break;
            }
        }

        if (loi.Count > 0) return new Checked(null, loi);

        return new Checked(new Clean(d.Type, noiDung, phuongAn, dapAn, NormalizeTopic(d.Topic), ClampLevel(d.Level), giaiThich, khoaThuTu), loi);
    }

    private static string? TrueFalseOf(string? raw)
    {
        var k = AnswerMatcher.Normalize(raw);
        if (k is "dung" or "true" or "t" or "d" or "yes") return TrueText;
        if (k is "sai" or "false" or "f" or "s" or "no") return FalseText;
        return null;
    }

    private static readonly string[] _dauHieuPhuThuocViTri =
    {
        "ca a", "ca b", "ca c", "a va b", "b va c", "a va c", "a hoac b", "ca hai", "ca ba",
        "tat ca cac", "tat ca deu", "tat ca dap an", "tat ca phuong an", "cac dap an tren", "cac phuong an tren", "cac cau tren",
        "khong co dap an", "khong dap an nao", "khong phuong an nao", "khong cau nao",
        "all of the above", "none of the above", "both a", "a and b"
    };

    /// <summary>
    /// ③ Có phương án nào NHẮC TỚI VỊ TRÍ của phương án khác không ("Cả A và B", "Tất cả các đáp án
    /// trên")? Có thì không được hoán vị phương án của câu đó.
    ///
    /// Dò theo cụm từ nên có thể báo thừa (một phương án bình thường chứa "cả hai") — báo thừa chỉ làm
    /// một câu không được đảo phương án, vô hại. Báo THIẾU mới nguy hiểm, nên danh sách cố ý rộng.
    /// </summary>
    public static bool NeedsFixedOrder(IEnumerable<string>? options)
    {
        foreach (var o in options ?? Enumerable.Empty<string>())
        {
            var k = " " + AnswerMatcher.Normalize(o) + " ";
            foreach (var dau in _dauHieuPhuThuocViTri)
            {
                // Cụm ngắn ("ca a") phải đứng trọn từ ở CẢ HAI đầu — nếu không "cả an toàn" cũng khớp.
                // Cụm dài (≥ 8 ký tự) chỉ cần đầu từ: "tat ca cac" khớp cả "tất cả các ý trên".
                var tronTu = k.Contains(" " + dau + " ", StringComparison.Ordinal);
                var dauTu = dau.Length >= 8 && k.Contains(" " + dau, StringComparison.Ordinal);
                if (tronTu || dauTu) return true;
            }
        }
        return false;
    }

    /// <summary>
    /// Sao một câu hỏi quiz thành bản nháp ngân hàng: bỏ nhãn "A. " khỏi phương án VÀ khỏi đáp án
    /// (quiz lưu cả hai kèm nhãn), và đổi thang độ khó 1–3 của quiz sang mức nhận thức 1–3 (mức 4
    /// "vận dụng cao" chỉ do người duyệt gán — mô hình không tự đánh giá được mức đó).
    /// </summary>
    public static Draft FromQuizQuestion(Question q)
    {
        var phuongAn = ParseOptions(q.OptionsJson).Select(QuestionQualityValidator.StripLabel).ToList();
        // 🔧 (đợt 24 — soát lỗi) Bỏ nhãn cả ở câu Đúng/Sai: dữ liệu quiz cũ có thể lưu "A. Đúng".
        var dapAn = q.Type == QuestionType.FillInBlank ? q.CorrectAnswer : QuestionQualityValidator.StripLabel(q.CorrectAnswer);
        return new Draft(q.Type, q.Content, phuongAn, dapAn, q.Topic, Math.Clamp(q.DifficultyLevel, 1, 3), q.Explanation, false);
    }

    /// <summary>Hai câu có cùng khoá này được coi là một câu (dùng để không nhập trùng).</summary>
    public static string DuplicateKey(QuestionType type, string? content) => (int)type + ":" + DistinctKey(content);

    public static string SerializeOptions(IEnumerable<string> options) => JsonSerializer.Serialize(options.ToList());

    /// <summary>Đọc OptionsJson; hỏng hoặc rỗng thì trả danh sách rỗng, không ném.</summary>
    public static List<string> ParseOptions(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return new List<string>();
        try
        {
            var ds = JsonSerializer.Deserialize<List<string?>>(json);
            return ds == null ? new List<string>() : ds.Select(x => x ?? string.Empty).ToList();
        }
        catch (JsonException) { return new List<string>(); }
    }

    /// <summary>Chỉ số của phương án đúng trong danh sách (so nguyên văn). -1 nếu không có — câu điền khuyết, hoặc dữ liệu hỏng.</summary>
    public static int CorrectIndex(IReadOnlyList<string> options, string? correctAnswer)
    {
        var dapAn = (correctAnswer ?? string.Empty).Trim();
        for (var i = 0; i < options.Count; i++)
            if (string.Equals(options[i].Trim(), dapAn, StringComparison.Ordinal)) return i;
        return -1;
    }
}
