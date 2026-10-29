using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using Zenith.Application.Common.Interfaces;
using Zenith.Application.Features.Exams;
using Zenith.Domain.Enums;

namespace Zenith.Infrastructure.Services.Exams;

/// <summary>
/// 🆕 (2026-10-08, đợt 24) Ghi đề thi ra tệp Word bằng DocumentFormat.OpenXml (thư viện dự án đã dùng để
/// ĐỌC .docx từ đợt đầu — không thêm gói nào).
///
/// Tệp sinh ra cố ý ĐƠN GIẢN: đoạn văn thường, không style tuỳ biến, không bảng lồng. Giảng viên gần
/// như chắc chắn sẽ mở nó ra để chèn logo trường, đổi phông, thêm phách — một tệp dựng bằng đoạn văn
/// trơn thì sửa gì cũng không vỡ bố cục.
///
/// Lớp này chỉ SẮP CHỮ. Thứ tự câu, chữ cái phương án và bảng đáp án đã được ExamPrintModel tính
/// xong; ở đây không có phép hoán vị nào.
/// </summary>
public class ExamDocxWriter : IExamDocumentWriter
{
    // Cỡ chữ của OpenXml tính bằng NỬA điểm: "26" = 13pt.
    private const string CoChuThuong = "26";
    private const string CoChuTieuDe = "30";
    private const string PhongChu = "Times New Roman";

    public byte[] WritePapers(IReadOnlyList<ExamPrintModel.PrintPaper> papers, bool includeKey)
    {
        using var ms = new MemoryStream();
        using (var tep = WordprocessingDocument.Create(ms, WordprocessingDocumentType.Document, true))
        {
            var phanChinh = tep.AddMainDocumentPart();
            var than = new Body();

            for (var i = 0; i < papers.Count; i++)
            {
                if (i > 0) than.AppendChild(NgatTrang());
                VietMotMaDe(than, papers[i]);
            }

            if (includeKey && papers.Count > 0)
            {
                than.AppendChild(NgatTrang());
                VietBangDapAn(than, papers);
            }

            // Khổ A4, lề 2 cm — phải là phần tử CUỐI của thân tài liệu.
            than.AppendChild(new SectionProperties(
                new PageSize { Width = 11906U, Height = 16838U },
                new PageMargin { Top = 1134, Bottom = 1134, Left = 1134U, Right = 1134U, Header = 567U, Footer = 567U, Gutter = 0U }));

            phanChinh.Document = new DocumentFormat.OpenXml.Wordprocessing.Document(than);
            phanChinh.Document.Save();
        }
        return ms.ToArray();
    }

