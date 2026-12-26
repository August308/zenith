using System.IO.Compression;
using System.Net;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Zenith.Infrastructure.Services.Documents;
using Zenith.Web.Tests.HaTang;

namespace Zenith.Web.Tests.HoiQuy;

/// <summary>
/// 🆕 (2026-12-24, đợt 63) Lỗi 4 trong báo cáo kiểm thử: tệp DOCX/PPTX vài trăm KB bung ra hàng trăm MB làm sập máy chủ 512 MB.
/// Tệp thử được dựng ngay trong test bằng cách nén chữ lặp lại — không kèm tệp nào trong kho mã.
/// </summary>
[Collection(UngDungCollection.Ten)]
public class HoiQuyDot63TepTests
{
    private readonly UngDungFixture _app;
    public HoiQuyDot63TepTests(UngDungFixture app) => _app = app;

    private const string LoaiWord = "application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml";

    /// <summary>DOCX hợp lệ có word/document.xml dài khoảng <paramref name="mbXml"/> MB, tuỳ chọn kèm một mục rác lớn.</summary>
    private static byte[] Docx(int mbXml, int mbAnh = 0)
    {
        var ms = new MemoryStream();
        using (var z = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            void Ghi(string ten, string chu) { using var w = new StreamWriter(z.CreateEntry(ten).Open(), new UTF8Encoding(false)); w.Write(chu); }
            Ghi("[Content_Types].xml", $"<?xml version=\"1.0\"?><Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"><Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/><Default Extension=\"png\" ContentType=\"image/png\"/><Override PartName=\"/word/document.xml\" ContentType=\"{LoaiWord}\"/></Types>");
            Ghi("_rels/.rels", "<?xml version=\"1.0\"?><Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"r1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument\" Target=\"word/document.xml\"/></Relationships>");
            using (var w = new StreamWriter(z.CreateEntry("word/document.xml", CompressionLevel.Fastest).Open(), new UTF8Encoding(false)))
            {
                w.Write("<?xml version=\"1.0\"?><w:document xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\"><w:body>");
                const string doan = "<w:p><w:r><w:t>Khoa ngoai tham chieu khoa chinh.</w:t></w:r></w:p>";
                for (long da = 0, can = Math.Max(1, mbXml * 1024L * 1024); da < can; da += doan.Length) w.Write(doan);
                w.Write("</w:body></w:document>");
            }
            if (mbAnh > 0)
            {
                using var a = z.CreateEntry("word/media/image1.png", CompressionLevel.Fastest).Open();
                var khoi = new byte[1024 * 1024];
                for (var i = 0; i < mbAnh; i++) a.Write(khoi);
            }
        }
        return ms.ToArray();
    }

    [Theory]
    [InlineData(40, 0)]      // chữ bung ra quá lớn
    [InlineData(0, 120)]     // tổng dung lượng bung ra quá lớn (ảnh, tệp nhúng)
    public async Task RutChu_TepNenBungQuaLon_BiTuChoi_KhongDoc(int mbXml, int mbAnh)
    {
        var tep = Docx(mbXml, mbAnh);
        Assert.True(tep.Length < 2_000_000, "tiền đề: tệp gửi lên rất nhỏ");
        var truoc = GC.GetAllocatedBytesForCurrentThread();
        var loi = await Assert.ThrowsAsync<InvalidDataException>(() => new DocumentTextExtractor().ExtractTextAsync(new MemoryStream(tep), "docx"));
        Assert.Contains("giải nén", loi.Message);
        Assert.True(GC.GetAllocatedBytesForCurrentThread() - truoc < 5_000_000, "phải từ chối TRƯỚC khi giải nén");
        // Cùng một gói mang đuôi .pptx cũng bị chặn ở cửa này.
        await Assert.ThrowsAsync<InvalidDataException>(() => new DocumentTextExtractor().ExtractTextAsync(new MemoryStream(tep), "pptx"));
    }

