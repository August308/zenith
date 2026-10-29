using Xunit;
using Zenith.Application.Features.Dashboard;

namespace Zenith.Application.Tests;

/// <summary>🆕 (2026-09-11, đợt 9) Test cho bản đồ sao và câu mô tả hoạt động trên Dashboard.</summary>
public class SkyMapAndActivityTextTests
{
    private static readonly DateTime Now = new(2026, 9, 11, 0, 0, 0, DateTimeKind.Utc);
    private static readonly Guid Doc = Guid.NewGuid();

    private static SkyMap.Response R(string topic, bool ok, int daysAgo, Guid? doc = null)
        => new(topic, doc ?? Doc, ok, Now.AddDays(-daysAgo));

    [Fact]
    public void SaoMoi_VungChac_KhongMo()
    {
        var s = SkyMap.Build(new[] { R("A", true, 0), R("A", true, 0), R("A", true, 0) }, null, Now).Single();
        Assert.Equal(100, s.MasteryPercent);
        Assert.False(s.IsDim);
        Assert.Equal(1.0, s.Brightness);   // hôm nay vừa làm ⇒ R = 1
    }

    [Fact]
    public void CungMucVung_LauKhongOn_ThiMoHon()
    {
        var gan = SkyMap.Build(new[] { R("A", true, 1), R("A", true, 1) }, null, Now).Single();
        var xa = SkyMap.Build(new[] { R("A", true, 200), R("A", true, 200) }, null, Now).Single();
        Assert.True(xa.Brightness < gan.Brightness);
        Assert.True(xa.IsDim);   // 100% đúng nhưng hơn nửa năm không đụng ⇒ đang mờ
    }

    [Fact]
    public void ItCauHoi_LaSaoTamThoi_KhongBaoMo()
    {
        var s = SkyMap.Build(new[] { R("A", false, 30) }, null, Now).Single();
        Assert.True(s.Tentative);
        Assert.False(s.IsDim);   // một câu sai chưa đủ để kết luận là quên
    }

    [Fact]
    public void ChomSao_TheoTaiLieuXuatHienNhieuNhat()
    {
        var khac = Guid.NewGuid();
        var ten = new Dictionary<Guid, string> { [Doc] = "rgr", [khac] = "test" };
        var s = SkyMap.Build(new[] { R("A", true, 0, khac), R("A", true, 0), R("A", true, 0) }, ten, Now).Single();
        Assert.Equal("rgr", s.Constellation);
    }

    [Fact]
    public void GopChuDe_KhongPhanBietHoaThuong()
        => Assert.Single(SkyMap.Build(new[] { R("Mạng", true, 0), R("mạng ", false, 0) }, null, Now));

    [Fact]
    public void KhongVuotQuaMaxStars()
    {
        // 🔧 (2026-10-25, đợt 29) 40 → MaxStars + 20: trần nâng từ 18 lên 60, 40 sao không còn vượt trần.
        var ds = Enumerable.Range(0, SkyMap.MaxStars + 20).Select(i => R("T" + i, true, 0)).ToList();
        Assert.Equal(SkyMap.MaxStars, SkyMap.Build(ds, null, Now).Count);
    }

    [Fact]
    public void HoatDong_KhongBaoGioInGuidRa()
    {
        var id = Guid.NewGuid();
        var dong = ActivityText.Describe("UploadDoc:" + id, new Dictionary<Guid, string> { [id] = "rgr.docx" }, null);
        Assert.Equal("Tải lên tài liệu “rgr.docx”", dong.Text);

        var khongRo = ActivityText.Describe("UploadDoc:" + Guid.NewGuid(), null, null);
        Assert.DoesNotContain("-", khongRo.Text);   // tài liệu đã xoá: vẫn không lộ GUID
    }

    [Fact]
    public void HoatDong_LamQuiz_KemDiem()
    {
        var id = Guid.NewGuid();
        var dong = ActivityText.Describe($"SubmitQuiz:{id}:60", null, new Dictionary<Guid, string> { [id] = "test (de)" });
        Assert.Equal("Làm quiz “test (de)” · 60 điểm", dong.Text);
    }
}
