using System.Text;
using System.Text.RegularExpressions;

namespace Zenith.Application.Features.Documents;

/// <summary>
/// 🆕 (2026-09-13, đợt 11) LÀM SẠCH văn bản rút từ PDF/DOCX trước khi chia đoạn.
///
/// ━━ VÌ SAO CẦN LỚP NÀY ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Slide bài giảng — thứ sinh viên tải lên nhiều nhất — lặp lại tiêu đề môn học và tên bài ở
/// MỌI trang. Một tệp 30 slide cho ra 30 lần "MAN104 – QUẢN LÝ DỰ ÁN CÔNG NGHỆ THÔNG TIN".
/// Hậu quả không chỉ xấu mắt:
///   • Đoạn văn bị header chiếm chỗ ⇒ mỗi đoạn còn ít nội dung thật ⇒ RAG trả lời kém đi.
///   • AI sinh quiz đọc phải chuỗi lặp và sinh ra chủ đề rỗng nghĩa như "Thông tin tài liệu",
///     rồi chính những chủ đề đó hiện lên biểu đồ điểm yếu — người học bị chấm trên thứ họ
///     chưa từng học.
///
/// Luật ở đây là hàm THUẦN, có test, tách khỏi PdfPig: phần khó kiểm chứng (toạ độ chữ trên
/// trang) nằm ở Infrastructure, phần dễ sai và đáng kiểm (bỏ dòng nào, giữ dòng nào) nằm ở đây.
/// </summary>
public static class TextCleanup
{
    /// <summary>Dòng dài hơn mức này KHÔNG bao giờ bị coi là header/footer, dù lặp bao nhiêu lần.</summary>
    public const int MaxHeaderLength = 120;

    /// <summary>Cần ít nhất bấy nhiêu trang thì mới dám kết luận "dòng này là header".</summary>
    public const int MinPagesToDetectHeader = 3;

    private static readonly Regex NhieuKhoangTrang = new(@"[ \t ]+", RegexOptions.Compiled);
    private static readonly Regex QuaNhieuDongTrong = new(@"\n{3,}", RegexOptions.Compiled);

    /// <summary>Gộp khoảng trắng thừa, bỏ khoảng trắng hai đầu. Không đụng tới dấu xuống dòng.</summary>
    public static string NormalizeLine(string? line)
        => NhieuKhoangTrang.Replace((line ?? string.Empty).Replace(' ', ' '), " ").Trim();

    /// <summary>
    /// Bỏ những dòng LẶP LẠI trên phần lớn số trang (header/footer/watermark).
    ///
    /// Ngưỡng: xuất hiện ở ít nhất <c>max(3, số trang / 2 làm tròn lên)</c> trang. Sàn 3 là cố ý
    /// — với tài liệu 3–4 trang, "một nửa" chỉ là 2 lần lặp, quá dễ trùng với một câu nội dung
    /// được nhắc lại; ở cỡ đó buộc dòng phải có mặt trên MỌI trang mới dám xoá. Tài liệu dưới 3
    /// trang thì không có đủ cơ sở nào để kết luận, nên giữ nguyên toàn bộ.
    ///
    /// Dòng dài (&gt; <see cref="MaxHeaderLength"/> ký tự) luôn được giữ: header thật thì ngắn,
    /// còn một đoạn văn dài lặp lại nhiều lần vẫn là nội dung — xoá đi là mất bài học.
    /// Số trang (dòng chỉ gồm chữ số) bị bỏ luôn, không cần đếm.
    /// </summary>
    public static List<List<string>> DropRepeatedLines(IReadOnlyList<IReadOnlyList<string>> pages)
    {
        var ketQua = pages.Select(p => p.Select(NormalizeLine).Where(l => l.Length > 0).ToList()).ToList();
        if (ketQua.Count < MinPagesToDetectHeader) return ketQua;

        var soTrangXuatHien = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var trang in ketQua)
            foreach (var dong in trang.Distinct(StringComparer.OrdinalIgnoreCase))
                soTrangXuatHien[dong] = soTrangXuatHien.GetValueOrDefault(dong) + 1;

        var nguong = Math.Max(MinPagesToDetectHeader, (ketQua.Count + 1) / 2);
        bool LaRac(string dong)
            => dong.All(char.IsDigit)
               || (dong.Length <= MaxHeaderLength && soTrangXuatHien.GetValueOrDefault(dong) >= nguong);

