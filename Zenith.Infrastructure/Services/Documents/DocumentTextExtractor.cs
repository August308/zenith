using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using Zenith.Application.Common.Interfaces;
using Zenith.Application.Features.Documents;

namespace Zenith.Infrastructure.Services.Documents;

/// <summary>
/// Extract text thuần từ PDF (PdfPig) / DOCX (DocumentFormat.OpenXml).
/// Dùng chung bởi DocumentProcessingJob (indexing pipeline) và
/// GenerateQuizCommand/GenerateFlashcardsCommand (cần content thật để sinh câu hỏi/flashcard —
/// 🔧 trước đây 2 handler này tự StreamReader đọc byte nhị phân, ra text rác).
///
/// ━━ 🔧 (2026-09-13, đợt 11) VIẾT LẠI: TỪ, DÒNG, TRANG — KHÔNG PHẢI MỘT CHUỖI DÍNH LIỀN ━━━
/// Bản cũ dùng <c>page.Text</c>. Thuộc tính đó nối các ký tự theo thứ tự chúng nằm trong tệp,
/// KHÔNG chèn dấu cách cũng không xuống dòng — vì trong PDF, "khoảng trắng" thường không phải
/// một ký tự mà chỉ là khoảng cách toạ độ giữa hai chữ. Kết quả nhìn thấy trên trình đọc:
/// "Cungcấpnềntảngkháiniệmvàkhungtamgiácdựán…" — cả tài liệu là một khối chữ liền, đọc không
/// nổi, và người học tưởng hệ thống làm hỏng tệp của họ.
///
/// Hỏng nặng hơn ở chỗ không nhìn thấy: SemanticChunker cắt đoạn theo dòng trống và dấu chấm
/// câu. Không có dòng nào thì nó không có chỗ nào để cắt, nên các đoạn bị cắt tuỳ tiện giữa
/// câu — RAG trích dẫn ra những mẩu cụt đầu cụt đuôi.
///
/// Cách mới: PdfPig tự gom ký tự thành TỪ theo khoảng cách (GetWords), ta gom từ thành DÒNG
/// theo toạ độ đáy chữ, và mỗi trang là một khối cách nhau dòng trống. Sau đó TextCleanup bỏ
/// header lặp ở mọi trang. Chậm hơn page.Text một chút, đổi lại văn bản đọc được.
///
/// ⚠️ Tài liệu đã tải lên TRƯỚC bản này vẫn giữ đoạn cũ trong cơ sở dữ liệu — phải xoá và tải
/// lại thì mới hưởng cách trích xuất mới.
/// </summary>
public class DocumentTextExtractor : IDocumentTextExtractor
{
    /// <summary>
    /// Sai số toạ độ (đơn vị PDF, 1 ≈ 1/72 inch) để coi hai từ là CÙNG một dòng.
    ///
    /// 3 là chỗ đứng giữa hai kiểu hỏng: quá nhỏ thì chữ có dấu tiếng Việt (ế, ữ) bị đẩy lệch
    /// vài phần trăm điểm và rơi xuống dòng riêng; quá lớn thì hai dòng sát nhau của slide dày
    /// chữ bị gộp làm một. Cỡ chữ nhỏ nhất thường gặp trong slide là 10–12pt, khoảng cách dòng
    /// tối thiểu ~12 đơn vị, nên 3 vẫn cách xa ngưỡng gộp nhầm.
    /// </summary>
    private const double SaiSoDong = 3.0;

    /// <summary>
    /// Khoảng trống ngang (tính theo tỉ lệ bề rộng trang) đủ lớn để coi là RANH GIỚI CỘT.
    ///
    /// Slide và giáo trình hay chia hai cột. Gom theo toạ độ dọc mà không xét khoảng trống ngang
    /// thì hai cột bị đan xen vào nhau thành những câu vô nghĩa kiểu "Khái niệm Ví dụ cơ bản
    /// trong thực tế" — và cái sai đó đi thẳng vào chỉ mục, không ai nhìn thấy cho tới khi AI trả
    /// lời lạc đề. 18% bề ngang là khoảng cách mà chữ trong cùng một câu gần như không bao giờ
    /// đạt tới (khoảng cách từ thường dưới 2%), nhưng rãnh giữa hai cột thì luôn vượt.
    /// </summary>
    private const double TiLeRanhCot = 0.18;

