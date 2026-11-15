using System.Text;
using Zenith.Application.Features.Chat;

namespace Zenith.Application.Features.Analysis;

/// <summary>
/// 🆕 (2026-09-18, đợt 15) GOM CÁC BIẾN THỂ TÊN CHỦ ĐỀ VỀ MỘT MỐI.
///
/// ━━ VÌ SAO PHẢI CÓ ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Question.Topic là chuỗi TỰ DO do mô hình đặt, mỗi lần sinh quiz là một lời gọi độc lập
/// không biết lần trước đã dùng nhãn gì. Kết quả: "Chuẩn hoá", "Chuẩn hoá dữ liệu",
/// "Chuẩn hóa" (khác điểm mã Unicode!) và "Normalization" trở thành BỐN chủ đề riêng biệt,
/// mỗi cái một mẫu số.
///
/// Hậu quả không chỉ là loãng dữ liệu — nó BỊA RA chỗ yếu. Một khái niệm người học đúng 70%,
/// vỡ thành ba mảnh bốn câu, thì xác suất có ít nhất một mảnh rơi xuống ≤25% là khoảng 30%.
/// Mà báo cáo luôn lấy chủ đề có điểm THẤP NHẤT làm "chủ đề yếu nhất" — nên vỡ vụn không làm
/// nhiễu đối xứng, nó kéo kết luận LỆCH HẲN về phía "bạn yếu".
///
/// ━━ CÁCH GOM ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Hai tầng, cố ý giữ đơn giản:
///   ① Khoá so khớp: chuẩn hoá Unicode FormC + thường hoá + gộp khoảng trắng. Riêng bước FormC
///      đã gộp được "hoá"/"hóa" vì đó là cùng một chữ viết bằng hai dãy điểm mã khác nhau.
///   ② Gộp mờ: hai nhãn coi là một khi tập token (đã bỏ từ dừng) BAO NHAU, hoặc trùng nhau
///      rất cao. Cùng họ với cách DocumentOutline khớp chủ đề với đề mục — dự án đã có sẵn bộ
///      so khớp mờ chạy tốt, chỉ là trang phân tích chưa dùng.
///
/// KHÔNG cố gộp qua ngôn ngữ ("Normalization" ⇄ "Chuẩn hoá"): so token không làm được, và đoán
/// bừa ở đây sẽ gộp nhầm hai khái niệm khác nhau — sai kiểu đó tệ hơn là không gộp. Chặn từ
/// gốc bằng cách đưa danh sách nhãn sẵn có vào lời nhắc lúc sinh quiz (xem GenerateQuizCommand).
///
/// Nhãn hiển thị: chọn biến thể XUẤT HIỆN NHIỀU NHẤT, hoà thì lấy chuỗi dài hơn (thường là
/// tên đầy đủ, dễ đọc hơn) rồi tới thứ tự chữ cái để kết quả tái lập được.
///
/// Hàm thuần ⇒ test trực tiếp.
/// </summary>
public static class TopicCanonicalizer
{
    // 🔧 (2026-11-11, đợt 39) Bỏ hằng MinOverlap = 0.5: SameTopic chỉ gộp khi hai nhãn bao nhau hoặc trùng
    // ≥ StrongOverlap, nên ngưỡng 0.5 không còn chỗ nào đọc. Ngưỡng 0.5 của mục lục vẫn ở
    // DocumentOutline.MinTopicOverlap — đó là chỗ đang dùng thật.

    /// <summary>Tỉ lệ trùng đòi hỏi khi hai nhãn KHÔNG bao nhau — xem chú thích trong SameTopic.</summary>
    public const double StrongOverlap = 0.75;

    /// <summary>Nhãn dùng khi chủ đề rỗng — giữ nguyên quy ước cũ của TargetedPractice.</summary>
    public const string Fallback = "Chung";

    /// <summary>Khoá so khớp thô: FormC + thường + gộp khoảng trắng.</summary>
    public static string Key(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return Fallback.ToLowerInvariant();
        var s = raw.Normalize(NormalizationForm.FormC).Trim().ToLowerInvariant();
        var phan = s.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        return string.Join(" ", phan);
    }

    /// <summary>Token có nghĩa của một nhãn (đã bỏ từ dừng và token quá ngắn).</summary>
    private static HashSet<string> Tokens(string raw)
        => new(VietnameseText.ExtractKeywords(raw, maxKeywords: 8), StringComparer.Ordinal);

