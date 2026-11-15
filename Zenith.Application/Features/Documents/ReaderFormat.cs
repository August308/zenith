namespace Zenith.Application.Features.Documents;

/// <summary>
/// 🆕 (2026-10-25, đợt 29) DỰNG NỘI DUNG MỘT ĐOẠN THÀNH KHỐI HIỂN THỊ: đoạn văn, danh sách, bảng, sơ đồ chữ —
/// và MỤC LỤC cho trình đọc.
///
/// ━━ VÌ SAO ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Trình đọc trước đây đổ mọi khối vào &lt;p&gt;. Từ đợt 29 trình rút chữ và SemanticChunker GIỮ được cấu trúc
/// (bảng "| ô | ô |", sơ đồ vẽ bằng ┌─┐│ còn nguyên căn lề, mục danh sách xuống dòng), nên phần hiển thị phải
/// biết dựng lại đúng loại: bảng thành &lt;table&gt;, sơ đồ thành &lt;pre&gt; phông đều nét, danh sách thành
/// &lt;ul&gt;. Lớp thuần để test được — luật nhận diện nằm chung một chỗ với SemanticChunker (IsTableLine,
/// IsDiagramLine), không chép lại trong .cshtml.
/// </summary>
public static class ReaderFormat
{
    public enum Kind { Paragraph, List, Table, Pre }

    /// <summary>Một khối hiển thị. <see cref="Lines"/>: các dòng (đoạn văn / mục danh sách / dòng sơ đồ).
    /// <see cref="Rows"/>: các hàng bảng, hàng đầu là tiêu đề.</summary>
    public sealed record Block(Kind Kind, IReadOnlyList<string> Lines, IReadOnlyList<IReadOnlyList<string>> Rows);

    public static List<Block> Blocks(string? chunkContent)
    {
        var ketQua = new List<Block>();
        foreach (var doan in TextCleanup.SplitParagraphs(chunkContent))
        {
            // SplitParagraphs đã Trim cả khối — với sơ đồ chỉ mất thụt lề của DÒNG ĐẦU, các dòng sau còn nguyên.
            var dong = doan.Split('\n').Select(l => l.TrimEnd()).Where(l => l.Trim().Length > 0).ToList();
            if (dong.Count == 0) continue;

            if (dong.All(SemanticChunker.IsTableLine))
            {
                var hang = dong.Select(TachO).ToList();
                // Hàng thiếu ô (ô gộp trong Word) được bù ô trống để bảng không lệch cột.
                var soCot = hang.Max(h => h.Count);
                ketQua.Add(new Block(Kind.Table, dong, hang.Select(h => (IReadOnlyList<string>)h.Concat(Enumerable.Repeat("", soCot - h.Count)).ToList()).ToList()));
            }
            else if (dong.Any(SemanticChunker.IsDiagramLine))
                ketQua.Add(new Block(Kind.Pre, dong, Array.Empty<IReadOnlyList<string>>()));
            else if (dong.Count > 1 && dong.Skip(1).All(SemanticChunker.IsListItemLine))
            {
                // Dòng đầu không phải mục danh sách (thường là câu dẫn "Gồm các bước:") ⇒ tách thành đoạn văn riêng.
                if (!SemanticChunker.IsListItemLine(dong[0]))
                {
                    ketQua.Add(new Block(Kind.Paragraph, new[] { dong[0] }, Array.Empty<IReadOnlyList<string>>()));
                    dong = dong.Skip(1).ToList();
                }
                ketQua.Add(new Block(Kind.List, dong.Select(BoDauDanhSach).ToList(), Array.Empty<IReadOnlyList<string>>()));
            }
            else
                ketQua.Add(new Block(Kind.Paragraph, dong, Array.Empty<IReadOnlyList<string>>()));
        }
        return ketQua;
    }

    private static List<string> TachO(string hang)
    {
        var t = hang.Trim();
        return t[1..^1].Split('|').Select(o => o.Trim()).ToList();
    }

