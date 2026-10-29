namespace Zenith.Application.Features.Documents;

/// <summary>
/// 🆕 (2026-09-03, đợt 5) Luật kiểm tra và chuẩn hoá ghi chú tài liệu.
///
/// Tách khỏi handler để test được: mọi ràng buộc ở đây đều là quy tắc nghiệp vụ thuần, và
/// chúng phải được áp dụng GIỐNG HỆT ở mọi đường vào (tạo mới, sửa, và cả nhập hàng loạt sau
/// này nếu có) — đúng bài học đã rút ra khi năm nơi chấm điểm bị lệch nhau và phải gom về
/// AnswerMatcher.
/// </summary>
public static class NoteRules
{
    /// <summary>Khớp giới hạn cột SelectedText trong cơ sở dữ liệu.</summary>
    public const int MaxSelectedLength = 1000;

    /// <summary>Khớp giới hạn cột Content.</summary>
    public const int MaxContentLength = 2000;

    /// <summary>
    /// Độ dài tối thiểu của phần bôi đen.
    ///
    /// Bôi đen 2-3 ký tự thường là thao tác lỡ tay khi cuộn trang chứ không phải chủ ý ghi chú,
    /// và một chuỗi quá ngắn cũng không định vị lại được trong đoạn (nó khớp ở hàng chục chỗ).
    /// </summary>
    public const int MinSelectedLength = 5;

    /// <summary>
    /// Các nhãn màu hợp lệ. Lưu KHÔNG DẤU vì giá trị này đi thẳng vào tên lớp CSS.
    /// Danh sách trắng là bắt buộc: nếu không, một giá trị tuỳ ý từ client sẽ được ghép vào
    /// thuộc tính class trong Razor và trở thành đường tiêm mã.
    /// </summary>
    public static readonly IReadOnlyList<string> ValidColorTags = new[] { "vang", "xanh", "do" };

    public const string DefaultColorTag = "vang";

    /// <summary>
    /// Nhãn tiếng Việt hiện trên giao diện, giữ cạnh danh sách trắng để không lệch nhau.
    ///
    /// 🔧 (2026-09-03) Chuẩn hoá TRƯỚC khi tra. Bản trước so khớp thô nên ColorLabel("Xanh")
    /// hoặc ColorLabel(" xanh ") rơi vào nhánh mặc định và trả "Cần nhớ" thay vì "Đã hiểu" —
    /// đúng kiểu lệch giữa nhãn và danh sách trắng mà chú thích trên nói là muốn tránh.
    /// </summary>
    public static string ColorLabel(string? tag) => NormalizeColorTag(tag) switch
    {
        "xanh" => "Đã hiểu",
        "do"   => "Chưa hiểu",
        _      => "Cần nhớ"
    };

    /// <summary>Đưa nhãn màu về một giá trị chắc chắn an toàn.</summary>
    public static string NormalizeColorTag(string? raw)
    {
        var t = (raw ?? string.Empty).Trim().ToLowerInvariant();
        return ValidColorTags.Contains(t) ? t : DefaultColorTag;
    }

    /// <summary>
    /// Chuẩn hoá phần bôi đen: gộp mọi khoảng trắng liên tiếp thành một dấu cách và cắt hai đầu.
    ///
    /// VÌ SAO GỘP KHOẢNG TRẮNG: người dùng bôi đen qua nhiều dòng thì trình duyệt trả về chuỗi
    /// có cả xuống dòng lẫn thụt lề của HTML. Giữ nguyên thì (a) hiển thị vỡ trong bảng ghi
    /// chú, và (b) việc tìm lại chuỗi đó trong đoạn để tô sáng sẽ THẤT BẠI, vì nội dung đoạn
    /// lưu trong cơ sở dữ liệu không có những khoảng trắng do trình bày sinh ra.
    /// </summary>
    public static string NormalizeSelectedText(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return string.Empty;

        var sb = new System.Text.StringBuilder(raw.Length);
        var truocLaTrang = false;
        foreach (var ch in raw)
        {
            if (char.IsWhiteSpace(ch))
            {
                if (!truocLaTrang) sb.Append(' ');
                truocLaTrang = true;
            }
            else
            {
                sb.Append(ch);
                truocLaTrang = false;
            }
        }

        var s = sb.ToString().Trim();
        return CatAnToan(s, MaxSelectedLength);
    }

