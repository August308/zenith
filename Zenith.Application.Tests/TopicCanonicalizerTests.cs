using Xunit;
using Zenith.Application.Features.Analysis;

namespace Zenith.Application.Tests;

/// <summary>
/// 🆕 (2026-09-18, đợt 15) Kiểm bộ gom tên chủ đề.
///
/// Đây là lỗi âm thầm nhất trong cả phần phân tích: chủ đề vỡ vụn không chỉ làm loãng dữ liệu
/// mà còn KÉO LỆCH kết luận, vì báo cáo luôn lấy chủ đề điểm thấp nhất làm "yếu nhất".
/// </summary>
public class TopicCanonicalizerTests
{
    [Fact]
    public void KhoangTrangThua_KhongTaoRaChuDeMoi()
        => Assert.Equal(TopicCanonicalizer.Key("Giao thức  TCP"), TopicCanonicalizer.Key("Giao thức TCP"));

    [Fact]
    public void HoaThuong_KhongTaoRaChuDeMoi()
        => Assert.Equal(TopicCanonicalizer.Key("CHUẨN HOÁ"), TopicCanonicalizer.Key("chuẩn hoá"));

    [Fact]
    public void ChuoiRong_VeNhanMacDinh()
    {
        Assert.Equal(TopicCanonicalizer.Key("Chung"), TopicCanonicalizer.Key(null));
        Assert.Equal(TopicCanonicalizer.Key("Chung"), TopicCanonicalizer.Key("   "));
    }

    [Fact]
    public void NhanConNamTronTrongNhanDai_ThiLaMotChuDe()
        => Assert.True(TopicCanonicalizer.SameTopic("Chuẩn hoá", "Chuẩn hoá dữ liệu"));

    [Fact]
    public void HaiChuDeKHACNhau_ThiKhongBiGop()
    {
        Assert.False(TopicCanonicalizer.SameTopic("Chuẩn hoá dữ liệu", "Giao dịch và khoá"));
        Assert.False(TopicCanonicalizer.SameTopic("Chỉ mục", "Truy vấn lồng nhau"));
    }

    [Fact]
    public void HaiKhaiNiemChungMotTuChungChung_KHONG_biGopNham()
    {
        // 🔑 Ca hồi quy: chỉ xét tỉ lệ trùng token thì "Khoá chính" và "Khoá ngoại" (chung đúng
        // từ "khoá", tỉ lệ 0.5) sẽ bị gộp thành một chủ đề — xoá mất đúng thứ người học cần phân
        // biệt. Gộp nhầm tệ hơn không gộp.
        Assert.False(TopicCanonicalizer.SameTopic("Khoá chính", "Khoá ngoại"));
        Assert.False(TopicCanonicalizer.SameTopic("Truy vấn con", "Truy vấn gộp"));
    }

    [Fact]
    public void ChungTuHaiTokenTroLen_ThiVanGop()
        => Assert.True(TopicCanonicalizer.SameTopic("Chuẩn hoá dữ liệu", "Chuẩn hoá bảng dữ liệu"));

    [Fact]
    public void BangTra_GopCacBienTheVeMotNhan()
    {
        var map = TopicCanonicalizer.BuildMap(new[]
        {
            "Chuẩn hoá dữ liệu", "Chuẩn hoá dữ liệu", "Chuẩn hoá",
            "chuẩn hoá  dữ liệu", "Giao dịch"
        });

        var nhan = TopicCanonicalizer.Canonical(map, "Chuẩn hoá");
        Assert.Equal(nhan, TopicCanonicalizer.Canonical(map, "Chuẩn hoá dữ liệu"));
        Assert.Equal(nhan, TopicCanonicalizer.Canonical(map, "chuẩn hoá  dữ liệu"));
        Assert.NotEqual(nhan, TopicCanonicalizer.Canonical(map, "Giao dịch"));
    }

    [Fact]
    public void NhanHienThi_LaBienTheXuatHienNhieuNhat()
    {
        var map = TopicCanonicalizer.BuildMap(new[]
        {
            "Chuẩn hoá dữ liệu", "Chuẩn hoá dữ liệu", "Chuẩn hoá dữ liệu", "Chuẩn hoá"
        });
        Assert.Equal("Chuẩn hoá dữ liệu", TopicCanonicalizer.Canonical(map, "Chuẩn hoá"));
    }

    [Fact]
    public void KetQuaTaiLapDuoc_DuThuTuDauVaoKhacNhau()
    {
        var a = new[] { "Chuẩn hoá", "Chuẩn hoá dữ liệu", "Chuẩn hoá dữ liệu", "Chỉ mục" };
        var b = new[] { "Chỉ mục", "Chuẩn hoá dữ liệu", "Chuẩn hoá", "Chuẩn hoá dữ liệu" };
        var m1 = TopicCanonicalizer.BuildMap(a);
        var m2 = TopicCanonicalizer.BuildMap(b);
        foreach (var k in a.Distinct())
            Assert.Equal(TopicCanonicalizer.Canonical(m1, k), TopicCanonicalizer.Canonical(m2, k));
    }

    [Fact]
    public void NhanLaChuoiRong_VeNhomChung()
    {
        var map = TopicCanonicalizer.BuildMap(new string?[] { null, "  ", "Chung" });
        Assert.Equal("Chung", TopicCanonicalizer.Canonical(map, null));
        Assert.Equal("Chung", TopicCanonicalizer.Canonical(map, "Chung"));
    }

    [Fact]
    public void NhanChuaCoTrongBang_VanTraVeChinhNo()
        => Assert.Equal("Điều gì đó mới", TopicCanonicalizer.Canonical(new Dictionary<string, string>(), " Điều gì đó mới "));

    [Fact]
    public void DanhSachRong_KhongNem()
    {
        Assert.Empty(TopicCanonicalizer.BuildMap(null));
        Assert.Empty(TopicCanonicalizer.BuildMap(Array.Empty<string>()));
    }
}
