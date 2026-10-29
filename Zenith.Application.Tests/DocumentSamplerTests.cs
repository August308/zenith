using Xunit;
using Zenith.Application.Features.Documents;

namespace Zenith.Application.Tests;

/// <summary>
/// 🆕 (2026-09-18, đợt 15) Kiểm bộ lấy mẫu tài liệu.
///
/// Tính chất quan trọng nhất: mẫu phải CHẠM TỚI PHẦN CUỐI tài liệu. Đó chính là thứ bản cũ
/// làm sai — nối tất cả rồi cắt 6000 ký tự đầu, nên quiz của một giáo trình 300 trang chỉ hỏi
/// về bìa và mục lục.
/// </summary>
public class DocumentSamplerTests
{
    private static List<string> Doan(int soDoan, int doDai = 500)
        => Enumerable.Range(0, soDoan).Select(i => $"[{i}]" + new string('x', doDai - 4)).ToList();

    [Fact]
    public void RongHoacNull_TraVeChuoiRong()
    {
        Assert.Equal("", DocumentSampler.Sample(null));
        Assert.Equal("", DocumentSampler.Sample(new List<string>()));
    }

    [Fact]
    public void TaiLieuNgan_LayTronVen()
    {
        var ds = Doan(3, 100);
        var kq = DocumentSampler.Sample(ds);
        Assert.All(ds, d => Assert.Contains(d, kq));
    }

    [Fact]
    public void TaiLieuDai_KhongVuotHanMuc()
    {
        var kq = DocumentSampler.Sample(Doan(500), 6000);
        Assert.True(kq.Length <= 6000 + 500, $"độ dài {kq.Length} vượt hạn mức quá nhiều");
    }

    [Fact]
    public void TaiLieuDai_MauPhaiChamToiPhanCUOI()
    {
        // Đây là ca hồi quy cho đúng lỗi cũ: cách nối-rồi-cắt sẽ không bao giờ chứa đoạn cuối.
        var ds = Doan(300);
        var kq = DocumentSampler.Sample(ds, 6000);
        Assert.Contains("[0]", kq);
        var nuaSau = Enumerable.Range(150, 150).Any(i => kq.Contains($"[{i}]"));
        Assert.True(nuaSau, "mẫu không chạm tới nửa sau của tài liệu");
    }

    [Fact]
    public void KhongLayTrungMotDoanHaiLan()
    {
        var kq = DocumentSampler.Sample(Doan(20), 100000);
        foreach (var i in Enumerable.Range(0, 20))
        {
            var dem = 0; var vt = 0;
            while ((vt = kq.IndexOf($"[{i}]", vt, StringComparison.Ordinal)) >= 0) { dem++; vt++; }
            Assert.True(dem <= 1, $"đoạn {i} xuất hiện {dem} lần");
        }
    }

    [Fact]
    public void TaiLap_HaiLanGoiRaCungKetQua()
        => Assert.Equal(DocumentSampler.Sample(Doan(200)), DocumentSampler.Sample(Doan(200)));

    [Fact]
    public void HanMucKhongDuong_TraVeRong()
        => Assert.Equal("", DocumentSampler.Sample(Doan(10), 0));

    [Fact]
    public void DoanRongKhongLamHongMau()
    {
        var ds = new List<string> { "", "abc", "", "def" };
        var kq = DocumentSampler.Sample(ds, 100);
        Assert.DoesNotContain("\n\n\n", kq);
    }

    [Fact]
    public void GhiChuChiHienKhiChamTran()
    {
        Assert.Equal("", DocumentSampler.CoverageNote(3, 100, 6000));
        Assert.NotEqual("", DocumentSampler.CoverageNote(300, 6000, 6000));
    }
}
