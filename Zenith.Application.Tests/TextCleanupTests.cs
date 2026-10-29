using Xunit;
using Zenith.Application.Features.Documents;

namespace Zenith.Application.Tests;

/// <summary>
/// 🆕 (2026-09-13, đợt 11) Test làm sạch văn bản. Trọng tâm là hai phía của cùng một sai lầm:
/// bỏ SÓT header lặp (rác lọt vào đoạn) và bỏ NHẦM nội dung thật (mất bài học).
/// </summary>
public class TextCleanupTests
{
    private static List<List<string>> Trang(params string[][] pages)
        => pages.Select(p => p.ToList()).ToList();

    [Fact]
    public void BoHeaderLapOMoiTrang()
    {
        var sach = TextCleanup.DropRepeatedLines(Trang(
            new[] { "MAN104 - QUẢN LÝ DỰ ÁN", "Khái niệm cơ bản" },
            new[] { "MAN104 - QUẢN LÝ DỰ ÁN", "Vai trò người quản lý" },
            new[] { "MAN104 - QUẢN LÝ DỰ ÁN", "Các lỗi thường gặp" }));

        Assert.All(sach, t => Assert.DoesNotContain("MAN104 - QUẢN LÝ DỰ ÁN", t));
        Assert.Equal(3, sach.Sum(t => t.Count));
    }

    [Fact]
    public void GiuNoiDungDaiDuLap()
    {
        // Đoạn văn dài lặp lại vẫn là nội dung — xoá đi là mất bài học.
        var dai = new string('x', TextCleanup.MaxHeaderLength + 1);
        var sach = TextCleanup.DropRepeatedLines(Trang(new[] { dai }, new[] { dai }, new[] { dai }));
        Assert.All(sach, t => Assert.Contains(dai, t));
    }

    [Fact]
    public void TaiLieuNganKhongBiCatXen()
    {
        // 2 trang: không đủ cơ sở để kết luận dòng nào là header.
        var sach = TextCleanup.DropRepeatedLines(Trang(new[] { "Tiêu đề", "A" }, new[] { "Tiêu đề", "B" }));
        Assert.Equal(4, sach.Sum(t => t.Count));
    }

    [Fact]
    public void BoSoTrangDungMotMinh()
    {
        var sach = TextCleanup.DropRepeatedLines(Trang(new[] { "1", "A" }, new[] { "2", "B" }, new[] { "3", "C" }));
        Assert.Equal(new[] { "A", "B", "C" }, sach.SelectMany(t => t));
    }

    [Fact]
    public void DongXuatHienItHonMotNuaSoTrangThiGiuLai()
    {
        var sach = TextCleanup.DropRepeatedLines(Trang(
            new[] { "Ghi chú" }, new[] { "Ghi chú" }, new[] { "A" }, new[] { "B" }, new[] { "C" }, new[] { "D" }));
        Assert.Contains("Ghi chú", sach.SelectMany(t => t));
    }

    [Fact]
    public void GopKhoangTrangThua()
        => Assert.Equal("Quản lý dự án", TextCleanup.NormalizeLine("  Quản   lý\tdự án  "));

    [Fact]
    public void GhepTrang_TrangCachNhauBangDongTrong()
    {
        var vb = TextCleanup.Compose(Trang(new[] { "A", "B" }, new[] { "C" }));
        Assert.Equal("A\nB\n\nC", vb);
    }

    [Fact]
    public void GhepTrang_BoTrangRong()
        => Assert.Equal("A\n\nC", TextCleanup.Compose(Trang(new[] { "A" }, System.Array.Empty<string>(), new[] { "C" })));

    [Fact]
    public void TachDoan_TheoDongTrong()
        => Assert.Equal(2, TextCleanup.SplitParagraphs("Đoạn một\ndòng hai\n\nĐoạn hai").Count);

    [Fact]
    public void TachDoan_KhongCoDongTrongThiMoiDongLaMotKhoi()
        => Assert.Equal(3, TextCleanup.SplitParagraphs("A\nB\nC").Count);

    [Fact]
    public void TachDoan_ChuoiRong() => Assert.Empty(TextCleanup.SplitParagraphs("   "));
}
