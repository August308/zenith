using Xunit;
using Zenith.Application.Features.Analysis;

namespace Zenith.Application.Tests;

/// <summary>
/// 🆕 (2026-09-18, đợt 15) Kiểm ước lượng thành thạo có khoảng tin cậy.
///
/// Mỗi test ở đây tương ứng với MỘT lời nói dối mà bản cũ đang nói với người học. Đọc tên test
/// là biết bản cũ sai ở đâu.
/// </summary>
public class MasteryEstimateTests
{
    private static MasteryEstimate.Response R(bool dung, double ngayTruoc = 0, double mayRui = 0.25)
        => new(dung, ngayTruoc, mayRui);

    private static List<MasteryEstimate.Response> Nhieu(int soDung, int tong, double ngay = 0, double may = 0.25)
        => Enumerable.Range(0, tong).Select(i => R(i < soDung, ngay, may)).ToList();

    [Fact]
    public void KhongCoDuLieu_ThiKhoangLaToanBoMien()
    {
        var e = MasteryEstimate.For(null);
        Assert.Equal(0, e.Count);
        Assert.Equal(0, e.Lower);
        Assert.Equal(100, e.Upper);
        Assert.False(MasteryEstimate.IsBelow(e, 40));   // không có dữ liệu ⇒ không kết luận gì
    }

    [Fact]
    public void SaiHaiCau_KHONG_duocGoiLaRatYeu()
    {
        // 🔑 Ca quan trọng nhất của cả lớp này. Bản cũ in chữ đỏ "rất yếu (0%)" từ đúng hai câu.
        var e = MasteryEstimate.For(Nhieu(0, 2));
        Assert.Equal(0, e.Raw);
        Assert.True(e.Upper > 40, $"cận trên {e.Upper} — vẫn còn khả năng người học không hề yếu");
        Assert.False(MasteryEstimate.IsBelow(e, 40));
    }

    [Fact]
    public void SaiMuoiCau_ThiMoiKetLuanLaYeu()
    {
        var e = MasteryEstimate.For(Nhieu(0, 10));
        Assert.True(e.Upper < 40);
        Assert.True(MasteryEstimate.IsBelow(e, 40));
    }

    [Fact]
    public void TungDongXuOCauDungSai_QuyVeGanKhongPhanTram()
    {
        // Đúng 50% trên câu Đúng/Sai = không biết gì. Bản cũ tô XANH "Tốt" cho ca này.
        var rs = Enumerable.Range(0, 20).Select(i => R(i % 2 == 0, 0, 0.5)).ToList();
        var e = MasteryEstimate.For(rs);
        Assert.Equal(50, e.Raw);
        Assert.True(e.Adjusted < 10, $"sau khi trừ may rủi còn {e.Adjusted}%");
    }

    [Fact]
    public void TruMayRui_LamGiamDiemSoVoiCauTracNghiem()
    {
        var e = MasteryEstimate.For(Nhieu(30, 50));
        Assert.Equal(60, e.Raw);
        Assert.True(e.Adjusted < e.Raw);
        Assert.InRange(e.Adjusted, 40, 55);
    }

    [Fact]
    public void CauTuLuan_KhongBiTruMayRui()
    {
        var e = MasteryEstimate.For(Nhieu(30, 50, may: 0));
        Assert.Equal(e.Raw, e.Adjusted);
    }

    [Fact]
    public void TienBoGanDay_DuocNHINTHAY()
    {
        // Tháng trước 2/10, tuần này 9/10. Tỉ lệ thô nói 55% "cần ôn"; có trọng số phải cao hơn hẳn.
        var cu = Nhieu(2, 10, ngay: 30);
        var moi = Nhieu(9, 10, ngay: 3);
        var e = MasteryEstimate.For(cu.Concat(moi).ToList());
        Assert.Equal(55, e.Raw);
        Assert.True(e.Adjusted > e.Raw + 5, $"thô {e.Raw} vs có trọng số {e.Adjusted}");
    }

    [Fact]
    public void ChiCoDuLieuCu_ThiHeThongNoiKhongBIET_ChuKhongNoiBanYeu()
    {
        // 2/10 nhưng từ 60 ngày trước. Kết luận đúng là "không còn biết", không phải "bạn yếu".
        var e = MasteryEstimate.For(Nhieu(2, 10, ngay: 60));
        Assert.True(e.EffectiveCount < 2, $"cỡ mẫu hiệu dụng {e.EffectiveCount} phải co lại mạnh");
        Assert.False(MasteryEstimate.IsBelow(e, 40));
        Assert.False(e.IsConfident);
    }

    [Fact]
    public void CangNhieuDuLieuTuoi_KhoangCangHep()
    {
        var it = MasteryEstimate.For(Nhieu(3, 5));
        var nhieu = MasteryEstimate.For(Nhieu(30, 50));
        Assert.True(nhieu.Width < it.Width);
    }

    [Fact]
    public void KhoangLuonNamTrong0_100_VaCanDuoiKhongVuotCanTren()
    {
        foreach (var (dung, tong) in new[] { (0, 1), (1, 1), (5, 10), (10, 10), (0, 30), (30, 30) })
        {
            var e = MasteryEstimate.For(Nhieu(dung, tong));
            Assert.InRange(e.Lower, 0, 100);
            Assert.InRange(e.Upper, 0, 100);
            Assert.True(e.Lower <= e.Upper);
            Assert.InRange(e.Adjusted, 0, 100);
        }
    }

    [Fact]
    public void TrongSoGiamDanTheoThoiGian()
    {
        Assert.Equal(1.0, MasteryEstimate.Weight(0), 6);
        Assert.Equal(0.5, MasteryEstimate.Weight(MasteryEstimate.HalfLifeDays), 6);
        Assert.True(MasteryEstimate.Weight(60) < MasteryEstimate.Weight(30));
        Assert.Equal(1.0, MasteryEstimate.Weight(-5), 6);   // ngày âm coi như hôm nay
    }

    [Fact]
    public void Wilson_KhongCoMau_ThiTraVeToanMien()
    {
        var (lo, hi) = MasteryEstimate.Wilson(0, 0);
        Assert.Equal(0, lo);
        Assert.Equal(1, hi);
    }

    [Fact]
    public void XacSuatDoanTrungTheoSoPhuongAn()
    {
        Assert.Equal(0.25, MasteryEstimate.ChanceFromOptionCount(4));
        Assert.Equal(0.5, MasteryEstimate.ChanceFromOptionCount(2));
        Assert.Equal(0, MasteryEstimate.ChanceFromOptionCount(0));
        Assert.Equal(0, MasteryEstimate.ChanceFromOptionCount(1));
    }

    [Fact]
    public void NhanDoTinCay_PhanBietDuLieuMongVaDayDu()
    {
        Assert.Equal("chưa có dữ liệu", MasteryEstimate.ConfidenceLabel(MasteryEstimate.For(null)));
        Assert.Equal("dữ liệu còn mỏng", MasteryEstimate.ConfidenceLabel(MasteryEstimate.For(Nhieu(0, 2))));
        Assert.NotEqual("dữ liệu còn mỏng", MasteryEstimate.ConfidenceLabel(MasteryEstimate.For(Nhieu(30, 50))));
    }
}