    public async Task<string> ExtractTextAsync(Stream fileStream, string fileType, CancellationToken ct = default)
        => (await ExtractAsync(fileStream, fileType, ct)).Text;

    /// <summary>🆕 (2026-10-07, đợt 23) Bản trả kèm số trang — xem IDocumentTextExtractor.</summary>
    public Task<DocumentExtraction> ExtractAsync(Stream fileStream, string fileType, CancellationToken ct = default)
    {
        var ketQua = new DocumentExtraction(string.Empty, 0);

        // 🆕 (2026-12-24, đợt 63) Chặn bom nén TRƯỚC khi thư viện Open XML mở gói. Cửa tải lên đã chặn rồi; kiểm lại ở đây vì tệp
        // cũ trong kho và việc nền chạy lại (Hangfire giữ việc trong CSDL qua lần khởi động) không đi qua cửa đó.
        if ((string.Equals(fileType, "docx", StringComparison.OrdinalIgnoreCase) || string.Equals(fileType, "pptx", StringComparison.OrdinalIgnoreCase))
            && OpenXmlLimits.Kiem(fileStream) is { } quaLon)
            throw new InvalidDataException(quaLon);

        if (string.Equals(fileType, "docx", StringComparison.OrdinalIgnoreCase))
            ketQua = new DocumentExtraction(DocTuDocx(fileStream), 0);
        else if (string.Equals(fileType, "pdf", StringComparison.OrdinalIgnoreCase))
            ketQua = DocTuPdf(fileStream, ct);
        else if (string.Equals(fileType, "pptx", StringComparison.OrdinalIgnoreCase))
            ketQua = DocTuPptx(fileStream, ct);

        return Task.FromResult(ketQua);
    }

    private static DocumentExtraction DocTuPdf(Stream fileStream, CancellationToken ct)
    {
        using var pdf = UglyToad.PdfPig.PdfDocument.Open(fileStream);
        var trangs = new List<IReadOnlyList<string>>();

        foreach (var page in pdf.GetPages())
        {
            ct.ThrowIfCancellationRequested();

            // Trang XOAY (bản quét chụp ngang, phụ lục khổ ngang) có toạ độ không còn tương ứng
            // với "dòng chữ nằm ngang" nữa; gom theo Y sẽ ra mỗi từ một dòng. Trường hợp hiếm này
            // lùi về page.Text — xấu, nhưng xấu có kiểm soát vẫn hơn là văn bản bịa ra thứ tự.
            if (page.Rotation.Value % 180 != 0)
            {
                trangs.Add(new List<string> { TextCleanup.NormalizeLine(page.Text) });
                continue;
            }

            var dongs = GomTuThanhDong(page);

            // Trang không có từ nào (ảnh chụp, sơ đồ thuần hình) vẫn giữ chỗ bằng danh sách
            // rỗng — Compose sẽ bỏ qua, nhưng phép đếm "header lặp ở bao nhiêu trang" cần đúng
            // tổng số trang, nếu không tài liệu nhiều trang ảnh sẽ hạ ngưỡng phát hiện header.
            trangs.Add(dongs);
        }

        // 🔧 (2026-10-07, đợt 23) Trả kèm SỐ TRANG — trangs có đủ mọi trang kể cả trang trống
        // (xem chú thích ngay trên), nên Count chính là số trang của tệp.
        return new DocumentExtraction(TextCleanup.Compose(TextCleanup.DropRepeatedLines(trangs)), trangs.Count);
    }

