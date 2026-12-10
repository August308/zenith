using System.Globalization;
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
///   ① Khoá so khớp: chuẩn hoá Unicode FormC + thường hoá + gộp khoảng trắng. (FormC gộp dấu dựng sẵn với
///      dấu tổ hợp; còn "hoá"/"hóa" là hai KIỂU ĐẶT DẤU — xem ④ bên dưới, đợt 51.)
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
/// ━━ 🔧 (2026-12-10, đợt 51) NHÃN KHÔNG DẤU + HAI KIỂU ĐẶT DẤU ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Ảnh trang Điểm yếu trên web thật (10/12): radar có CẢ "Truy van SQL" ≈ 100% LẪN "Truy vấn SQL" 0%, "Chi muc" lẫn
/// "Chỉ mục"… — "10 chủ đề" thật ra khoảng 6. Câu sinh trước đợt 47 mang nhãn không dấu (prompt cũ ghi ví dụ không dấu);
/// đợt 47 chỉ sửa prompt cho câu MỚI, dữ liệu cũ vẫn nằm đó. Bộ gom không nhận ra vì Key giữ dấu: "truy van" ≠ "truy vấn",
/// và hai token chung trên ba (0,67) không qua ngưỡng 0,75. Hậu quả đúng như đoạn "VÌ SAO" ở trên: "yếu nhất 0%" chỉ
/// tính 8 câu mới, bỏ quên các câu cũ người học đã làm đúng.
///   ③ Khi ĐÚNG MỘT trong hai nhãn không có dấu, so thêm một lần trên bản đã bỏ dấu của CẢ HAI (cùng luật ①②). Hai nhãn
///      đều có dấu thì KHÔNG bỏ dấu — "Bảng" và "Bằng", "Khoá" và "Khoa" là chữ khác nhau thật, và nhãn do AI đặt từ đợt
///      47 trở đi đều có dấu. Nhãn không dấu thì vốn đã mất thông tin ấy, so bản bỏ dấu là cách duy nhất ghép được.
///   ④ Key đưa hai kiểu đặt dấu thanh về một: "hóa"/"hoá", "khóa"/"khoá", "thủy"/"thuỷ" là CÙNG một chữ (kiểu cũ đặt dấu
///      trên o/u, kiểu mới trên a/e/y). FormC KHÔNG gộp được chúng như chú thích cũ tưởng — "ó"+"a" và "o"+"á" là hai
///      dãy điểm mã khác nhau ngay cả sau FormC — nên "Chuẩn hoá" và "Chuẩn hóa" từng là hai chủ đề.
/// Nhãn hiển thị của một cụm ưu tiên biến thể CÓ DẤU (nhiều nhất trong các biến thể có dấu): trang không còn in
/// "Truy van SQL" khi đã có "Truy vấn SQL", và ca chữa đã lưu với nhãn có dấu vẫn khớp đúng tên.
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

    /// <summary>Khoá so khớp thô: FormC + thường + một kiểu đặt dấu thanh (đợt 51) + gộp khoảng trắng.</summary>
    public static string Key(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return Fallback.ToLowerInvariant();
        var s = DauKieuMoi(raw.Normalize(NormalizationForm.FormC).Trim().ToLowerInvariant());
        var phan = s.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        return string.Join(" ", phan);
    }

    // 🆕 (đợt 51) Kiểu đặt dấu CŨ → kiểu MỚI cho ba vần oa · oe · uy (xem ④ đầu lớp). Chỉ đổi chỗ đặt dấu của cùng một
    // chữ, không đổi chữ: vần có phụ âm cuối ("hoàn", "khoảng") thì hai kiểu vốn đã viết giống nhau, nên không bị đụng.
    private static readonly (string Cu, string Moi)[] DatDau =
    {
        ("òa", "oà"), ("óa", "oá"), ("ỏa", "oả"), ("õa", "oã"), ("ọa", "oạ"),
        ("òe", "oè"), ("óe", "oé"), ("ỏe", "oẻ"), ("õe", "oẽ"), ("ọe", "oẹ"),
        ("ùy", "uỳ"), ("úy", "uý"), ("ủy", "uỷ"), ("ũy", "uỹ"), ("ụy", "uỵ"),
    };

    private static string DauKieuMoi(string s)
    {
        foreach (var (cu, moi) in DatDau)
            if (s.Contains(cu, StringComparison.Ordinal)) s = s.Replace(cu, moi, StringComparison.Ordinal);
        return s;
    }

    /// <summary>🆕 (đợt 51) Bỏ dấu tiếng Việt (cả "đ" → "d") — chỉ dùng để ghép nhãn KHÔNG DẤU với nhãn có dấu.</summary>
    public static string BoDau(string s)
    {
        var sb = new StringBuilder(s.Length);
        foreach (var c in s.Normalize(NormalizationForm.FormD))
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) sb.Append(c);
        return sb.ToString().Normalize(NormalizationForm.FormC).Replace('đ', 'd').Replace('Đ', 'D');
    }

    /// <summary>🆕 (đợt 51) Nhãn có ít nhất một chữ mang dấu tiếng Việt (kể cả "đ")?</summary>
    public static bool CoDau(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return false;
        var k = Key(s);
        return !string.Equals(k, BoDau(k), StringComparison.Ordinal);
    }

    /// <summary>Token có nghĩa của một nhãn (đã bỏ từ dừng và token quá ngắn). Tách trên Key ⇒ cùng kiểu đặt dấu.</summary>
    private static HashSet<string> Tokens(string raw)
        => new(VietnameseText.ExtractKeywords(Key(raw), maxKeywords: 8), StringComparer.Ordinal);

    /// <summary>
    /// Hai nhãn có cùng nói về một chủ đề không?
    /// Dùng ĐỘ TRÙNG THEO TẬP NHỎ HƠN (containment) chứ không phải Jaccard: "Chuẩn hoá" nằm
    /// trọn trong "Chuẩn hoá dữ liệu" thì Jaccard chỉ 0.5, trong khi rõ ràng là một chủ đề.
    /// 🔧 (đợt 51) Thêm tầng ③: đúng một nhãn không dấu ⇒ so thêm bản bỏ dấu của cả hai, cùng luật.
    /// </summary>
    public static bool SameTopic(string a, string b)
    {
        if (CungChuDe(a, b)) return true;
        // Cả hai cùng có dấu (chữ khác nhau thật) hoặc cùng không dấu (bản bỏ dấu y hệt bản gốc, vừa so xong) ⇒ dừng.
        if (CoDau(a) == CoDau(b)) return false;
        return CungChuDe(BoDau(Key(a)), BoDau(Key(b)));
    }

    /// <summary>Luật ①② nguyên bản (đợt 15–39), tách ra để tầng ③ chạy lại đúng luật đó trên bản bỏ dấu.</summary>
    private static bool CungChuDe(string a, string b)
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
        var cum = new Dictionary<string, List<string>>(StringComparer.Ordinal);

        foreach (var nhan in thuTu)
        {
            var khop = daiDien.FirstOrDefault(d => SameTopic(d, nhan));
            if (khop == null) { daiDien.Add(nhan); cum[nhan] = new List<string> { nhan }; }
            else cum[khop].Add(nhan);
        }

        // 🔧 (đợt 51) Nhãn hiển thị của cụm: đại diện không dấu mà cụm có biến thể có dấu ⇒ dùng biến thể có dấu đầu tiên
        // theo CÙNG thứ tự trên (nhiều nhất, dài hơn, chữ cái). Việc chia cụm ở vòng trên không đổi — chỉ đổi tên hiển thị.
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (dai, thanhVien) in cum)
        {
            var hien = CoDau(dai) ? dai : thanhVien.FirstOrDefault(CoDau) ?? dai;
            foreach (var t in thanhVien) map[t] = hien;
        }

        return map;
    }

    /// <summary>
    /// 🆕 (đợt 51) Điểm của <paramref name="topic"/> trong một ẢNH CHỤP CŨ (TopicScoresJson) — dùng chung cho kế hoạch ôn
    /// tập (mũi tên ↑↓) và báo cáo tuần. Chỉ nhận khi ĐÚNG MỘT khoá cũ cùng chủ đề: ảnh chụp trước đợt 51 có thể lưu
    /// "Truy van SQL" 100 và "Truy vấn SQL" 0 như hai chủ đề; so số đã gộp hôm nay với một mảnh trong đó sẽ in ra một
    /// mũi tên "↑ 30%" hoàn toàn bịa. Không có mốc so được thì không vẽ mũi tên — đúng hơn là vẽ sai.
    /// </summary>
    public static bool TryPreviousScore(IReadOnlyDictionary<string, double>? previous, string topic, out double score)
    {
        score = 0;
        if (previous is null || previous.Count == 0) return false;
        var khop = previous.Where(kv => SameTopic(kv.Key, topic)).Take(2).ToList();
        if (khop.Count != 1) return false;
        score = khop[0].Value;
        return true;
    }

    /// <summary>Tra một nhãn thô về nhãn chuẩn; không có trong bảng thì tự chuẩn hoá tối thiểu.</summary>
    public static string Canonical(Dictionary<string, string>? map, string? raw)
    {
        var nhan = string.IsNullOrWhiteSpace(raw) ? Fallback : raw!.Trim();
        if (map != null && map.TryGetValue(nhan, out var chuan)) return chuan;
        return nhan;
    }
}
