using Xunit;
using Zenith.Application.Features.Analysis;

namespace Zenith.Application.Tests;

/// <summary>
/// 🆕 (2026-09-11) Test cho hai luật chống "cày" điểm/XP của lượt nộp bài.
///
/// Cả hai lỗi đều không hiện ra khi dùng bình thường — chỉ lộ khi có người CỐ Ý nộp thiếu câu
/// hoặc nộp lại. Vì thế mỗi test dưới đây mô tả đúng một kịch bản lạm dụng cụ thể, để lỡ ai sửa
/// luật mà mở lại lỗ hổng thì test đỏ ngay và tên test nói luôn lỗ hổng nào.
/// </summary>
public class AttemptScoringXpTests
{
    [Fact]
    public void MauSo_BaiThichUngNopThieu_VanChiaChoSoCauPhaiLam()
    {
        // Bài thích ứng 10 câu, kho 15, chỉ nộp 1 câu ⇒ mẫu số phải là 10, không phải 1.
        Assert.Equal(10, AttemptScoring.ScoreDenominator(true, gradedCount: 1, adaptiveLength: 10, poolSize: 15));
    }

    [Fact]
    public void MauSo_BaiThichUngNopDu_KhongDoi()
    {
        Assert.Equal(10, AttemptScoring.ScoreDenominator(true, 10, 10, 15));
    }

    [Fact]
    public void MauSo_AdaptiveLengthVuotKho_BiChanBoiKho()
    {
        // Dữ liệu cũ có thể có AdaptiveLength > số câu; mẫu số không được lớn hơn số câu tồn tại,
        // nếu không người làm đúng hết cũng không bao giờ đạt 100.
        Assert.Equal(6, AttemptScoring.ScoreDenominator(true, 6, 10, 6));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(5)]
    public void MauSo_BaiThuong_LaSoCauDuocCham(int soCau)
    {
        Assert.Equal(soCau, AttemptScoring.ScoreDenominator(false, soCau, 0, 20));
    }

    [Fact]
    public void MauSo_BaiThichUngKhongCoDoDai_GiuHanhViCu()
    {
        // AdaptiveLength = 0 là quiz tạo trước khi có cột này — không có con số nào để ép.
        Assert.Equal(3, AttemptScoring.ScoreDenominator(true, 3, 0, 15));
    }

    [Theory]
    [InlineData(100, 50)]
    [InlineData(80, 50)]
    [InlineData(79, 30)]
    [InlineData(60, 30)]
    [InlineData(59, 10)]
    [InlineData(0, 10)]
    public void Xp_LuotDau_TheoBacDiem(int diem, int mongDoi)
    {
        Assert.Equal(mongDoi, AttemptScoring.XpForAttempt(diem, isFirstAttempt: true, doubleXp: false));
    }

    [Fact]
    public void Xp_LuotDauThuThachTruoc12h_NhanDoi()
    {
        Assert.Equal(100, AttemptScoring.XpForAttempt(90, true, true));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Xp_NopLai_KhongDuocGi_KeCaKhiCoCoNhanDoi(bool nhanDoi)
    {
        // Kịch bản cày: xem đáp án ở trang kết quả rồi nộp lại cùng quiz với điểm 100.
        Assert.Equal(0, AttemptScoring.XpForAttempt(100, isFirstAttempt: false, doubleXp: nhanDoi));
    }
}