    /// <summary>
    /// 🆕 (2026-10-07, đợt 23) Rút chữ từ PPTX: mỗi slide là một "trang", gồm chữ trong các khung
    /// văn bản rồi tới ghi chú của người thuyết trình.
    ///
    /// ━━ VÌ SAO THÊM PPTX ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
    /// Slide bài giảng là thứ sinh viên có nhiều nhất, và giảng viên phát ở dạng .pptx chứ
    /// không phải PDF. Bắt người học tự xuất sang PDF trước là một bước thừa, và bản xuất còn
    /// MẤT phần ghi chú thuyết trình — nơi giảng viên hay viết lời giải thích đầy đủ nhất.
    /// OpenXml (đã có sẵn cho DOCX) đọc được PPTX, nên không thêm thư viện nào.
    ///
    /// ━━ THỨ TỰ SLIDE ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
    /// PHẢI đi theo SlideIdList của bài trình chiếu. PresentationPart.SlideParts liệt kê theo thứ
    /// tự các tệp nằm trong gói zip — tức thứ tự slide được TẠO RA, không phải thứ tự trình
    /// chiếu. Kéo một slide lên đầu trong PowerPoint thì tệp không đổi tên; đọc theo SlideParts
    /// sẽ cho ra một tài liệu xáo trộn mà không lỗi nào báo.
    /// </summary>
    private static DocumentExtraction DocTuPptx(Stream fileStream, CancellationToken ct)
    {
        using var pptx = PresentationDocument.Open(fileStream, false);
        var phanChinh = pptx.PresentationPart;
        var dsSlide = phanChinh?.Presentation?.SlideIdList;
        if (phanChinh == null || dsSlide == null) return new DocumentExtraction(string.Empty, 0);

        var trangs = new List<IReadOnlyList<string>>();

        foreach (var slideId in dsSlide.Elements<DocumentFormat.OpenXml.Presentation.SlideId>())
        {
            ct.ThrowIfCancellationRequested();

            // Slide trỏ tới một phần không tồn tại (tệp hỏng nhẹ) ⇒ giữ chỗ bằng trang rỗng rồi đi
            // tiếp, không để một slide hỏng làm mất cả bài. TryGetPartById chứ không GetPartById:
            // bản sau NÉM khi không thấy mã quan hệ.
            var maQuanHe = slideId.RelationshipId?.Value;
            if (string.IsNullOrEmpty(maQuanHe)
                || !phanChinh.TryGetPartById(maQuanHe, out var phan)
                || phan is not SlidePart slide)
            {
                trangs.Add(new List<string>());
                continue;
            }

            var dongs = new List<string>();

            // Mỗi <a:p> là một đoạn văn trong một khung chữ (tiêu đề, gạch đầu dòng, ô bảng).
            foreach (var doan in slide.Slide.Descendants<DocumentFormat.OpenXml.Drawing.Paragraph>())
            {
                var chu = TextCleanup.NormalizeLine(doan.InnerText);
                if (chu.Length > 0) dongs.Add(chu);
            }

            // Ghi chú thuyết trình. Bỏ dòng chỉ gồm số: đó là ô "số slide" mà PowerPoint tự đặt
            // trong trang ghi chú, không phải nội dung.
            var ghiChu = slide.NotesSlidePart?.NotesSlide;
            if (ghiChu != null)
            {
                foreach (var doan in ghiChu.Descendants<DocumentFormat.OpenXml.Drawing.Paragraph>())
                {
                    var chu = TextCleanup.NormalizeLine(doan.InnerText);
                    if (chu.Length > 0 && !chu.All(char.IsDigit)) dongs.Add(chu);
                }
            }

            trangs.Add(dongs);
        }

        // Cùng bước lọc dòng lặp với PDF: tên môn học / tên giảng viên ở chân mọi slide không
        // được phép chiếm chỗ trong từng đoạn chỉ mục.
        return new DocumentExtraction(TextCleanup.Compose(TextCleanup.DropRepeatedLines(trangs)), trangs.Count);
    }

