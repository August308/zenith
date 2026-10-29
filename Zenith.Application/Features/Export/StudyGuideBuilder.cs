using System.Text;
using Zenith.Application.Features.Documents;

namespace Zenith.Application.Features.Export;

/// <summary>
/// 🆕 (2026-09-07, đợt 7) ĐỀ CƯƠNG ÔN TẬP TỰ ĐỘNG: GHI CHÚ CỦA NGƯỜI HỌC, XẾP THEO MỤC LỤC
/// TÀI LIỆU, ĐỐI CHIẾU VỚI MỨC THÀNH THẠO ĐO ĐƯỢC.
///
/// ━━ BA THỨ RỜI RẠC, GHÉP LẠI THÀNH MỘT ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Tới trước đợt này, Zenith có ba mảnh dữ liệu không hề nói chuyện với nhau:
///   ① GHI CHÚ (đợt 5) — người học bôi đen và ghi lại, nhưng chỉ xem lại được bằng cách mở
///      trình đọc và cuộn; không in ra được, không mang vào phòng thi được.
///   ② MỤC LỤC (đợt 6) — biết tài liệu có những chương mục nào và mỗi mục nằm ở đoạn nào.
///   ③ MỨC THÀNH THẠO (đợt 3–6) — biết người học đúng bao nhiêu phần trăm ở từng chủ đề.
/// Ghép ba thứ đó lại thì ra đúng thứ sinh viên tự làm bằng tay trước mỗi kỳ thi: một bản đề
/// cương theo thứ tự chương, có ghi chú của chính mình, và biết chỗ nào mình còn yếu.
///
/// ━━ THỨ KHÔNG AI TỰ LÀM ĐƯỢC: PHÁT HIỆN "YẾU MÀ KHÔNG CÓ GHI CHÚ" ━━━━━━━━━━━━━━━━
/// Đây mới là phần đáng giá nhất, và nó chỉ khả thi khi có đủ cả ba mảnh trên. Một mục mà
/// người học ĐANG YẾU nhưng KHÔNG có ghi chú nào là dấu hiệu gần như chắc chắn của một phần
/// đã đọc lướt qua mà tưởng là hiểu. Bản thân người học không phát hiện ra được — vì với họ,
/// phần đó "không có gì đáng ghi". Đề cương đánh dấu riêng những mục như vậy ở đầu tệp.
///
/// ━━ VÌ SAO GẮN GHI CHÚ VÀO MỤC BẰNG KHOẢNG CHỈ SỐ ĐOẠN ━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Ghi chú neo theo <c>ChunkIndex</c> (xem DocumentNote), còn mục lục biết đoạn ĐẦU TIÊN của
/// mỗi mục. Vì các mục nằm theo đúng thứ tự tài liệu, khoảng của mục thứ i là
/// [First(i), First(i+1)) — và khoảng đó tự động là khoảng của mục SÂU NHẤT chứa đoạn ấy,
/// không cần duyệt cây. Mục cuối cùng chạy tới hết tài liệu.
///
/// ⚠️ Ghi chú nằm TRƯỚC mục đầu tiên (phần mở đầu, lời nói đầu — chưa có tiêu đề nào) không
/// thuộc mục nào. Chúng KHÔNG bị vứt đi mà gom vào một phần "Ghi chú chưa xếp mục" ở cuối:
/// im lặng đánh rơi ghi chú của người dùng là điều tệ nhất một công cụ xuất dữ liệu có thể làm.
///
/// ━━ LỚP THUẦN ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Không I/O, thời gian truyền từ ngoài vào. Sinh Markdown vì nó vừa đọc được ngay dưới dạng
/// chữ thuần, vừa dán thẳng vào Word/Google Docs được, vừa in được — không cần thư viện nào.
/// </summary>
public static class StudyGuideBuilder
{
    /// <summary>
    /// Dưới ngưỡng này thì một mục được coi là ĐANG YẾU và được nêu riêng ở đầu đề cương.
    /// Dùng đúng ngưỡng "đã nhớ chắc" của <see cref="Analysis.StudyPlanBuilder"/> để đề cương
    /// và trang Phân tích không nói hai chuyện khác nhau về cùng một mục.
    /// </summary>
    public const double WeakThreshold = Analysis.StudyPlanBuilder.ConfidentThreshold;

