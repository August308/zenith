using Xunit;
using Zenith.Application.Features.Dashboard;

namespace Zenith.Application.Tests;

/// <summary>
/// 🆕 (2026-10-25, đợt 29) Test bố cục bản đồ sao: chia trang, mức màu, và KHÔNG CHỒNG CHỮ — đúng ba điều
/// August yêu cầu sau ảnh chụp 3 chòm đã đè chữ.
/// </summary>
public class SkyLayoutTests
{
    private static SkyMap.Star Sao(string chom, string ten, double sang, int tong = 5, bool tamThoi = false)
        => new(ten, chom, null, (int)(tong * sang), tong, Math.Round(sang * 100), 0, sang,
               IsDim: !tamThoi && sang < SkyMap.DimThreshold, Tentative: tamThoi);

    private static List<SkyMap.Star> Chom(string ten, int soSao, double sang)
        => Enumerable.Range(1, soSao).Select(i => Sao(ten, $"{ten} chủ đề {i}", sang)).ToList();

    [Theory]
    [InlineData(85, SkyLayout.Band.Vung)]
    [InlineData(70, SkyLayout.Band.Vung)]
    [InlineData(69.9, SkyLayout.Band.HoiYeu)]
    [InlineData(50, SkyLayout.Band.HoiYeu)]
    [InlineData(49, SkyLayout.Band.YeuVua)]
    [InlineData(30, SkyLayout.Band.YeuVua)]
    [InlineData(29, SkyLayout.Band.CucYeu)]
    [InlineData(0, SkyLayout.Band.CucYeu)]
    public void NguongMau(double diem, SkyLayout.Band can) => Assert.Equal(can, SkyLayout.BandOf(diem));

    [Fact]
    public void ChomChiToanSaoChuaDuDuLieu_LaChuaRo_KhongPhaiCucYeu()
    {
        var c = SkyLayout.Summarize(new[] { Sao("A", "x", 0, 1, tamThoi: true), Sao("A", "y", 0, 1, tamThoi: true) }).Single();
        Assert.Equal(SkyLayout.Band.ChuaRo, c.Band);
    }

    [Fact]
    public void DiemChom_ChiTinhSaoDuDuLieu()
    {
        // Một sao chưa đủ dữ liệu (độ sáng 0) không được kéo chòm xuống "cực yếu".
        var c = SkyLayout.Summarize(new[] { Sao("A", "x", 0.9), Sao("A", "y", 0.8), Sao("A", "z", 0, 1, tamThoi: true) }).Single();
        Assert.Equal(85, c.Score);
        Assert.Equal(SkyLayout.Band.Vung, c.Band);
    }

    [Fact]
    public void ItChom_ChiMotTrangChinh()
    {
        var sao = Chom("A", 3, 0.9).Concat(Chom("B", 2, 0.2)).ToList();
        var trang = SkyLayout.Paginate(SkyLayout.Summarize(sao));
        Assert.Single(trang);
        Assert.Equal("Chính", trang[0].Group);
        Assert.Equal(2, trang[0].Items.Count);
    }

    [Fact]
    public void ThuTuTrang_Chinh_HoiYeu_YeuVua_CucYeu()
    {
        var sao = Chom("Lớn1", 6, 0.9).Concat(Chom("Lớn2", 5, 0.9)).Concat(Chom("Lớn3", 4, 0.9))
            .Concat(Chom("Vàng", 2, 0.6)).Concat(Chom("Cam", 2, 0.4)).Concat(Chom("Đỏ", 2, 0.1)).ToList();
        var trang = SkyLayout.Paginate(SkyLayout.Summarize(sao));
        Assert.Equal(new[] { "Chính", "Hơi yếu", "Yếu vừa", "Cực yếu", "Vững" }, trang.Select(t => t.Group).ToArray());
        Assert.Equal(new[] { "Lớn1", "Lớn2", "Lớn3" }, trang[0].Items.Select(c => c.Name).ToArray());
        Assert.Equal("Đỏ", trang[3].Items.Single().Name);
    }

