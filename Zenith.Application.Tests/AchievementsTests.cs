using Xunit;
using Zenith.Application.Features.Dashboard;

namespace Zenith.Application.Tests;

/// <summary>🆕 (2026-09-13, đợt 12) Huy hiệu — hàm thuần, không chạm cơ sở dữ liệu.</summary>
public class AchievementsTests
{
    private static Achievements.Stats Moi => new(0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0);

    [Fact]
    public void NguoiMoi_ChuaCoHuyHieuNao_NhungVanCoMucTieu()
    {
        var ds = Achievements.Build(Moi);
        Assert.All(ds, b => Assert.False(b.Earned));
        Assert.All(ds, b => Assert.Equal(0, b.Percent));
        Assert.NotEmpty(ds);
    }

    [Fact]
    public void DatMoc_ThiTinhLaDaDat()
    {
        var ds = Achievements.Build(Moi with { Documents = 1, Attempts = 12, LongestStreak = 7 });
        Assert.True(ds.Single(b => b.Id == "first-doc").Earned);
        Assert.True(ds.Single(b => b.Id == "quiz-10").Earned);
        Assert.True(ds.Single(b => b.Id == "streak-7").Earned);
        Assert.False(ds.Single(b => b.Id == "quiz-50").Earned);
    }

    [Fact]
    public void TienDo_KhongVuotQua100()
        => Assert.Equal(100, Achievements.Build(Moi with { Attempts = 999 }).Single(b => b.Id == "quiz-10").Percent);

    [Fact]
    public void TienDo_TinhDungPhanTram()
        => Assert.Equal(70, Achievements.Build(Moi with { Attempts = 7 }).Single(b => b.Id == "quiz-10").Percent);

    [Fact]
    public void XepDaDatLenTruoc_RoiToiCaiGanDatNhat()
    {
        var ds = Achievements.Build(Moi with { Documents = 1, Attempts = 9 });   // quiz-10 đang 90%
        Assert.True(ds[0].Earned);
        var chuaDat = ds.First(b => !b.Earned);
        Assert.Equal("quiz-10", chuaDat.Id);
    }

    [Fact]
    public void NoiBat_LayToiDaBaCaiDaDatVaMotMucTieuKeTiep()
    {
        var ds = Achievements.Build(Moi with { Documents = 10, Attempts = 50, LongestStreak = 7, PerfectScores = 5 });
        var nb = Achievements.Highlight(ds);
        Assert.Equal(4, nb.Count);
        Assert.Equal(3, nb.Count(b => b.Earned));
        Assert.False(nb[^1].Earned);
    }

    [Fact]
    public void NoiBat_DatHetThiKhongCoMucTieuThua()
    {
        var tatCa = Achievements.Build(new Achievements.Stats(99, 99, 99, 999, 99, 99, 99, 99999, 100, 99, 9, 9));
        Assert.All(Achievements.Highlight(tatCa), b => Assert.True(b.Earned));
    }
}