    /// <summary>
    /// Giới hạn độ dài phần trích dẫn của một ghi chú trong đề cương.
    ///
    /// Bôi đen cả một trang là chuyện có thật; in nguyên xi thì đề cương dài bằng tài liệu và
    /// mất hẳn công dụng "bản rút gọn". Người học vẫn xem được đầy đủ trong trình đọc.
    /// </summary>
    public const int MaxQuoteLength = 240;

    /// <summary>Một ghi chú, rút gọn về đúng thứ lớp này cần.</summary>
    public readonly record struct Note(int ChunkIndex, string SelectedText, string? Content, string ColorTag);

    /// <summary>Kết quả: nội dung Markdown và vài con số để giao diện nói cho người dùng biết.</summary>
    public sealed record StudyGuide(
        string Markdown,
        int NoteCount,
        int SectionsWithNotes,
        int WeakSectionsWithoutNotes);

    /// <summary>
    /// Khoảng chỉ số đoạn của mục thứ <paramref name="index"/>: [đầu, hết).
    /// Mục cuối chạy tới <paramref name="totalChunks"/>.
    /// </summary>
    /// <param name="outlineTruncated">
    /// Mục lục có bị cắt ở <see cref="DocumentOutline.MaxNodes"/> hay không — lấy từ
    /// <see cref="DocumentOutline.BuildDetailed"/>. Tham số BẮT BUỘC, cố ý không đặt giá trị
    /// mặc định: bản trước tự suy bằng <c>nodes.Count >= MaxNodes</c> và suy sai với tài
    /// liệu có đúng 200 mục; một giá trị mặc định sẽ để nguyên cái bẫy đó cho người gọi sau.
    /// </param>
    public static (int From, int To) RangeOf(
        IReadOnlyList<DocumentOutline.OutlineNode> nodes, int index, int totalChunks,
        bool outlineTruncated)
    {
        var from = nodes[index].FirstChunkIndex;

        if (index + 1 < nodes.Count)
            return (from, Math.Max(nodes[index + 1].FirstChunkIndex, from + 1));

        // 🔧 (2026-09-07) MỤC CUỐI: chỉ kéo tới hết tài liệu khi mục lục KHÔNG bị cắt.
        //
        // DocumentOutline dừng ở MaxNodes = 200 mục. Với tài liệu có nhiều tiêu đề hơn thế,
        // cho mục thứ 200 chạy tới hết tài liệu sẽ gom MỌI ghi chú của phần còn lại vào dưới
        // tiêu đề của nó — bản in trông hoàn toàn hợp lý và không có gì báo là sai chỗ.
        // Khi bị cắt, phần dôi ra rơi vào nhóm "chưa xếp được vào mục", nơi có câu giải thích.
        //
        // 🔧 (2026-09-07) Cờ này giờ do DocumentOutline.BuildDetailed nói ra, không còn suy
        // từ số mục — xem chú thích ở tham số outlineTruncated.
        var to = outlineTruncated
            ? from + Math.Max(1, nodes[index].ChunkCount)
            : Math.Max(from + 1, totalChunks);

        return (from, Math.Max(to, from + 1));
    }

    /// <summary>
    /// Mục thứ <paramref name="index"/> và TOÀN BỘ mục con của nó có thật sự không có ghi chú
    /// nào không.
    ///
    /// Cây con = từ mục đó cho tới mục kế tiếp có cấp NHỎ HƠN HOẶC BẰNG. Suy được như vậy vì
    /// các mục nằm đúng theo thứ tự tài liệu (xem DocumentOutline), nên không cần dựng cấu
    /// trúc cha-con thật.
    /// </summary>
    private static bool CayConTrongRong(
        IReadOnlyList<DocumentOutline.OutlineNode> nodes,
        List<List<Note>> theoMuc,
        int index)
    {
        for (var k = index; k < nodes.Count; k++)
        {
            if (k > index && nodes[k].Depth <= nodes[index].Depth) break;
            if (theoMuc[k].Count > 0) return false;
        }
        return true;
    }