    /// <summary>
    /// Gom các TỪ của một trang thành các DÒNG đọc được.
    ///
    /// Hai bước, mỗi bước chữa một kiểu hỏng riêng:
    ///   ① Gấp theo chiều dọc: duyệt từ trên xuống, từ nào có đáy chữ lệch không quá
    ///      <see cref="SaiSoDong"/> so với dòng đang mở thì thuộc dòng đó. Cách này khác hẳn
    ///      việc làm tròn Bottom rồi GroupBy: làm tròn chia mặt phẳng thành ô cố định, nên hai
    ///      từ chỉ lệch nhau 1 đơn vị vẫn có thể rơi vào hai ô khác nhau nếu chúng nằm đúng chỗ
    ///      giáp ranh — đúng cảnh của chữ tiếng Việt có dấu, thứ mà cách này sinh ra để tránh.
    ///   ② Cắt theo chiều ngang: trong một dòng, khoảng trống lớn hơn
    ///      <see cref="TiLeRanhCot"/> bề ngang trang là ranh giới cột, tách thành hai dòng.
    /// </summary>
    private static List<string> GomTuThanhDong(UglyToad.PdfPig.Content.Page page)
    {
        var tu = page.GetWords()
            .Where(w => !string.IsNullOrWhiteSpace(w.Text))
            .OrderByDescending(w => w.BoundingBox.Bottom)
            .ThenBy(w => w.BoundingBox.Left)
            .ToList();

        var dongs = new List<string>();
        var dangMo = new List<UglyToad.PdfPig.Content.Word>();
        double dayDong = 0;

        void DongLai()
        {
            if (dangMo.Count == 0) return;
            foreach (var manh in CatTheoCot(dangMo, page.Width))
            {
                var text = TextCleanup.NormalizeLine(string.Join(" ", manh.Select(w => w.Text)));
                if (text.Length > 0) dongs.Add(text);
            }
            dangMo.Clear();
        }

        foreach (var w in tu)
        {
            if (dangMo.Count == 0) { dayDong = w.BoundingBox.Bottom; dangMo.Add(w); continue; }
            if (Math.Abs(w.BoundingBox.Bottom - dayDong) <= SaiSoDong) { dangMo.Add(w); continue; }
            DongLai();
            dayDong = w.BoundingBox.Bottom;
            dangMo.Add(w);
        }
        DongLai();

        return dongs;
    }

    /// <summary>Tách một dòng thành nhiều mảnh tại những khoảng trống ngang quá lớn (ranh giới cột).</summary>
    private static List<List<UglyToad.PdfPig.Content.Word>> CatTheoCot(
        List<UglyToad.PdfPig.Content.Word> dong, double beNgangTrang)
    {
        var theoX = dong.OrderBy(w => w.BoundingBox.Left).ToList();
        var nguong = Math.Max(20.0, beNgangTrang * TiLeRanhCot);   // sàn 20 đơn vị cho trang rất hẹp
        var manhs = new List<List<UglyToad.PdfPig.Content.Word>> { new() { theoX[0] } };

        for (var i = 1; i < theoX.Count; i++)
        {
            var khoangTrong = theoX[i].BoundingBox.Left - theoX[i - 1].BoundingBox.Right;
            if (khoangTrong > nguong) manhs.Add(new List<UglyToad.PdfPig.Content.Word>());
            manhs[^1].Add(theoX[i]);
        }
        return manhs;
    }

    private static string DocTuDocx(Stream fileStream)
    {
        using var wordDoc = WordprocessingDocument.Open(fileStream, false);
        if (wordDoc.MainDocumentPart is not { } phanChinh) return string.Empty;

        // 🔧 (2026-10-25, đợt 29) ĐI THEO THỨ TỰ TÀI LIỆU, PHÂN BIỆT ĐOẠN VĂN / BẢNG / SƠ ĐỒ.
        // Bản đợt 11 lấy body.Descendants<Paragraph>() rồi InnerText từng đoạn. Ba chỗ hỏng (ảnh August 25/10):
        //   • Bảng: mỗi Ô thành một "đoạn văn" rời ⇒ "Thông tin", "Chi tiết", "Sinh viên thực hiện", "August"…
        //     đứng thành chuỗi dòng không còn biết cột nào với cột nào. Nay mỗi HÀNG là "| ô | ô |".
        //   • InnerText bỏ qua <w:tab/> và <w:br/> ⇒ chữ hai bên dính nhau ("…hệ thống3" ở mục lục). Nay tab → dấu
        //     cách (hoặc 4 dấu cách trong sơ đồ), ngắt dòng mềm → xuống dòng.
        //   • NormalizeLine gộp khoảng trắng MỌI dòng ⇒ sơ đồ vẽ bằng ┌─┐│ mất căn lề. Nay dòng sơ đồ giữ nguyên.
        // Đi đệ quy qua cả w:sdt (mục lục tự động của Word nằm trong một content control).
        var donVi = new List<TextCleanup.DocUnit>();
        var kieu = DocKieuTieuDe(wordDoc);
        foreach (var phanTu in PhanTuCuaThan(phanChinh)) DiQuaMot(phanTu, donVi, kieu);
        return TextCleanup.ComposeStructured(donVi);
    }