    /// <summary>Cắt nội dung ghi chú về đúng giới hạn cột. Null/rỗng ⇒ null (chỉ tô sáng).</summary>
    public static string? NormalizeContent(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var s = raw.Trim();
        return CatAnToan(s, MaxContentLength);
    }

    /// <summary>
    /// Ghi chú có hợp lệ để lưu không, kèm lý do bằng tiếng Việt để hiện thẳng cho người dùng.
    /// Trả về null nghĩa là hợp lệ.
    /// </summary>
    public static string? Validate(string? selectedText, int chunkIndex)
    {
        // 🔧 (2026-09-03) Nhận string? cho khớp với hai hàm chuẩn hoá bên cạnh. Đây là luật
        // xác thực DỮ LIỆU TỪ CLIENT — nơi null là chuyện bình thường, không phải ngoại lệ.
        // Bản trước khai báo không nullable nên một request thiếu trường selectedText làm ném
        // NullReferenceException ngay tại đây, thành lỗi 500 thay vì một thông báo tử tế.
        selectedText ??= string.Empty;

        if (chunkIndex < 0) return "Vị trí đoạn không hợp lệ";
        if (selectedText.Length < MinSelectedLength)
            return $"Hãy bôi đen ít nhất {MinSelectedLength} ký tự để tạo ghi chú";
        return null;
    }

    /// <summary>
    /// 🔧 (2026-09-03) Cắt chuỗi mà KHÔNG phá vỡ ký tự Unicode.
    ///
    /// Phép cắt s[..n] của C# làm việc trên đơn vị UTF-16, không phải trên ký tự người đọc
    /// nhìn thấy. Hai ca hỏng thật:
    ///   • Văn bản dán từ macOS ở dạng NFD: "ế" là ba đơn vị (e + dấu mũ + dấu sắc). Cắt vào
    ///     giữa để lại dấu mồ côi bám sang ký tự trước, hiển thị sai hẳn.
    ///   • Emoji là một cặp thay thế (surrogate pair). Cắt vào giữa sinh ra một đơn vị lẻ
    ///     KHÔNG hợp lệ, có thể làm hỏng khâu tuần tự hoá JSON ở tầng trên.
    ///
    /// StringInfo duyệt theo CỤM CHỮ (text element) — đúng đơn vị mà con người coi là "một ký
    /// tự" — nên lùi về ranh giới cụm gần nhất trước giới hạn.
    /// </summary>
    private static string CatAnToan(string s, int gioiHan)
    {
        if (s.Length <= gioiHan) return s;

        var duyet = System.Globalization.StringInfo.GetTextElementEnumerator(s);
        var viTriAnToan = 0;

        while (duyet.MoveNext())
        {
            var ketThucCum = duyet.ElementIndex + ((string)duyet.Current).Length;
            if (ketThucCum > gioiHan) break;
            viTriAnToan = ketThucCum;
        }

        // 🔧 (2026-09-04) Lưới an toàn: cụm chữ ĐẦU TIÊN có thể đã dài hơn giới hạn (chuỗi
        // emoji nối bằng ZWJ, một cụm Devanagari dài), khi đó viTriAnToan giữ nguyên 0 và hàm
        // trả về chuỗi RỖNG — mất trắng nội dung, và Preview khi đó trả về đúng một dấu "…".
        // Thà cắt giữa cụm còn hơn mất hết.
        return viTriAnToan > 0 ? s[..viTriAnToan] : s[..gioiHan];
    }

    /// <summary>
    /// Cắt phần bôi đen thành đoạn xem trước ngắn cho danh sách ghi chú.
    /// Cắt ở RANH GIỚI TỪ chứ không giữa từ — cắt giữa từ trông như dữ liệu bị hỏng.
    /// </summary>
    public static string Preview(string selectedText, int maxLength = 120)
    {
        if (selectedText.Length <= maxLength) return selectedText;

        var cat = CatAnToan(selectedText, maxLength);
        var khoangTrangCuoi = cat.LastIndexOf(' ');
        if (khoangTrangCuoi > maxLength / 2) cat = cat[..khoangTrangCuoi];

        return cat.TrimEnd() + "…";
    }
}
