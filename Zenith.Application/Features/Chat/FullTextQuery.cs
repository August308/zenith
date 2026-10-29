namespace Zenith.Application.Features.Chat;

/// <summary>
/// 🆕 (2026-09-04, đợt 6) DỰNG BIỂU THỨC TÌM KIẾM CHO CHỈ MỤC TOÀN VĂN CỦA SQL SERVER.
///
/// ━━ VẤN ĐỀ ĐANG GIẢI ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Nhánh từ khoá của tìm kiếm lai đang ĐỌC TOÀN BỘ đoạn văn của người dùng lên bộ nhớ rồi
/// mới chấm điểm BM25 (xem <see cref="Bm25Ranker"/>). Với vài trăm đoạn thì không sao. Nhưng
/// cách làm đó có một trần cứng và một khiếm khuyết đã được ghi nhận trong chính mã nguồn:
/// truy vấn phải <c>.Take(maxChunks)</c>, và phần bị cắt là cắt THEO TÀI LIỆU — tức là người
/// có nhiều tài liệu thì các tài liệu cũ KHÔNG BAO GIỜ tìm được bằng từ khoá, im lặng tuyệt
/// đối, không log, không ngoại lệ.
///
/// Chỉ mục toàn văn giải quyết đúng chỗ đó: để SQL Server LỌC trước bằng chỉ mục đảo, chỉ đọc
/// lên những đoạn thật sự chứa từ khoá. Phần bị cắt khi đó là "các đoạn ÍT LIÊN QUAN NHẤT"
/// chứ không còn là "các tài liệu kém may mắn".
///
/// ━━ VÌ SAO VẪN GIỮ BM25 TRONG BỘ NHỚ ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// SQL Server có điểm xếp hạng riêng (cột RANK của CONTAINSTABLE), nên về lý thuyết có thể bỏ
/// hẳn Bm25Ranker. KHÔNG làm vậy, vì ba lý do:
///   ① Điểm RANK của SQL Server là một số nguyên 0–1000 theo công thức KHÔNG công bố. Không
///      giải thích được cho người chấm, và không kiểm chứng được bằng test.
///   ② Toàn bộ HybridSearchTests đang khoá hành vi của BM25 lại. Đổi hàm xếp hạng là vứt bỏ
///      lớp bảo vệ đó và đổi im lặng chất lượng câu trả lời.
///   ③ RRF (hợp nhất hai nhánh) làm việc trên THỨ HẠNG, nên hai nhánh phải cùng một thang đo
///      hiểu được. Trộn thứ hạng BM25 với thứ hạng của một công thức không rõ là mất kiểm soát.
/// Nên phân vai rạch ròi: chỉ mục toàn văn LỌC (việc mà cơ sở dữ liệu làm tốt), BM25 XẾP HẠNG
/// (việc mà ta cần giải thích được).
///
/// ━━ ĐÁNH ĐỔI PHẢI NÓI THẲNG: IDF TÍNH TRÊN TẬP ỨNG VIÊN ━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Sau khi lọc, BM25 chỉ còn nhìn thấy các đoạn CÓ CHỨA ít nhất một từ khoá, nên IDF không
/// còn tính trên toàn kho. Hệ quả cụ thể, và nó KHÔNG nhỏ: một từ khoá xuất hiện ở mọi đoạn
/// ứng viên sẽ có IDF ≈ 0, trong khi tính trên toàn kho nó có thể là từ hiếm và đáng giá.
///
/// Vì sao vẫn chấp nhận: việc của BM25 ở bước này là XẾP THỨ TỰ GIỮA CÁC ỨNG VIÊN, và một từ
/// có mặt trong tất cả ứng viên thật sự không giúp phân biệt ứng viên nào hơn ứng viên nào —
/// đúng điều IDF ≈ 0 diễn đạt. Thứ tự tương đối của những từ CÓ phân biệt vẫn được giữ.
/// Đổi lại là bỏ được khiếm khuyết nặng hơn hẳn: trước đây các tài liệu cũ KHÔNG BAO GIỜ vào
/// được tập ứng viên, tức điểm của chúng không phải thấp mà là KHÔNG TỒN TẠI.
/// (Lucene giữ IDF toàn cục vì nó có sẵn thống kê tần suất tài liệu trong chính chỉ mục;
/// CONTAINSTABLE không trả về thống kê đó, và dựng một bảng tần suất riêng để bù thì vượt xa
/// phạm vi đồ án — ghi rõ ở đây để người bảo trì biết giới hạn nằm đâu.)
///
/// ━━ VÌ SAO PHẢI CÓ LỚP RIÊNG CHO VIỆC DỰNG CHUỖI ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Tham số của CONTAINS là một NGÔN NGỮ NHỎ, không phải một chuỗi thường: nó có toán tử
/// (AND/OR/NEAR), dấu nháy kép bao cụm, dấu * cho tiền tố. Ghép từ khoá của người dùng vào đó
/// mà không xử lý là một lỗ hổng thật — không phải SQL injection (chuỗi vẫn đi qua tham số),
/// nhưng một dấu nháy lạc làm CONTAINS ném lỗi cú pháp và toàn bộ lượt chat hỏng. Tách ra lớp
/// thuần để test được mọi ca xấu bằng xUnit.
/// </summary>
public static class FullTextQuery
{
    /// <summary>
    /// Số từ khoá tối đa đưa vào một biểu thức CONTAINS.
    ///
    /// Mỗi từ là một nhánh OR mà bộ tối ưu phải xử lý; quá nhiều nhánh thì chỉ mục mất tác
    /// dụng và truy vấn chậm hơn cả quét bảng. 12 khớp với trần mặc định của
    /// <see cref="VietnameseText.ExtractKeywords"/> nên thực tế hiếm khi cắt thêm.
    /// </summary>
    public const int MaxTerms = 12;