    /// <summary>
    /// 🔧 (2026-12-24, đợt 63) Đọc thân tài liệu TỪNG PHẦN TỬ (đoạn văn, bảng…) thay vì dựng cả cây document.xml trong bộ nhớ: cây
    /// đó tốn gấp 10–20 lần dung lượng chữ, trên máy chủ 512 MB vài tệp dài xử lý cùng lúc là hết chỗ. Kết quả rút ra y như cũ.
    /// </summary>
    private static IEnumerable<DocumentFormat.OpenXml.OpenXmlElement> PhanTuCuaThan(MainDocumentPart phanChinh)
    {
        using var doc = DocumentFormat.OpenXml.OpenXmlReader.Create(phanChinh);
        while (doc.Read() && doc.ElementType != typeof(Body)) { }
        if (doc.EOF || !doc.ReadFirstChild()) yield break;
        do
        {
            if (doc.LoadCurrentElement() is { } phanTu) yield return phanTu;
        }
        while (doc.ReadNextSibling());
    }

    // ── 🆕 (2026-12-02, đợt 47) GIỮ TIÊU ĐỀ CỦA WORD ─────────────────────────────────────────────────────────────────
    // Bản trước rút chữ phẳng: tên tài liệu, chương, mục đều thành đoạn văn thường. SemanticChunker chỉ còn đoán tiêu đề
    // bằng mẫu chữ ("1. …", "Chương …", TOÀN CHỮ HOA) ⇒ tên tài liệu và mục không đánh số mất hết; trình đọc hiện chúng
    // như nội dung (August chụp trên web thật). Nay đoạn là tiêu đề thì ghi kèm dấu Markdown "# " (cấp 1) / "## " — đúng
    // dạng SemanticChunker vốn nhận (MarkdownHeading) và tự bỏ dấu "#" khi gắn nhãn đoạn. Nhận tiêu đề khi:
    //   • đoạn dùng kiểu Title / Heading 1–6 / Subtitle (tra theo TÊN kiểu, vì Word bản tiếng Việt đặt mã kiểu khác), hoặc
    //     có OutlineLevel (Word gán cho mọi kiểu tiêu đề);
    //   • hoặc định dạng tay — kiểu rất phổ biến trong bài làm sinh viên: MỌI đoạn chữ đều đậm, ngắn (≤ 15 từ), không kết
    //     thúc như một câu; cỡ ≥ 16pt thì là cấp 1.
    // Chỉ áp cho tài liệu tải lên / xử lý lại từ nay; tài liệu cũ giữ nguyên tới khi bấm "Xử lý lại".
    private sealed record KieuTieuDe(HashSet<string> Cap1, HashSet<string> Cap2);

    private static KieuTieuDe DocKieuTieuDe(WordprocessingDocument doc)
    {
        var cap1 = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Title", "Heading1" };
        var cap2 = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Subtitle", "Heading2", "Heading3", "Heading4", "Heading5", "Heading6" };
        var styles = doc.MainDocumentPart?.StyleDefinitionsPart?.Styles;
        if (styles != null)
        {
            foreach (var s in styles.Elements<Style>())
            {
                var id = s.StyleId?.Value;
                if (string.IsNullOrEmpty(id)) continue;
                var ten = (s.StyleName?.Val?.Value ?? "").Trim().ToLowerInvariant();
                var cap = s.StyleParagraphProperties?.OutlineLevel?.Val?.Value;
                if (ten is "title" or "heading 1" || cap == 0) cap1.Add(id);
                else if (ten.StartsWith("heading ", StringComparison.Ordinal) || ten == "subtitle" || cap is >= 1 and <= 5) cap2.Add(id);
            }
        }
        return new KieuTieuDe(cap1, cap2);
    }