    /// <summary>
    /// Số byte trong bảng thư mục ZIP do người gửi ghi. Khai gian cho nhỏ thì qua được phép kiểm, nhưng .NET dừng giải nén ở đúng số
    /// byte đã khai ⇒ vẫn không bung ra được. Test này giữ giả định đó khi nâng cấp .NET hoặc thư viện Open XML.
    /// </summary>
    [Fact]
    public async Task RutChu_KhaiGianDungLuong_KhongBungRaDuoc()
    {
        var b = Docx(40);
        var ten = Encoding.ASCII.GetBytes("word/document.xml");
        for (var i = 0; i + 46 + ten.Length < b.Length; i++)
            if (b[i] == 0x50 && b[i + 1] == 0x4B && b[i + 2] == 1 && b[i + 3] == 2 && b.AsSpan(i + 46, ten.Length).SequenceEqual(ten))
                BitConverter.GetBytes(4096).CopyTo(b, i + 24);          // trường "dung lượng gốc" của mục document.xml
        Assert.Null(Zenith.Application.Features.Documents.OpenXmlLimits.Kiem(new MemoryStream(b)));

        var truoc = GC.GetAllocatedBytesForCurrentThread();
        await Assert.ThrowsAnyAsync<Exception>(() => new DocumentTextExtractor().ExtractTextAsync(new MemoryStream(b), "docx"));
        Assert.True(GC.GetAllocatedBytesForCurrentThread() - truoc < 20_000_000, "tệp khai gian vẫn bung ra được");
    }

    [Fact]
    public async Task RutChu_TepWordBinhThuong_VanDocDu()
    {
        // 2 MB XML ≈ hơn 150 trang chữ (bản báo cáo đồ án 50 trang có 0,6 MB XML) ⇒ giới hạn mới không đụng tới tệp thật.
        var chu = await new DocumentTextExtractor().ExtractTextAsync(new MemoryStream(Docx(2, mbAnh: 20)), "docx");
        Assert.True(chu.Length > 1_000_000, $"chỉ đọc được {chu.Length} ký tự");
        Assert.StartsWith("Khoa ngoai tham chieu khoa chinh.", chu);
    }

    [Fact]
    public async Task TaiLen_TepNenBungQuaLon_BaoRoLyDo_KhongTaoTaiLieu_KhongDayLenKho()
    {
        var p = await _app.NguoiMoiAsync();
        var tu = NhatKyDichVu.SoLan;
        var res = await p.PostTepAsync("/document/upload", "File", "bai-giang.docx", Docx(40), ("Title", "Bài giảng"));
        Assert.Equal(HttpStatusCode.Redirect, res.StatusCode);
        Assert.DoesNotContain(NhatKyDichVu.TuLan(tu), x => x.PhuongThuc.StartsWith("IStorageService."));
        Assert.False(await _app.DocCsdlAsync(db => db.Documents.AnyAsync(d => d.UserId == p.UserId)));
    }
}

/// <summary>
/// 🆕 (2026-12-24, đợt 63) Lỗi 5: tệp trên 21 MB ra trang "Lỗi 0". Chạy trên Kestrel thật vì TestServer không có giới hạn dung lượng.
/// </summary>
[Collection(UngDungKestrelCollection.Ten)]
public class HoiQuyDot63TepQuaLonTests
{
    private readonly UngDungKestrelFixture _app;
    public HoiQuyDot63TepQuaLonTests(UngDungKestrelFixture app) => _app = app;

    [Fact]
    public async Task TaiLen_Tren21MB_TrangLoiNoiRoLyDo_MaHttpHopLe()
    {
        var jwt = await _app.NguoiMoiAsync();
        // Phiên trên Kestrel: cùng cookie đăng nhập, khác HttpClient.
        using var http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false }) { BaseAddress = _app.Factory.DiaChiKestrel! };
        var p = jwt.TrenMayKhac(http);

        // Trong hạn: vẫn đi tới action và bị từ chối bằng lời nhắn bình thường (chuyển hướng về trang Tài liệu).
        var vua = await p.PostTepAsync("/document/upload", "File", "a.pdf", new byte[20 * 1024 * 1024 + 100], ("Title", "a"));
        Assert.Equal(HttpStatusCode.Redirect, vua.StatusCode);

        var res = await p.PostTepAsync("/document/upload", "File", "a.pdf", new byte[22 * 1024 * 1024], ("Title", "a"));
        var html = WebUtility.HtmlDecode(await res.Content.ReadAsStringAsync());
        Assert.True(413 == (int)res.StatusCode, $"ma {(int)res.StatusCode} than [{html[..Math.Min(html.Length, 600)]}] loai {res.Content.Headers.ContentType}");
        Assert.Contains("Tệp quá lớn", html);
        Assert.Contains("20 MB", html);
        Assert.DoesNotContain("Lỗi 0", html);
    }
}