    /// <summary>
    /// Thêm dấu gạch chéo ngược trước ký tự MỞ KHỐI của Markdown khi nó đứng đầu dòng.
    ///
    /// Phần bôi đen là văn bản rút từ tài liệu, nên một dòng bắt đầu bằng "#", "-", "1." hay
    /// "|" là chuyện hoàn toàn bình thường (mục đánh số, gạch đầu dòng, ô bảng). Không thoát
    /// thì đề cương vỡ bố cục — đúng thứ mà MotDong được viết ra để chặn cho phần tiêu đề.
    /// Chỉ thoát ký tự ĐẦU DÒNG: ở giữa dòng chúng không mang nghĩa cấu trúc nào.
    /// </summary>
    private static string ThoatDauKhoiDong(string dong)
    {
        var t = dong.TrimStart();
        if (t.Length == 0) return dong;

        // Giữ nguyên phần thụt lề đầu dòng rồi ghép lại, KHÔNG dùng dong.Replace(t, ...):
        // Replace tìm theo nội dung nên nếu phần thụt lề tình cờ chứa lại chuỗi t thì nó thay
        // nhầm chỗ. Cắt theo VỊ TRÍ thì không có chỗ nào để nhầm.
        var thutLe = dong[..(dong.Length - t.Length)];

        // 🔧 (2026-09-07, vòng rà đợt 7) CẮT phần thụt lề từ 4 dấu cách trở lên.
        //
        // Markdown coi dòng thụt vào ≥ 4 dấu cách là KHỐI MÃ. Văn bản bôi đen từ PDF rất hay
        // có dòng thụt sâu (định nghĩa, đoạn xuống dòng trong bảng), nên một trích dẫn bình
        // thường sẽ biến thành khối mã: phông chữ đơn cách, mất hết định dạng, và những gì
        // hàm này vừa thoát ở trên lại hiện ra nguyên xi vì trong khối mã dấu \ không có
        // nghĩa. Giữ lại tối đa 3 dấu cách là vừa đủ để không kích hoạt luật đó mà vẫn thấy
        // được là dòng có thụt vào.
        // MỘT dấu TAB cũng mở khối mã (Markdown quy TAB về 4 dấu cách), nên chỉ đếm độ dài
        // chuỗi là chưa đủ — dòng thụt bằng đúng một TAB có thutLe.Length == 1 mà vẫn thành
        // khối mã. TrimStart() ở trên đã cắt cả TAB nên nó nằm gọn trong thutLe.
        if (thutLe.Length >= 4 || thutLe.Contains('\t')) thutLe = "   ";

        var dau = t[0];
        if (dau is '#' or '-' or '+' or '*' or '>' or '|' or '=')
            return thutLe + "\\" + t;

        // "1." / "12)" mở một danh sách đánh số.
        var i = 0;
        while (i < t.Length && char.IsDigit(t[i])) i++;
        if (i > 0 && i < t.Length && (t[i] == '.' || t[i] == ')'))
            return thutLe + t[..i] + "\\" + t[i..];

        // 🔧 (2026-09-11) TRẢ VỀ thutLe + t, KHÔNG PHẢI dong.
        //
        // Bản vòng rà đợt 7 đã rút gọn thutLe ở trên nhưng dòng cuối vẫn trả nguyên `dong` —
        // tức là bản sửa chỉ có tác dụng với dòng mở đầu bằng ký tự đặc biệt (#, -, 1. …).
        // Dòng chữ thường thụt ≥ 4 dấu cách hoặc một TAB — đúng ca hay gặp nhất khi bôi đen
        // PDF — vẫn lọt nguyên thụt lề và mở khối mã. Hai test GhiChuThutLe… đỏ trên máy thật
        // (11/09) chính là vì dòng này; bộ công cụ kiểm không chạy test nên không thấy.
        return thutLe + t;
    }