    /// <summary>
    /// Hai nhãn có cùng nói về một chủ đề không?
    /// Dùng ĐỘ TRÙNG THEO TẬP NHỎ HƠN (containment) chứ không phải Jaccard: "Chuẩn hoá" nằm
    /// trọn trong "Chuẩn hoá dữ liệu" thì Jaccard chỉ 0.5, trong khi rõ ràng là một chủ đề.
    /// </summary>
    public static bool SameTopic(string a, string b)
    {
        if (Key(a) == Key(b)) return true;
        var ta = Tokens(a);
        var tb = Tokens(b);
        if (ta.Count == 0 || tb.Count == 0) return false;

        var chung = ta.Count(t => tb.Contains(t));
        if (chung == 0) return false;

        var nho = Math.Min(ta.Count, tb.Count);
        var tiLe = (double)chung / nho;

        // ⚠️ CHỈ tỉ lệ thôi là GỘP NHẦM. "Khoá chính" và "Khoá ngoại" đều hai token, chung đúng
        // một token "khoá" ⇒ tỉ lệ 0.5 ⇒ gộp — mà đó là HAI khái niệm khác hẳn nhau, gộp lại là
        // xoá mất đúng thông tin người học cần. Gộp nhầm tệ hơn không gộp: không gộp chỉ làm
        // loãng, gộp nhầm thì nói sai.
        //
        // Nên đòi thêm MỘT trong hai điều kiện chắc chắn hơn:
        //   • BAO NHAU: mọi token của nhãn ngắn đều có trong nhãn dài ("Chuẩn hoá" ⊂ "Chuẩn hoá
        //     dữ liệu") — nhãn ngắn là tên rút gọn của chính chủ đề đó.
        //   • Hoặc trùng RẤT CAO (≥ StrongOverlap) và chung từ hai token trở lên.
        //
        // Ngưỡng cao cho nhánh thứ hai là cố ý: "Truy vấn con" và "Truy vấn gộp" chung hai
        // token trên ba (0.67) nhưng là hai khái niệm khác nhau; "Chuẩn hoá dữ liệu" và
        // "Chuẩn hoá bảng dữ liệu" thì bao nhau nên đi vào nhánh thứ nhất và vẫn gộp đúng.
        var baoNhau = chung == nho;
        return baoNhau || (chung >= 2 && tiLe >= StrongOverlap);
    }

    /// <summary>
    /// Dựng bảng tra: nhãn thô (đúng nguyên văn trong cơ sở dữ liệu) → nhãn chuẩn hiển thị.
    ///
    /// Nhận TẤT CẢ nhãn thô đã gặp, kể cả trùng lặp — số lần xuất hiện chính là thứ quyết định
    /// biến thể nào được chọn làm nhãn hiển thị.
    /// </summary>
    public static Dictionary<string, string> BuildMap(IEnumerable<string?>? rawTopics)
    {
        var dem = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var t in rawTopics ?? Enumerable.Empty<string?>())
        {
            var nhan = string.IsNullOrWhiteSpace(t) ? Fallback : t!.Trim();
            dem[nhan] = dem.TryGetValue(nhan, out var c) ? c + 1 : 1;
        }

        // Xử lý theo thứ tự xác định: nhiều lần xuất hiện trước, rồi tên dài hơn, rồi chữ cái.
        // Thứ tự này quyết định nhãn nào trở thành "đại diện" của cụm, nên nó phải cố định —
        // duyệt theo thứ tự của Dictionary sẽ cho kết quả khác nhau giữa các lần chạy.
        var thuTu = dem.Keys
            .OrderByDescending(k => dem[k])
            .ThenByDescending(k => k.Length)
            .ThenBy(k => k, StringComparer.Ordinal)
            .ToList();

        var daiDien = new List<string>();
        var map = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (var nhan in thuTu)
        {
            var khop = daiDien.FirstOrDefault(d => SameTopic(d, nhan));
            map[nhan] = khop ?? nhan;
            if (khop == null) daiDien.Add(nhan);
        }

        return map;
    }

    /// <summary>Tra một nhãn thô về nhãn chuẩn; không có trong bảng thì tự chuẩn hoá tối thiểu.</summary>
    public static string Canonical(Dictionary<string, string>? map, string? raw)
    {
        var nhan = string.IsNullOrWhiteSpace(raw) ? Fallback : raw!.Trim();
        if (map != null && map.TryGetValue(nhan, out var chuan)) return chuan;
        return nhan;
    }
}