    /// <summary>0 = đoạn thường; 1 = tiêu đề lớn (tên tài liệu / chương); 2 = tiêu đề mục.</summary>
    private static int CapTieuDe(Paragraph p, string chu, KieuTieuDe kieu)
    {
        if (chu.Length == 0 || chu.Length > SemanticChunker.MaxHeadingChars || chu.Contains('\n') || chu.StartsWith('#')) return 0;
        var maKieu = p.ParagraphProperties?.ParagraphStyleId?.Val?.Value;
        if (maKieu != null && kieu.Cap1.Contains(maKieu)) return 1;
        if (maKieu != null && kieu.Cap2.Contains(maKieu)) return 2;
        var capDong = p.ParagraphProperties?.OutlineLevel?.Val?.Value;
        if (capDong == 0) return 1;
        if (capDong is >= 1 and <= 5) return 2;

        // Định dạng tay.
        if (chu.EndsWith('.') || chu.EndsWith(',') || chu.EndsWith(';') || chu.EndsWith(':')) return 0;
        if (chu.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length > 15) return 0;
        var cacRun = p.Descendants<Run>().Where(r => r.Descendants<Text>().Any(t => t.Text.Trim().Length > 0)).ToList();
        if (cacRun.Count == 0) return 0;
        static bool Dam(Run r) { var b = r.RunProperties?.Bold; return b != null && (b.Val == null || b.Val.Value); }
        if (!cacRun.All(Dam)) return 0;
        var co = cacRun.Select(r => r.RunProperties?.FontSize?.Val?.Value).FirstOrDefault(v => v != null);
        return int.TryParse(co, out var nuaDiem) && nuaDiem >= 32 ? 1 : 2;   // FontSize tính bằng nửa point: 32 = 16pt
    }

    private static void DiQua(DocumentFormat.OpenXml.OpenXmlElement cha, List<TextCleanup.DocUnit> ra, KieuTieuDe kieu)
    {
        foreach (var con in cha.ChildElements) DiQuaMot(con, ra, kieu);
    }

    private static void DiQuaMot(DocumentFormat.OpenXml.OpenXmlElement con, List<TextCleanup.DocUnit> ra, KieuTieuDe kieu)
    {
        switch (con)
        {
            case Paragraph p:
                var chu = ChuCuaDoan(p);
                if (chu.Length == 0) break;
                var cap = CapTieuDe(p, chu, kieu);
                ra.Add(new TextCleanup.DocUnit(cap == 1 ? "# " + chu : cap == 2 ? "## " + chu : chu, false));
                break;
            case Table bang:
                var hang = bang.Elements<TableRow>()
                    .Select(r => r.Elements<TableCell>().Select(c => string.Join(" ", c.Descendants<Paragraph>().Select(ChuCuaDoan))).ToList())
                    .Where(o => o.Any(x => x.Trim().Length > 0))
                    .ToList();
                if (hang.Count == 0) break;
                // Bảng một cột (thường là khung tô màu để nhấn mạnh một đoạn) thì đọc như đoạn văn, không dựng bảng.
                if (hang.All(o => o.Count == 1))
                    foreach (var o in hang) ra.Add(new TextCleanup.DocUnit(o[0], false));
                else
                    ra.Add(new TextCleanup.DocUnit(string.Join("\n", hang.Select(TextCleanup.TableRow)), true));
                break;
            default:
                DiQua(con, ra, kieu);   // w:sdt, w:customXml, w:sdtContent… — đi tiếp vào trong
                break;
        }
    }

    /// <summary>Chữ của một đoạn văn Word, giữ tab và ngắt dòng mềm; bỏ chữ đã bị xoá (chế độ theo dõi thay đổi).</summary>
    private static string ChuCuaDoan(Paragraph p)
    {
        var sb = new System.Text.StringBuilder();
        foreach (var el in p.Descendants())
        {
            switch (el)
            {
                case Text t: sb.Append(t.Text); break;
                case TabChar: case PositionalTab: sb.Append('\t'); break;
                case Break: case CarriageReturn: sb.Append('\n'); break;
            }
        }
        return string.Join("\n", sb.ToString().Split('\n').Select(TextCleanup.NormalizeDocLine).Where(l => l.Trim().Length > 0));
    }
}
