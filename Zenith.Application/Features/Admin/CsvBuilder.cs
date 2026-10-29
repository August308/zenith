using System.Text;

namespace Zenith.Application.Features.Admin;

/// <summary>
/// 🆕 (2026-09-13, đợt 11) Dựng tệp CSV cho báo cáo lớp học của Admin.
///
/// ━━ VÌ SAO KHÔNG NỐI CHUỖI BẰNG DẤU PHẨY CHO NHANH ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Dữ liệu ở đây là TÊN NGƯỜI và TÊN CHỦ ĐỀ do AI sinh — chúng chứa dấu phẩy ("Nguyễn Văn A,
/// lớp 23DTH"), dấu nháy kép và cả xuống dòng. Nối thẳng thì Excel đọc lệch cột từ dòng đó trở
/// đi, và người xem báo cáo sẽ tin vào những con số đã trượt sang cột khác — sai nguy hiểm hơn
/// hẳn việc tệp mở không được.
///
/// ━━ VÌ SAO CÓ BOM UTF-8 ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Excel trên Windows mặc định đọc CSV theo bảng mã hệ thống, không phải UTF-8. Không có BOM
/// thì "Nguyễn" thành "Nguyá»…n" — báo cáo tiếng Việt nào cũng vỡ. Ba byte BOM là cách duy nhất
/// nói cho Excel biết đây là UTF-8 mà không bắt người dùng đi qua trình thuật sĩ nhập dữ liệu.
/// </summary>
public static class CsvBuilder
{
    /// <summary>
    /// Bọc một ô: chỉ thêm nháy kép khi cần, nháy kép bên trong được nhân đôi (chuẩn RFC 4180).
    ///
    /// Ô bắt đầu bằng dấu =, +, - hoặc a-còng được chèn thêm một dấu nháy đơn ở đầu. Đây là chống CHÈN CÔNG THỨC:
    /// Excel coi ô "=1+1" là công thức, và tên chủ đề ở đây do AI sinh ra từ tài liệu người dùng
    /// tải lên — tức là nội dung mình không kiểm soát được. Một tệp báo cáo mở lên rồi chạy công
    /// thức là lỗ hổng thật (CSV injection), không phải chuyện thẩm mỹ.
    /// </summary>
    public static string Cell(string? value)
    {
        var v = value ?? string.Empty;
        if (v.Length > 0 && (v[0] == '=' || v[0] == '+' || v[0] == '-' || v[0] == '@')) v = "'" + v;
        var canBoc = v.Contains(',') || v.Contains('"') || v.Contains('\n') || v.Contains('\r');
        return canBoc ? "\"" + v.Replace("\"", "\"\"") + "\"" : v;
    }

    public static string Line(IEnumerable<string?> cells) => string.Join(",", cells.Select(Cell));

    /// <summary>Ghép tiêu đề + các dòng thành nội dung CSV (kết thúc bằng \r\n theo RFC 4180).</summary>
    public static string Build(IEnumerable<string> header, IEnumerable<IEnumerable<string?>> rows)
    {
        var sb = new StringBuilder();
        sb.Append(Line(header)).Append("\r\n");
        foreach (var r in rows) sb.Append(Line(r)).Append("\r\n");
        return sb.ToString();
    }

    /// <summary>Byte của tệp CSV, có BOM UTF-8 ở đầu — xem chú thích của lớp.</summary>
    /// <remarks>
    /// 🔧 (2026-09-28, đợt 19) LỖI THẬT, không phải test sai: bản cũ viết
    /// <c>new UTF8Encoding(encoderShouldEmitUTF8Identifier: true).GetBytes(csv)</c> và tin rằng
    /// cờ đó thêm BOM. KHÔNG hề — cờ ấy chỉ đổi kết quả của <c>GetPreamble()</c>, tức chỉ có tác
    /// dụng khi đi qua StreamWriter/XmlWriter. <c>GetBytes</c> luôn trả đúng byte của chuỗi, không
    /// bao giờ chèn BOM. Triệu chứng nhìn thấy: mở tệp CSV xuất từ trang quản trị bằng Excel thì
    /// tiếng Việt thành "TÃªn" — đúng lớp lỗi mà chú thích của lớp nói đã tránh được.
    ///
    /// Vì sao ghép tay chứ không dùng StreamWriter: chỉ để lấy 3 byte thì mở thêm MemoryStream +
    /// StreamWriter là đổi 1 dòng thành 6 dòng và thêm một đường hỏng nữa (quên Flush thì mất nội
    /// dung). Ghép mảng là phép duy nhất ở đây nói đúng điều mình làm.
    /// </remarks>
    public static byte[] ToFileBytes(string csv)
    {
        var than = Encoding.UTF8.GetBytes(csv);
        var ket_qua = new byte[3 + than.Length];
        ket_qua[0] = 0xEF; ket_qua[1] = 0xBB; ket_qua[2] = 0xBF;
        Buffer.BlockCopy(than, 0, ket_qua, 3, than.Length);
        return ket_qua;
    }
}