    private static void VietMotMaDe(Body than, ExamPrintModel.PrintPaper de)
    {
        than.AppendChild(Doan(de.Title, dam: true, coChu: CoChuTieuDe, giua: true));
        if (!string.IsNullOrWhiteSpace(de.Subject))
            than.AppendChild(Doan("Môn: " + de.Subject!.Trim(), giua: true));
        than.AppendChild(Doan($"Thời gian làm bài: {de.DurationMinutes} phút · Số câu: {de.Questions.Count} · Mã đề: {de.Code}", dam: true, giua: true));
        than.AppendChild(Doan("Họ và tên: ............................................................   Mã số: ........................"));
        than.AppendChild(Doan(string.Empty));

        foreach (var cau in de.Questions)
        {
            var diem = ExamPrintModel.PointsOnScale(cau.Points, de.TotalPoints);
            var dongDau = new Paragraph(ThuocTinhDoan(giua: false, cachTren: "120"));
            dongDau.AppendChild(Chu($"Câu {cau.Number}", dam: true));
            dongDau.AppendChild(Chu($" ({diem.ToString("0.##", System.Globalization.CultureInfo.GetCultureInfo("vi-VN"))} điểm). ", nghieng: true));
            dongDau.AppendChild(Chu(cau.Content));
            than.AppendChild(dongDau);

            if (cau.Type == QuestionType.FillInBlank)
            {
                than.AppendChild(Doan("Trả lời: ..............................................................................", thutLe: "360"));
                continue;
            }

            foreach (var pa in cau.Options)
            {
                var dong = new Paragraph(ThuocTinhDoan(giua: false, thutLe: "360"));
                dong.AppendChild(Chu(pa.Letter + ". ", dam: true));
                dong.AppendChild(Chu(pa.Text));
                than.AppendChild(dong);
            }
        }

        than.AppendChild(Doan(string.Empty));
        than.AppendChild(Doan("— HẾT —", dam: true, giua: true));
    }

    private static void VietBangDapAn(Body than, IReadOnlyList<ExamPrintModel.PrintPaper> papers)
    {
        than.AppendChild(Doan("BẢNG ĐÁP ÁN", dam: true, coChu: CoChuTieuDe, giua: true));
        than.AppendChild(Doan(papers[0].Title, giua: true));
        than.AppendChild(Doan(string.Empty));

        var soCau = papers.Max(p => p.Questions.Count);
        var bang = new Table(new TableProperties(
            new TableWidth { Width = "5000", Type = TableWidthUnitValues.Pct },
            new TableBorders(
                // Thứ tự con của tblBorders theo lược đồ: top, left, bottom, right, insideH, insideV.
                new TopBorder { Val = BorderValues.Single, Size = 4U },
                new LeftBorder { Val = BorderValues.Single, Size = 4U },
                new BottomBorder { Val = BorderValues.Single, Size = 4U },
                new RightBorder { Val = BorderValues.Single, Size = 4U },
                new InsideHorizontalBorder { Val = BorderValues.Single, Size = 4U },
                new InsideVerticalBorder { Val = BorderValues.Single, Size = 4U })));

        // tblGrid (bắt buộc theo lược đồ, đứng ngay sau tblPr): mỗi cột một gridCol. Word tự tính được
        // khi thiếu, LibreOffice thì chia cột lệch.
        var luoi = new TableGrid();
        for (var c = 0; c <= papers.Count; c++) luoi.AppendChild(new GridColumn());
        bang.AppendChild(luoi);

        // Hàng tiêu đề: "Câu" rồi tới các mã đề. Bảng DỌC (mỗi câu một hàng) vì số câu thường lớn hơn
        // nhiều so với số mã đề — bảng ngang 40 cột không in vừa khổ A4.
        var tieuDe = new TableRow();
        tieuDe.AppendChild(O("Câu", dam: true));
        foreach (var p in papers) tieuDe.AppendChild(O("Mã " + p.Code, dam: true));
        bang.AppendChild(tieuDe);

        for (var i = 0; i < soCau; i++)
        {
            var hang = new TableRow();
            hang.AppendChild(O((i + 1).ToString(System.Globalization.CultureInfo.InvariantCulture), dam: true));
            foreach (var p in papers)
                hang.AppendChild(O(i < p.Questions.Count ? p.Questions[i].AnswerLabel : string.Empty));
            bang.AppendChild(hang);
        }

        than.AppendChild(bang);
    }

    // ── các mẩu dựng sẵn ──────────────────────────────────────────────────────────────────────────

    private static Paragraph Doan(string chu, bool dam = false, string coChu = CoChuThuong, bool giua = false, string? thutLe = null)
    {
        var doan = new Paragraph(ThuocTinhDoan(giua, thutLe));
        doan.AppendChild(Chu(chu, dam, coChu: coChu));
        return doan;
    }

    private static ParagraphProperties ThuocTinhDoan(bool giua, string? thutLe = null, string cachTren = "0")
    {
        var tt = new ParagraphProperties();
        // Thứ tự phần tử con trong pPr do lược đồ quy định: spacing → ind → jc. Sai thứ tự thì Word vẫn
        // mở được nhưng báo "tệp có nội dung không đọc được" với một số phiên bản.
        tt.AppendChild(new SpacingBetweenLines { Before = cachTren, After = "60" });
        if (thutLe != null) tt.AppendChild(new Indentation { Left = thutLe });
        if (giua) tt.AppendChild(new Justification { Val = JustificationValues.Center });
        return tt;
    }

    private static Run Chu(string chu, bool dam = false, bool nghieng = false, string coChu = CoChuThuong)
    {
        // Thứ tự trong rPr cũng do lược đồ quy định: rFonts → b → i → sz.
        var tt = new RunProperties();
        tt.AppendChild(new RunFonts { Ascii = PhongChu, HighAnsi = PhongChu, ComplexScript = PhongChu });
        if (dam) tt.AppendChild(new Bold());
        if (nghieng) tt.AppendChild(new Italic());
        tt.AppendChild(new FontSize { Val = coChu });

        // Preserve: giữ khoảng trắng đầu/cuối ("A. " phải còn dấu cách trước nội dung phương án).
        return new Run(tt, new Text(LamSach(chu)) { Space = SpaceProcessingModeValues.Preserve });
    }

    private static TableCell O(string chu, bool dam = false)
    {
        var doan = new Paragraph(ThuocTinhDoan(giua: true));
        doan.AppendChild(Chu(chu, dam));
        return new TableCell(doan);
    }

    private static Paragraph NgatTrang() => new(new Run(new Break { Type = BreakValues.Page }));

    /// <summary>
    /// Bỏ ký tự điều khiển mà XML 1.0 cấm (0x00–0x08, 0x0B, 0x0C, 0x0E–0x1F). Nội dung câu hỏi đến từ
    /// PDF người dùng tải lên và từ mô hình ngôn ngữ; một ký tự như vậy lọt vào là tệp .docx hỏng
    /// hẳn — Word từ chối mở, không có thông báo nào chỉ ra câu nào gây ra.
    /// </summary>
    private static string LamSach(string? chu)
    {
        if (string.IsNullOrEmpty(chu)) return string.Empty;
        var sb = new System.Text.StringBuilder(chu.Length);
        for (var i = 0; i < chu.Length; i++)
        {
            var c = chu[i];
            if (c == '\t' || c == '\n' || c == '\r') { sb.Append(' '); continue; }
            if (c < 0x20 || c == 0xFFFE || c == 0xFFFF) continue;

            // Nửa cặp thay thế (surrogate) ĐỨNG LẺ cũng làm bộ ghi XML ném lỗi: chỉ giữ khi đủ cặp cao + thấp.
            if (char.IsHighSurrogate(c))
            {
                if (i + 1 < chu.Length && char.IsLowSurrogate(chu[i + 1])) { sb.Append(c).Append(chu[i + 1]); i++; }
                continue;
            }
            if (char.IsLowSurrogate(c)) continue;
            sb.Append(c);
        }
        return sb.ToString();
    }
}