    private static string BoDauDanhSach(string dong)
    {
        var t = dong.TrimStart();
        if (t.Length > 1 && "•●▪◦‣-–*+".Contains(t[0])) return t[1..].TrimStart();
        return t;   // "1) …", "a) …" giữ nguyên số thứ tự — nó mang nghĩa (bước 1, bước 2).
    }

    // ── Mục lục ─────────────────────────────────────────────────────────────────────────────────────

    /// <summary>Một mục của mục lục: tiêu đề, độ sâu (0 = mục lớn), đoạn đầu tiên mang tiêu đề đó, và trang chứa đoạn đó.</summary>
    public sealed record TocItem(string Title, int Depth, int ChunkIndex, int Page);

    /// <summary>Tối đa ngần này mục — tài liệu 300 tiêu đề con mà in hết thì mục lục dài hơn cả trang đọc.</summary>
    public const int MaxTocItems = 60;

    /// <summary>
    /// Mục lục từ nhãn "[tiêu đề]" mà SemanticChunker gắn đầu mỗi đoạn: mỗi tiêu đề lấy ĐOẠN ĐẦU TIÊN mang nó.
    /// Dùng lại DocumentOutline.HeadingOf/SplitNumber/DepthOf — cùng một cách đọc nhãn với trang Lộ trình học.
    /// 🔧 (2026-11-11, đợt 40) Lọc nhãn không phải tiêu đề thật TRƯỚC khi cắt ở <see cref="MaxTocItems"/> — xem
    /// <see cref="IsTocWorthy"/> và <see cref="MinTableRun"/>.
    /// </summary>
    public static List<TocItem> BuildToc(IReadOnlyList<(int ChunkIndex, string Content)>? chunks, int chunksPerPage)
    {
        var ketQua = new List<TocItem>();
        if (chunks is null || chunks.Count == 0 || chunksPerPage <= 0) return ketQua;
        var ungVien = new List<(TocItem Muc, bool LaHangBang)>();
        string? truoc = null;
        var thuTu = 0;
        foreach (var (idx, content) in chunks.OrderBy(c => c.ChunkIndex))
        {
            var vt = thuTu++;
            var nhan = DocumentOutline.HeadingOf(content);
            if (string.IsNullOrWhiteSpace(nhan) || string.Equals(nhan, truoc, StringComparison.Ordinal)) continue;
            truoc = nhan;
            if (!IsTocWorthy(nhan)) continue;
            var (so, _) = DocumentOutline.SplitNumber(nhan);
            var sau = string.IsNullOrEmpty(so) ? 0 : Math.Min(2, DocumentOutline.DepthOf(so));
            ungVien.Add((new TocItem(nhan, sau, idx, vt / chunksPerPage), LooksLikeTableRow(nhan)));
        }

        // Bỏ cả DÃY ≥ MinTableRun nhãn liền nhau trông như hàng bảng; nhãn đứng lẻ thì giữ (có thể là "1 Giới thiệu").
        for (var i = 0; i < ungVien.Count;)
        {
            var j = i;
            while (j < ungVien.Count && ungVien[j].LaHangBang) j++;
            if (j - i >= MinTableRun) { i = j; continue; }
            for (var k = i; k < Math.Max(j, i + 1) && k < ungVien.Count; k++) ketQua.Add(ungVien[k].Muc);
            i = Math.Max(j, i + 1);
        }
        return ketQua.Count > MaxTocItems ? ketQua.Take(MaxTocItems).ToList() : ketQua;
    }