    /// <summary>
    /// Dựng đề cương.
    /// </summary>
    /// <param name="totalChunks">Tổng số đoạn của tài liệu — để biết mục cuối kéo dài tới đâu.</param>
    /// <param name="outlineTruncated">Mục lục có bị cắt ở MaxNodes không — xem <see cref="RangeOf"/>.</param>
    /// <param name="nowVn">Thời điểm hiện tại theo GIỜ VIỆT NAM (xem Common.VietnamTime).</param>
    public static StudyGuide Build(
        string documentTitle,
        IReadOnlyList<DocumentOutline.OutlineNode> nodes,
        IReadOnlyList<Note> notes,
        int totalChunks,
        bool outlineTruncated,
        DateTime nowVn)
    {
        nodes ??= Array.Empty<DocumentOutline.OutlineNode>();
        notes ??= Array.Empty<Note>();

        // ── ① Gắn từng ghi chú vào đúng một mục ───────────────────────────────────────────
        var theoMuc = new List<List<Note>>(nodes.Count);
        for (var i = 0; i < nodes.Count; i++) theoMuc.Add(new List<Note>());
        var khongThuocMuc = new List<Note>();

        // Sắp ghi chú theo thứ tự đọc để đề cương đi theo mạch tài liệu, không theo thứ tự
        // người dùng tình cờ tạo ra chúng.
        foreach (var note in notes.OrderBy(n => n.ChunkIndex))
        {
            var idx = -1;
            for (var i = 0; i < nodes.Count; i++)
            {
                var (from, to) = RangeOf(nodes, i, totalChunks, outlineTruncated);
                if (note.ChunkIndex >= from && note.ChunkIndex < to) { idx = i; break; }
            }

            if (idx >= 0) theoMuc[idx].Add(note);
            else khongThuocMuc.Add(note);
        }

        // ── ② Mục ĐANG YẾU mà KHÔNG có ghi chú nào ────────────────────────────────────────
        //
        // 🔧 (2026-09-07) XÉT CẢ CÂY CON, không chỉ riêng mục đó.
        //
        // Ghi chú được gắn vào mục SÂU NHẤT chứa đoạn của nó, nên khoảng của một mục CHA chỉ
        // gồm mấy đoạn mở đầu nằm giữa tiêu đề chương và mục con đầu tiên. Xét riêng khoảng
        // ấy thì một chương mà người học đã ghi chú dày đặc khắp 1.1, 1.2, 1.3 vẫn bị coi là
        // "không có ghi chú nào" — và vì mức thành thạo của chương được gộp lên từ các mục
        // con (xem DocumentOutline), chương đó yếu bất cứ khi nào con nó yếu.
        //
        // Hệ quả của bản đầu, trên ĐÚNG loại tài liệu mà tính năng này nhắm tới (giáo trình
        // có chương mục): tính năng chủ lực nói "bạn chưa đánh dấu gì khi đọc" ngay với những
        // chương người học ghi chú kỹ nhất — lời buộc tội sai, mà người dùng không có cách
        // nào biết lập luận đằng sau nó hỏng.
        var yeuMaTrong = new List<DocumentOutline.OutlineNode>();
        for (var i = 0; i < nodes.Count; i++)
        {
            var m = nodes[i].MasteryPercent;
            if (!m.HasValue || m.Value >= WeakThreshold) continue;
            if (!CayConTrongRong(nodes, theoMuc, i)) continue;
            yeuMaTrong.Add(nodes[i]);
        }

        // ── ③ Dựng Markdown ───────────────────────────────────────────────────────────────
        var sb = new StringBuilder();
        sb.Append("# Đề cương ôn tập — ").Append(MotDong(documentTitle)).Append("\n\n");
        sb.Append("> Tạo tự động từ ghi chú của bạn trong Zenith, ")
          .Append(nowVn.ToString("HH:mm dd/MM/yyyy")).Append(".\n");
        sb.Append("> Phần trăm là tỉ lệ trả lời đúng của bạn ở các câu hỏi thuộc mục đó.\n\n");

        if (yeuMaTrong.Count > 0)
        {
            sb.Append("## ⚠️ Đang yếu mà chưa có ghi chú nào\n\n");
            sb.Append("Những mục dưới đây bạn trả lời đúng dưới ")
              .Append(WeakThreshold.ToString("F0", System.Globalization.CultureInfo.InvariantCulture))
              .Append("% nhưng chưa đánh dấu gì khi đọc — thường là dấu hiệu đã đọc lướt qua ")
              .Append("mà tưởng đã hiểu. Đọc lại chính những mục này trước.\n\n");

            foreach (var node in yeuMaTrong)
            {
                sb.Append("- **").Append(MotDong(node.Label)).Append("** — ")
                  .Append(PhanTram(node)).Append('\n');
            }
            sb.Append('\n');
        }

        sb.Append("## Nội dung theo mục lục\n\n");

        var mucCoGhiChu = 0;
        for (var i = 0; i < nodes.Count; i++)
        {
            var node = nodes[i];
            var ghiChu = theoMuc[i];

            // Mục không có ghi chú VÀ không có số liệu thì bỏ hẳn: in ra chỉ làm đề cương dài
            // thêm mà không mang một thông tin nào. Mục có số liệu vẫn in dù trống, vì con số
            // đó chính là thông tin.
            if (ghiChu.Count == 0 && !node.MasteryPercent.HasValue) continue;
            if (ghiChu.Count > 0) mucCoGhiChu++;

            // Cấp 0 → "###" (dưới hai cấp tiêu đề của chính đề cương), tối đa "######".
            var muc = new string('#', Math.Min(6, node.Depth + 3));
            sb.Append(muc).Append(' ').Append(MotDong(node.Label));

            if (node.MasteryPercent.HasValue)
                sb.Append("  \n_").Append(PhanTram(node)).Append('_');

            sb.Append("\n\n");

            if (ghiChu.Count == 0)
            {
                sb.Append("_Chưa có ghi chú nào ở mục này._\n\n");
                continue;
            }

            foreach (var note in ghiChu) VietMotGhiChu(sb, note);
        }

        if (khongThuocMuc.Count > 0)
        {
            sb.Append("## Ghi chú chưa xếp được vào mục\n\n");

            // 🔧 (2026-09-07) Câu giải thích phải theo TRẠNG THÁI THẬT.
            //
            // Bản đầu cố định một lý do: "nằm trước tiêu đề đầu tiên". Nhưng nhóm này còn gom
            // hai ca khác: ghi chú có ChunkIndex vượt quá phạm vi (tài liệu được xử lý lại và
            // ngắn đi — xem DocumentNote), và TOÀN BỘ ghi chú của một tài liệu không dựng được
            // mục lục. Ca thứ hai chính là đường mà giao diện đang quảng cáo ("Xuất ghi chú"
            // trên trang lộ trình), nên khi đó 100% ghi chú hiện ra kèm một lý do sai 100%.
            //
            // 🔧 (2026-09-07, vòng rà đợt 7) Thêm NHÁNH THỨ BA cho mục lục bị cắt.
            //
            // Khi tài liệu có hơn MaxNodes tiêu đề, mục cuối cùng KHÔNG được kéo tới hết tài
            // liệu (xem RangeOf), nên toàn bộ ghi chú ở phần đuôi — có thể là hàng trăm — đổ
            // vào nhóm này. Hai câu giải thích cũ đều nói sai về chúng: chúng không nằm trước
            // tiêu đề nào, cũng không phải đoạn đã biến mất. Người học sẽ đi tìm một lỗi
            // không tồn tại thay vì hiểu rằng tài liệu của họ đơn giản là dài quá mức.
            sb.Append(nodes.Count == 0
                ? "_Tài liệu này chưa dựng được mục lục nên toàn bộ ghi chú nằm ở đây._\n\n"
                : outlineTruncated
                ? $"_Tài liệu này có nhiều hơn {DocumentOutline.MaxNodes} mục nên mục lục dừng " +
                  $"lại ở mục thứ {DocumentOutline.MaxNodes}. Ghi chú thuộc phần sau đó được gom " +
                  "vào đây theo đúng thứ tự đọc._\n\n"
                : "_Nằm ngoài phạm vi các mục nhận ra được: phần trước tiêu đề đầu tiên (lời nói " +
                  "đầu, mục lục), hoặc đoạn không còn tồn tại sau khi tài liệu được xử lý lại._\n\n");
            foreach (var note in khongThuocMuc) VietMotGhiChu(sb, note);
        }

        if (notes.Count == 0)
        {
            sb.Append("---\n\n");
            sb.Append("_Bạn chưa có ghi chú nào trong tài liệu này. Mở trình đọc, bôi đen đoạn ")
              .Append("cần nhớ rồi lưu lại — lần sau xuất đề cương sẽ có đủ._\n");
        }

        return new StudyGuide(
            Markdown:                 sb.ToString(),
            NoteCount:                notes.Count,
            SectionsWithNotes:        mucCoGhiChu,
            WeakSectionsWithoutNotes: yeuMaTrong.Count);
    }

