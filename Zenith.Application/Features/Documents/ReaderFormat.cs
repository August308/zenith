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
    /// </summary>
    public static List<TocItem> BuildToc(IReadOnlyList<(int ChunkIndex, string Content)>? chunks, int chunksPerPage)
    {
        var ketQua = new List<TocItem>();
        if (chunks is null || chunks.Count == 0 || chunksPerPage <= 0) return ketQua;
        string? truoc = null;
        var thuTu = 0;
        foreach (var (idx, content) in chunks.OrderBy(c => c.ChunkIndex))
        {
            var vt = thuTu++;
            var nhan = DocumentOutline.HeadingOf(content);
            if (string.IsNullOrWhiteSpace(nhan) || string.Equals(nhan, truoc, StringComparison.Ordinal)) continue;
            truoc = nhan;
            var (so, _) = DocumentOutline.SplitNumber(nhan);
            var sau = string.IsNullOrEmpty(so) ? 0 : Math.Min(2, DocumentOutline.DepthOf(so));
            ketQua.Add(new TocItem(nhan, sau, idx, vt / chunksPerPage));
            if (ketQua.Count >= MaxTocItems) break;
        }
        return ketQua;
    }
}
