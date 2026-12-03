using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using Zenith.Application.Features.Documents;
using Zenith.Infrastructure.Services.Documents;

namespace Zenith.Web.Tests.HoiQuy;

/// <summary>
/// 🆕 (2026-12-02, đợt 47) Rút chữ DOCX giữ lại TIÊU ĐỀ của Word (kiểu Title/Heading theo TÊN kiểu, OutlineLevel, hoặc đoạn
/// ngắn in đậm toàn bộ) dưới dạng "# " / "## " để SemanticChunker gắn nhãn đoạn và trình đọc dựng phân cấp. Không cần ứng
/// dụng chạy — dựng tệp Word ngay trong bộ nhớ.
/// </summary>
public class HoiQuyDot47DocxTests
{
    private static MemoryStream TaoDocx(Action<Body, StyleDefinitionsPart> dung)
    {
        var ms = new MemoryStream();
        using (var doc = WordprocessingDocument.Create(ms, WordprocessingDocumentType.Document, true))
        {
            var main = doc.AddMainDocumentPart();
            main.Document = new Document(new Body());
            var kieu = main.AddNewPart<StyleDefinitionsPart>();
            kieu.Styles = new Styles(
                // Word bản địa hoá đặt mã kiểu khác "Heading1" — tra theo TÊN kiểu mới nhận được.
                new Style(new StyleName { Val = "heading 1" }) { Type = StyleValues.Paragraph, StyleId = "u1" },
                new Style(new StyleName { Val = "heading 2" }) { Type = StyleValues.Paragraph, StyleId = "u2" },
                new Style(new StyleName { Val = "Title" }) { Type = StyleValues.Paragraph, StyleId = "Title" });
            dung(main.Document.Body!, kieu);
            main.Document.Save();
        }
        ms.Position = 0;
        return ms;
    }

    private static Paragraph Doan(string chu, string? maKieu = null, bool dam = false, int? nuaDiem = null)
    {
        var rp = new RunProperties();
        if (dam) rp.Append(new Bold());
        if (nuaDiem is int n) rp.Append(new FontSize { Val = n.ToString() });
        var p = new Paragraph(new Run(rp, new Text(chu)));
        if (maKieu != null) p.PrependChild(new ParagraphProperties(new ParagraphStyleId { Val = maKieu }));
        return p;
    }

    private const string CauDai = "Trong mô hình quan hệ, dữ liệu được tổ chức thành các quan hệ gồm thuộc tính và bộ, mỗi bộ không được trùng nhau.";

    [Fact]
    public async Task TieuDeTheoKieuWord_VaDinhDangTay_ThanhNhanDoan_DoanThuongGiuNguyen()
    {
        using var tep = TaoDocx((b, _) =>
        {
            b.Append(Doan("Cơ sở dữ liệu — Ôn tập", "Title"));
            b.Append(Doan(CauDai));
            b.Append(Doan("Mô hình quan hệ", "u1"));
            b.Append(Doan(CauDai));
            b.Append(Doan("Khoá ngoại", "u2"));
            b.Append(Doan(CauDai));
            b.Append(Doan("Bảng tóm tắt các dạng chuẩn", dam: true, nuaDiem: 28));   // định dạng tay
            b.Append(Doan(CauDai));
            b.Append(Doan("Câu in đậm nhưng là câu hoàn chỉnh.", dam: true));          // kết thúc bằng dấu chấm ⇒ không phải tiêu đề
        });

        var chu = await new DocumentTextExtractor().ExtractTextAsync(tep, "docx");
        var dong = chu.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(x => x.Trim()).ToList();
        Assert.Contains("# Cơ sở dữ liệu — Ôn tập", dong);
        Assert.Contains("# Mô hình quan hệ", dong);
        Assert.Contains("## Khoá ngoại", dong);
        Assert.Contains("## Bảng tóm tắt các dạng chuẩn", dong);
        Assert.Contains("Câu in đậm nhưng là câu hoàn chỉnh.", dong);
        Assert.DoesNotContain(dong, d => d.StartsWith("#") && d.Contains("Trong mô hình quan hệ"));

        // Chia đoạn: mỗi tiêu đề thành nhãn "[...]" (không còn dấu #), đoạn đầu mang tên tài liệu ⇒ trình đọc dựng cấp 1.
        var doan = SemanticChunker.Chunk(chu, chunkSizeTokens: 40, overlapTokens: 0);
        var nhan = doan.Select(DocumentOutline.HeadingOf).ToList();
        Assert.Equal("Cơ sở dữ liệu — Ôn tập", nhan[0]);
        Assert.Contains("Khoá ngoại", nhan);
        Assert.DoesNotContain(nhan, n => n != null && n.StartsWith('#'));
        Assert.Equal(1, ReaderHeadings.LevelOf(nhan[0]!, 0));
    }

    [Fact]
    public async Task DoanDamDai_KhongPhaiTieuDe()
    {
        using var tep = TaoDocx((b, _) =>
        {
            b.Append(Doan(string.Join(' ', Enumerable.Repeat("chữ", 20)), dam: true));   // > 15 từ
            b.Append(Doan(CauDai));
        });
        var chu = await new DocumentTextExtractor().ExtractTextAsync(tep, "docx");
        Assert.DoesNotContain("#", chu);
    }
}