    /// <summary>Một ghi chú trong đề cương: phần bôi đen làm trích dẫn, lời ghi thêm nằm dưới.</summary>
    private static void VietMotGhiChu(StringBuilder sb, Note note)
    {
        // Dấu "> " ở mỗi dòng chứ không chỉ dòng đầu: Markdown chỉ nối dòng vào khối trích dẫn
        // khi dòng đó cũng bắt đầu bằng ">", còn không thì phần sau rơi ra ngoài khối.
        var trichDan = CatNgan(note.SelectedText, MaxQuoteLength);
        foreach (var dong in trichDan.Split('\n'))
            sb.Append("> ").Append(ThoatDauKhoiDong(dong.TrimEnd())).Append('\n');

        if (!string.IsNullOrWhiteSpace(note.Content))
            // 🔧 (2026-09-07) Nhãn màu in ĐẬM và lời ghi nằm CÙNG DÒNG với nó.
            //
            // Bản đầu để lời ghi bắt đầu một dòng mới, nên một ghi chú mở đầu bằng "#" hay
            // "- " sẽ được Markdown hiểu là TIÊU ĐỀ hoặc danh sách, chen thẳng vào hệ thống
            // tiêu đề của chính đề cương. Đặt sau "**Nhãn:** " thì ký tự đầu dòng không còn
            // là ký tự đầu dòng nữa, nên không mở được khối nào.
            //
            // Cũng cắt độ dài: NoteRules cho phép tới 2000 ký tự, gấp tám lần giới hạn đặt
            // cho phần trích dẫn — mà lý do đặt giới hạn ("bản rút gọn") thì giống hệt nhau.
            sb.Append('\n')
              .Append("**").Append(Documents.NoteRules.ColorLabel(note.ColorTag)).Append(":** ")
              .Append(MotDong(CatNgan(note.Content, MaxQuoteLength * 2))).Append('\n');

        sb.Append('\n');
    }