        return ketQua.Select(t => t.Where(d => !LaRac(d)).ToList()).ToList();
    }

    /// <summary>
    /// Ghép các trang thành một văn bản: dòng cách nhau bằng xuống dòng, TRANG cách nhau bằng
    /// một dòng trống. Dòng trống chính là tín hiệu mà SemanticChunker dùng để cắt đoạn — bản
    /// cũ nối mọi thứ bằng dấu cách nên nó không còn chỗ nào để cắt cho tự nhiên.
    /// </summary>
    public static string Compose(IReadOnlyList<IReadOnlyList<string>> pages)
    {
        var sb = new StringBuilder();
        foreach (var trang in pages)
        {
            if (trang.Count == 0) continue;
            if (sb.Length > 0) sb.Append("\n\n");
            sb.Append(string.Join("\n", trang));
        }
        return QuaNhieuDongTrong.Replace(sb.ToString(), "\n\n").Trim();
    }

    /// <summary>
    /// 🆕 (2026-10-25, đợt 29) Một đơn vị rút từ DOCX: một đoạn văn (có thể nhiều dòng do ngắt dòng mềm) hoặc
    /// một bảng (các hàng "| ô | ô |").
    /// </summary>
    public sealed record DocUnit(string Text, bool IsTable);

    /// <summary>Đoạn văn ngắn nằm GIỮA hai dòng sơ đồ (nhãn "HTTP /", "EF Core") vẫn thuộc sơ đồ nếu cách không quá ngần này dòng.</summary>
    public const int MaxDiagramGap = 2;

    /// <summary>
    /// 🆕 (2026-10-25, đợt 29) Ghép các đơn vị DOCX thành văn bản CÓ CẤU TRÚC cho SemanticChunker:
    ///   • mỗi đoạn văn, mỗi bảng là một khối (cách nhau dòng trống);
    ///   • các dòng SƠ ĐỒ VẼ BẰNG KÝ TỰ liền nhau (kể cả nhãn ngắn kẹp giữa) gộp thành MỘT khối, giữ khoảng trắng —
    ///     trong Word mỗi dòng sơ đồ là một đoạn văn riêng, để tách khối từng dòng thì sơ đồ vỡ thành 30 mẩu.
    /// VÌ SAO: bản đợt 11 coi mọi đoạn văn như nhau và gộp khoảng trắng mọi dòng; bảng thành các dòng ô rời,
    /// sơ đồ mất căn lề — đúng bức tường chữ August chụp ngày 25/10.
    /// </summary>
    public static string ComposeStructured(IReadOnlyList<DocUnit>? units)
    {
        if (units is null || units.Count == 0) return string.Empty;
        var khoi = new List<string>();
        var dongs = units.Where(u => !string.IsNullOrWhiteSpace(u.Text)).ToList();
        var laSoDo = dongs.Select(u => !u.IsTable && u.Text.Split('\n').Any(SemanticChunker.IsDiagramLine)).ToList();

        var i = 0;
        while (i < dongs.Count)
        {
            if (!laSoDo[i])
            {
                khoi.Add(dongs[i].Text.Trim());
                i++;
                continue;
            }
            // Mở rộng vùng sơ đồ: nhận tiếp dòng sơ đồ, hoặc tối đa MaxDiagramGap đoạn ngắn nếu sau đó LẠI là sơ đồ.
            var cuoi = i;
            var j = i + 1;
            while (j < dongs.Count)
            {
                if (laSoDo[j]) { cuoi = j; j++; continue; }
                var k = j;
                while (k < dongs.Count && !laSoDo[k] && !dongs[k].IsTable && k - j < MaxDiagramGap && dongs[k].Text.Length <= 80) k++;
                if (k < dongs.Count && laSoDo[k] && k - j <= MaxDiagramGap) { cuoi = k; j = k + 1; continue; }
                break;
            }
            khoi.Add(string.Join("\n", dongs.Skip(i).Take(cuoi - i + 1).Select(u => u.Text.TrimEnd())));
            i = cuoi + 1;
        }
        return QuaNhieuDongTrong.Replace(string.Join("\n\n", khoi), "\n\n").Trim('\n');
    }

    /// <summary>🆕 (đợt 29) Một dòng từ Word: dòng sơ đồ giữ nguyên khoảng trắng (tab → 4 dấu cách), dòng thường gộp khoảng trắng.</summary>
    public static string NormalizeDocLine(string? line)
    {
        var t = (line ?? string.Empty).Replace('\u00A0', ' ');
        return SemanticChunker.IsDiagramLine(t) ? t.Replace("\t", "    ").TrimEnd() : NormalizeLine(t.Replace('\t', ' '));
    }

    /// <summary>🆕 (đợt 29) Một hàng bảng theo quy ước "| ô | ô |". Dấu "|" trong ô đổi thành "/" để không vỡ cột.</summary>
    public static string TableRow(IEnumerable<string> cells)
        => "| " + string.Join(" | ", cells.Select(c => NormalizeLine((c ?? string.Empty).Replace('|', '/').Replace('\n', ' ')))) + " |";

    /// <summary>
    /// Tách một đoạn văn bản thành các khối để HIỂN THỊ (trình đọc tài liệu).
    /// Ranh giới là dòng trống; nếu không có dòng trống nào thì mỗi dòng là một khối.
    /// </summary>
    public static List<string> SplitParagraphs(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return new List<string>();
        var theoDongTrong = text.Replace("\r\n", "\n").Split("\n\n", StringSplitOptions.RemoveEmptyEntries)
            .Select(x => x.Trim()).Where(x => x.Length > 0).ToList();
        if (theoDongTrong.Count > 1) return theoDongTrong;

        return text.Replace("\r\n", "\n").Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(x => x.Trim()).Where(x => x.Length > 0).ToList();
    }
}