    [Fact]
    public void MoiTrangToiDaBaChom_NhomDongThiTachNhieuTrang()
    {
        var sao = Enumerable.Range(1, 7).SelectMany(i => Chom($"Đỏ{i}", 2, 0.1 + i * 0.01)).ToList();
        var trang = SkyLayout.Paginate(SkyLayout.Summarize(sao));
        Assert.All(trang, t => Assert.True(t.Items.Count <= SkyLayout.PerPage));
        var cucYeu = trang.Where(t => t.Group == "Cực yếu").ToList();
        Assert.Equal(3, cucYeu.Count);
        Assert.Equal(new[] { 1, 2, 3 }, cucYeu.Select(t => t.Index).ToArray());
        Assert.All(cucYeu, t => Assert.Equal(3, t.Of));
        // Yếu nhất (điểm thấp nhất) đứng đầu nhóm.
        Assert.Equal("Đỏ1", cucYeu[0].Items[0].Name);
    }

    [Fact]
    public void ChomQuaDong_GiuSaoMoTruoc_VaBaoSoAn()
    {
        var sao = Chom("A", 10, 0.9).Append(Sao("A", "Zz mờ", 0.1)).ToList();
        var c = SkyLayout.Summarize(sao).Single();
        Assert.Equal(SkyLayout.MaxStarsPerConstellation, c.Stars.Count);
        Assert.Equal(11 - SkyLayout.MaxStarsPerConstellation, c.Hidden);
        Assert.Contains(c.Stars, s => s.Topic == "Zz mờ");
    }

    [Fact]
    public void ChiSaoMo_DuocInTen()
    {
        var sao = new[] { Sao("A", "Sáng", 0.95), Sao("A", "Mờ", 0.2) };
        var dat = SkyLayout.Place(SkyLayout.Summarize(sao));
        Assert.False(dat.Single(d => d.Star.Topic == "Sáng").ShowLabel);
        Assert.True(dat.Single(d => d.Star.Topic == "Mờ").ShowLabel);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void KhongCoHaiNhanNaoDeNhau_KeCaKhiMoiSaoDeuMo(int soChom)
    {
        // Ca xấu nhất: mọi sao đều mờ (đều muốn in tên), tên dài, chòm đầy.
        var sao = Enumerable.Range(1, soChom)
            .SelectMany(c => Enumerable.Range(1, SkyLayout.MaxStarsPerConstellation)
                .Select(i => Sao($"Chòm {c}", $"Giao dịch thanh toán số {i} rất dài", 0.1)))
            .ToList();
        var dat = SkyLayout.Place(SkyLayout.Summarize(sao)).Where(d => d.ShowLabel).ToList();
        Assert.NotEmpty(dat);
        for (var i = 0; i < dat.Count; i++)
            for (var j = i + 1; j < dat.Count; j++)
            {
                var a = Khung(dat[i]); var b = Khung(dat[j]);
                Assert.False(a.L < b.R && b.L < a.R && a.T < b.B && b.T < a.B, $"{dat[i].ShortLabel} đè {dat[j].ShortLabel}");
            }
    }

    [Fact]
    public void ToaDoNamTrongKhung()
    {
        var sao = Enumerable.Range(1, 3).SelectMany(c => Chom($"C{c}", 8, 0.5)).ToList();
        foreach (var d in SkyLayout.Place(SkyLayout.Summarize(sao)))
        {
            Assert.InRange(d.X, 0, SkyLayout.Width);
            Assert.InRange(d.Y, SkyLayout.TopY, SkyLayout.BottomY);
        }
    }

    [Fact]
    public void CatTenDai_KhongCatDoiChuCoDau()
    {
        Assert.Equal("Giao dịch…", SkyLayout.Shorten("Giao dịch thanh toán", 10));
        Assert.Equal("Ngắn", SkyLayout.Shorten("Ngắn", 10));
        // Chuỗi dạng tổ hợp (e + dấu rời) vẫn được tính là một chữ.
        Assert.Equal("Kiểm…", SkyLayout.Shorten("Kiểm tra an toàn", 5));
    }

    private static (double L, double T, double R, double B) Khung(SkyLayout.Placed p)
    {
        var w = p.ShortLabel.Length * SkyLayout.CharWidth;
        return (p.X - w / 2, p.LabelY - SkyLayout.LabelHeight + 4, p.X + w / 2, p.LabelY + 4);
    }
}