    // ── 🆕 (2026-11-11, đợt 40) Lọc nhãn cho MỤC LỤC ─────────────────────────────────────────────────────────────
    // SemanticChunker CỐ Ý dễ dãi khi đoán tiêu đề (đoán nhầm chỉ làm một đoạn có nhãn thừa — xem IsHeadingLine). Mục lục thì
    // không được dễ dãi như vậy: rà bản Render ngày 11/11 với chính báo cáo đồ án của August, cột mục lục 60 dòng có tới 27 dòng
    // không phải tiêu đề — dòng của trang "Mục lục" trong tài liệu (có dấu chấm dẫn "…… 14"), hàng bảng ký hiệu viết tắt
    // ("2 API Application Programming …"), hàng bảng kiểm thử ("1 Đăng nhập Đúng email … Đạt"), câu mô tả chương bị cắt
    // ("Chương 1 Tổng quan đề tài: Trình bày …") và mảnh số liệu ("2.5 điểm"). Lọc ở ĐÂY (chỉ mục lục), không sửa luật của
    // SemanticChunker: đổi luật đó là đổi nhãn đã lưu trong mọi đoạn — phải xử lý lại toàn bộ tài liệu, và kéo theo Lộ trình
    // học, bộ đánh giá truy hồi.

    /// <summary>Số nhãn "hàng bảng" liền nhau tối thiểu để coi cả dãy là một bảng bị rút thành chữ.</summary>
    public const int MinTableRun = 3;

    private static readonly System.Text.RegularExpressions.Regex ChamDan =
        new(@"(\.\s?){4,}|…{2,}", System.Text.RegularExpressions.RegexOptions.Compiled);
    private static readonly System.Text.RegularExpressions.Regex SoTran =
        new(@"^\d{1,3}\s+\S", System.Text.RegularExpressions.RegexOptions.Compiled);

    private static int SoTu(string s) => s.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length;

    /// <summary>
    /// Nhãn có đáng vào mục lục không. Loại: dòng có dấu chấm dẫn (trang "Mục lục" của chính tài liệu); phần chữ sau số bắt đầu
    /// bằng chữ THƯỜNG ("2.5 điểm" — tiêu đề luôn viết hoa chữ đầu); câu dài (≥ 16 tiếng; có dấu phẩy và ≥ 9 tiếng; hoặc sau
    /// dấu hai chấm còn ≥ 8 tiếng — câu mô tả chương); số mục cấp một lớn hơn 30 ("100. ScoreRisk được tính…" — không tài liệu
    /// học nào có chương 100).
    /// </summary>
    public static bool IsTocWorthy(string? label)
    {
        if (string.IsNullOrWhiteSpace(label)) return false;
        var t = label.Trim();
        if (ChamDan.IsMatch(t)) return false;

        var (so, chu) = DocumentOutline.SplitNumber(t);
        if (!string.IsNullOrEmpty(so))
        {
            if (chu.Length > 0 && char.IsLetter(chu[0]) && char.IsLower(chu[0])) return false;
            var dau = so.Split('.')[0];
            if (int.TryParse(dau, out var cap1) && cap1 > 30) return false;
        }

        // Đếm theo TIẾNG (tiếng Việt tách âm tiết bằng dấu cách) nên ngưỡng cao hơn cảm giác: "3.2.4. Xây dựng mô-đun phân tích
        // điểm yếu dựa trên kết quả làm bài" là 14 tiếng mà vẫn là tiêu đề thật.
        var tu = SoTu(t);
        if (tu >= 16) return false;
        if (tu >= 9 && t.Contains(", ")) return false;
        var haiCham = t.IndexOf(": ", StringComparison.Ordinal);
        if (haiCham > 0 && SoTu(t[(haiCham + 2)..]) >= 8) return false;   // "Chương 2 …: Trình bày các khái niệm …"
        return true;
    }

    /// <summary>
    /// Nhãn trông như MỘT HÀNG BẢNG bị rút thành chữ: số trần không dấu chấm ("2 API …", không phải "2. Kiến trúc") theo sau
    /// bởi ít nhất 6 từ. Một nhãn như vậy đứng lẻ vẫn có thể là tiêu đề kiểu "1 Giới thiệu chung về hệ thống" — chỉ khi
    /// <see cref="MinTableRun"/> nhãn như thế đứng LIỀN NHAU (STT 1, 2, 3… của bảng) thì BuildToc mới bỏ cả dãy.
    /// </summary>
    public static bool LooksLikeTableRow(string? label)
        => !string.IsNullOrWhiteSpace(label) && SoTran.IsMatch(label.Trim()) && SoTu(label) >= 7;
}