    /// <summary>Phần trăm + nhãn, viết một lần cho mọi chỗ dùng.</summary>
    private static string PhanTram(DocumentOutline.OutlineNode node)
        => node.MasteryPercent.HasValue
            ? $"{node.MasteryPercent.Value.ToString("F0", System.Globalization.CultureInfo.InvariantCulture)}% " +
              $"({node.CorrectCount}/{node.TotalQuestions} câu) · {node.MasteryLabel}"
            : node.MasteryLabel;

    /// <summary>
    /// Gộp mọi khoảng trắng thành một dấu cách — dùng cho những chỗ PHẢI nằm gọn một dòng
    /// (tiêu đề mục, dòng ghi chú). Một dấu xuống dòng lọt vào giữa tiêu đề Markdown sẽ cắt
    /// tiêu đề làm đôi và phần sau thành đoạn văn thường.
    /// </summary>
    private static string MotDong(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return string.Empty;

        var sb = new StringBuilder(s.Length);
        var truocLaTrang = false;
        foreach (var ch in s)
        {
            if (char.IsWhiteSpace(ch))
            {
                if (!truocLaTrang) sb.Append(' ');
                truocLaTrang = true;
            }
            else { sb.Append(ch); truocLaTrang = false; }
        }
        return sb.ToString().Trim();
    }

    /// <summary>Cắt ở RANH GIỚI TỪ, không cắt giữa từ.</summary>
    private static string CatNgan(string? s, int gioiHan)
    {
        var t = (s ?? string.Empty).Trim();
        if (t.Length <= gioiHan) return t;

        var cat = t[..gioiHan];
        var khoangTrangCuoi = cat.LastIndexOf(' ');
        if (khoangTrangCuoi > gioiHan / 2) cat = cat[..khoangTrangCuoi];
        return cat.TrimEnd() + "…";
    }

    /// <summary>Tên tệp gợi ý. Dùng lại luật làm sạch của ExportFormatter để mọi tệp Zenith
    /// xuất ra có cùng một kiểu tên.</summary>
    public static string SuggestFileName(string documentTitle, DateTime nowVn)
        => ExportFormatter.SuggestQuizFileName("de-cuong-" + documentTitle, nowVn);
}
