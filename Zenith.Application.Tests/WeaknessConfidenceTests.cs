using Xunit;
using Zenith.Application.Features.Analysis.Queries;

namespace Zenith.Application.Tests;

/// <summary>
/// 🆕 (2026-09-18, đợt 15) Khoá những HÀNH VI MỚI của báo cáo điểm yếu sau khi chuyển sang
/// ước lượng có khoảng tin cậy.
///
/// Mỗi test ở đây tương ứng với một lời nói sai mà bản cũ nói với người học.
/// </summary>
public class WeaknessConfidenceTests
{
    [Fact]
    public void SaiHaiCau_KHONG_bi_gan_nhan_RatYeu()
    {
        // Bản cũ: lọc "≥ 2 câu" rồi so tỉ lệ thô ⇒ in chữ đỏ "chủ đề đang RẤT YẾU (0%)".
        var attempts = TestData.Descending(
            TestData.Attempt(0, new[] { ("Mạng", 0, 2), ("Bảo mật", 2, 2) }));

        var report = GetWeaknessReportQueryHandler.BuildReport(attempts);

        Assert.DoesNotContain("VeryWeakTopic", report.PatternsDetected);
        var mang = report.TopicStats.Single(t => t.Topic == "Mạng");
        Assert.False(mang.IsConfident);
        Assert.Equal("Chưa rõ", mang.Level);
    }

    [Fact]
    public void SaiMuoiCau_ThiVAN_bi_gan_nhan_RatYeu()
    {
        var attempts = TestData.Descending(TestData.Attempt(0, "Mạng", 0, 10));
        var report = GetWeaknessReportQueryHandler.BuildReport(attempts);

        Assert.Contains("VeryWeakTopic", report.PatternsDetected);
        Assert.Equal("Yếu", report.TopicStats.Single().Level);
    }

    [Fact]
    public void DungMotNuaCauHaiPhuongAn_QuyVeGanKhongPhanTram()
    {
        // TestData dựng câu 2 phương án ⇒ đoán bừa trúng 50%. Đúng 5/10 nghĩa là KHÔNG BIẾT GÌ,
        // nhưng bản cũ hiện "50% — Cần ôn", nghe như đã nắm được một nửa.
        var attempts = TestData.Descending(TestData.Attempt(0, "Mạng", 5, 10));
        var report = GetWeaknessReportQueryHandler.BuildReport(attempts);

        var mang = report.TopicStats.Single();
        Assert.Equal(50d, mang.AccuracyPercent);          // tỉ lệ thô giữ nguyên để đối chiếu
        Assert.True(mang.AdjustedPercent < 10, $"sau khi trừ may rủi còn {mang.AdjustedPercent}%");
    }

    [Fact]
    public void ThuTuThoiGian_QuyetDinhKetQua_DuTiLeThoGiongHetNhau()
    {
        // Hai người có ĐÚNG cùng tỉ lệ thô 55%, chỉ khác ở chỗ ai tiến bộ, ai đi xuống.
        // Bản cũ trả về y hệt nhau cho cả hai — tức là hệ thống mù trước sự tiến bộ.
        var tienBo = GetWeaknessReportQueryHandler.BuildReport(TestData.Descending(
            TestData.Attempt(1, "Mạng", 9, 10),      // gần đây: tốt
            TestData.Attempt(30, "Mạng", 2, 10)));   // lâu rồi: kém

        var diXuong = GetWeaknessReportQueryHandler.BuildReport(TestData.Descending(
            TestData.Attempt(1, "Mạng", 2, 10),      // gần đây: kém
            TestData.Attempt(30, "Mạng", 9, 10)));   // lâu rồi: tốt

        var a = tienBo.TopicStats.Single();
        var b = diXuong.TopicStats.Single();

        Assert.Equal(55d, a.AccuracyPercent);
        Assert.Equal(55d, b.AccuracyPercent);        // tỉ lệ thô không phân biệt được hai người
        Assert.True(a.AdjustedPercent > b.AdjustedPercent,
            $"tiến bộ {a.AdjustedPercent}% phải cao hơn đi xuống {b.AdjustedPercent}%");
    }

    [Fact]
    public void ChiCoDuLieuRatCu_ThiKhongKetLuanGi()
    {
        var attempts = TestData.Descending(TestData.Attempt(90, "Mạng", 2, 10));
        var report = GetWeaknessReportQueryHandler.BuildReport(attempts);

        var mang = report.TopicStats.Single();
        Assert.False(mang.IsConfident);
        Assert.DoesNotContain("VeryWeakTopic", report.PatternsDetected);
        Assert.DoesNotContain("WeakTopic", report.PatternsDetected);
    }

    [Fact]
    public void BienTheTenChuDe_DuocGomLamMot()
    {
        // "Chuẩn hoá" và "Chuẩn hoá dữ liệu" là một chủ đề, do AI đặt tên khác nhau giữa hai lần.
        var attempts = TestData.Descending(
            TestData.Attempt(0, new[] { ("Chuẩn hoá", 2, 5) }),
            TestData.Attempt(1, new[] { ("Chuẩn hoá dữ liệu", 3, 5) }));

        var report = GetWeaknessReportQueryHandler.BuildReport(attempts);

        Assert.Single(report.TopicStats);
        Assert.Equal(10, report.TopicStats[0].TotalQuestions);
    }

    [Fact]
    public void HaiChuDeKhacNhau_KHONG_biGomNham()
    {
        var attempts = TestData.Descending(
            TestData.Attempt(0, new[] { ("Khoá chính", 2, 5), ("Khoá ngoại", 3, 5) }));

        var report = GetWeaknessReportQueryHandler.BuildReport(attempts);
        Assert.Equal(2, report.TopicStats.Count);
    }

    [Fact]
    public void MoiChuDeDeuCoKhoangTinCayHopLe()
    {
        var attempts = TestData.Descending(
            TestData.Attempt(0, new[] { ("Mạng", 3, 10), ("Bảo mật", 8, 10) }));

        var report = GetWeaknessReportQueryHandler.BuildReport(attempts);

        Assert.All(report.TopicStats, t =>
        {
            Assert.InRange(t.LowerBound, 0, 100);
            Assert.InRange(t.UpperBound, 0, 100);
            Assert.True(t.LowerBound <= t.UpperBound);
            Assert.True(t.EffectiveCount > 0);
            Assert.False(string.IsNullOrWhiteSpace(t.RangeText));
        });
    }

    [Fact]
    public void XuHuongDiem_KhongBatViChenhLechMotDiem()
    {
        // Trung bình 3 bài đi từ 84 xuống 83 từng đủ để hệ thống tuyên bố "điểm đang giảm"
        // và cộng 15 điểm rủi ro. Đó là nhiễu, không phải xu hướng.
        var attempts = TestData.Descending(
            TestData.Attempt(0, "Mạng", 8, 10),
            TestData.Attempt(1, "Mạng", 8, 10),
            TestData.Attempt(2, "Mạng", 8, 10),
            TestData.Attempt(3, "Mạng", 8, 10),
            TestData.Attempt(4, "Mạng", 8, 10),
            TestData.Attempt(5, "Mạng", 9, 10));

        var report = GetWeaknessReportQueryHandler.BuildReport(attempts);
        Assert.DoesNotContain("DetectScoreTrend", report.PatternsDetected);
    }
}