    /// <summary>
    /// Độ dài tối thiểu của một từ được đưa vào biểu thức.
    ///
    /// Từ một ký tự gần như luôn nằm trong danh sách từ dừng (stoplist) của SQL Server. Đưa
    /// vào không những vô ích mà còn nguy hiểm: nếu MỌI từ đều bị stoplist loại thì CONTAINS
    /// ném lỗi "Câu truy vấn toàn văn chỉ chứa từ bị bỏ qua" thay vì trả về 0 dòng.
    /// </summary>
    public const int MinTermLength = 2;

    /// <summary>
    /// Dựng biểu thức cho CONTAINS/CONTAINSTABLE từ danh sách từ khoá.
    /// Trả về null khi không còn từ nào dùng được — nơi gọi PHẢI hiểu null là "không chạy được
    /// nhánh toàn văn", không phải "tìm tất cả".
    /// </summary>
    public static string? Build(IReadOnlyList<string>? keywords)
    {
        if (keywords is null || keywords.Count == 0) return null;

        var terms = new List<string>(Math.Min(keywords.Count, MaxTerms));
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var raw in keywords)
        {
            // 🔧 (2026-09-04) TÁCH THEO KHOẢNG TRẮNG trước khi làm sạch.
            //
            // Hai nơi gọi hiện tại đều đưa vào các TỪ đã tách sẵn, nên hôm nay không có gì
            // hỏng. Nhưng hàm này công khai và hợp đồng của nó nói là "danh sách từ khoá";
            // người gọi tiếp theo rất dễ đưa vào một cụm như "giao thức TCP". Nếu để Sanitize
            // xoá luôn dấu cách thì cụm đó thành "giaothứcTCP" — một chuỗi KHÔNG có trong chỉ
            // mục, nên nhánh toàn văn trả về rỗng trong khi BM25 vẫn khớp. Đúng kiểu mất kết
            // quả im lặng mà cả tính năng này sinh ra để loại bỏ.
            foreach (var mau in (raw ?? string.Empty).Split(
                         (char[]?)null, StringSplitOptions.RemoveEmptyEntries))
            {
                var term = Sanitize(mau);
                if (term is null) continue;
                if (!seen.Add(term)) continue;

                terms.Add("\"" + term + "\"");
                if (terms.Count >= MaxTerms) break;
            }

            if (terms.Count >= MaxTerms) break;
        }

        if (terms.Count == 0) return null;

        // OR chứ không phải AND: người học hỏi bằng câu đầy đủ, đòi mọi từ cùng xuất hiện
        // trong MỘT đoạn thì gần như luôn ra rỗng. Việc lọc tinh là của BM25 ở bước sau — ở
        // đây chỉ cần thu hẹp từ "cả kho" xuống "các đoạn có liên quan tí nào đó".
        return string.Join(" OR ", terms);
    }

    /// <summary>
    /// Đưa một từ khoá về dạng an toàn để đặt trong dấu nháy kép của CONTAINS,
    /// hoặc null nếu nó không dùng được.
    /// </summary>
    public static string? Sanitize(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;

        var buffer = new System.Text.StringBuilder(raw.Length);
        foreach (var ch in raw.Trim())
        {
            // Chỉ giữ chữ, số, dấu tổ hợp (dấu thanh tiếng Việt ở dạng NFD) và gạch dưới.
            // Khoảng trắng KHÔNG bao giờ tới được đây: Build đã tách cụm thành từ trước rồi.
            // Nếu ai gọi thẳng Sanitize với một cụm thì kết quả là các từ dính liền — đó là
            // lý do Build mới là cửa vào đúng, còn Sanitize chỉ là hàm phụ để test riêng.
            //
            // Vì sao dùng DANH SÁCH TRẮNG chứ không phải loại bỏ vài ký tự nguy hiểm: ngôn ngữ
            // của CONTAINS có nhiều ký tự mang nghĩa (" * ~ ( ) & | AND OR NEAR), và một danh
            // sách đen thì mãi mãi thiếu. Danh sách trắng thì mọi thứ ngoài dự kiến đều tự
            // động rơi vào diện an toàn. Đây cũng đúng tinh thần của NoteRules.ValidColorTags.
            if (char.IsLetterOrDigit(ch)
                || System.Globalization.CharUnicodeInfo.GetUnicodeCategory(ch)
                   == System.Globalization.UnicodeCategory.NonSpacingMark
                || ch == '_')
            {
                buffer.Append(ch);
            }
        }

        var term = buffer.ToString();

        // Chữ số một ký tự vẫn giữ (mã kỹ thuật "5" trong "tầng 5"), giống luật của
        // ExtractKeywords — hai nơi cùng nói về "từ khoá" mà lệch nhau thì nhánh toàn văn và
        // nhánh BM25 sẽ tìm trên hai tập từ khác nhau, và không ai nhận ra.
        if (term.Length < MinTermLength && !(term.Length == 1 && char.IsDigit(term[0])))
            return null;

        return term;
    }
}
