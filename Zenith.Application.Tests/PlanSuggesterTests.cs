using Xunit;
using Zenith.Application.Features.Reminders;

namespace Zenith.Application.Tests;

/// <summary>🆕 (2026-09-13, đợt 12) Gợi ý lịch ôn — hàm thuần, giờ truyền vào.</summary>
public class PlanSuggesterTests
{
    private static readonly DateTime TruaVn = new(2026, 9, 13, 12, 0, 0);
    // 🔧 (2026-09-28, đợt 18) WeakTopic thêm UpperBound + IsConfident — xem PlanSuggester.
    // Mặc định: cận trên bằng chính tỉ lệ, để các ca cũ giữ nguyên ý nghĩa.
    //
    // 🔧 (2026-09-28) duChungCu KHÔNG mặc định true cứng. Với dữ liệu thật, MasteryEstimate đặt
    // IsConfident = false khi chỉ có 1 câu; mặc định true làm ca "chủ đề 1 câu" (BoChuDeChiCoMotCau)
    // thất bại vì chủ đề 1 câu lại lọt qua cổng chứng cứ. Triệu chứng nếu đặt sai: gợi ý ôn tập
    // kết luận "yếu" chỉ từ 1 câu sai.
    private static PlanSuggester.WeakTopic T(string ten, double pt, int soCau = 5,
        double? canTren = null, bool? duChungCu = null)
        => new(ten, pt, soCau, canTren ?? pt, duChungCu ?? soCau >= 2);

    [Fact]
    public void CoTheDenHan_DeNghiOnTheVaoKhungGioQuenThuoc()
    {
        var ds = PlanSuggester.Build(12, null, 19, TruaVn, 0);
        Assert.Single(ds);
        Assert.Equal("flashcards", ds[0].Kind);
        Assert.Contains("12 thẻ", ds[0].Title);
        Assert.Equal(new DateTime(2026, 9, 13, 19, 0, 0), ds[0].WhenLocal);
        Assert.Equal(1, ds[0].Repeat);   // ôn thẻ là việc hằng ngày
    }

    [Fact]
    public void GioDaTroiQua_DaySangNgayMai()
    {
        var toi = new DateTime(2026, 9, 13, 21, 30, 0);
        var ds = PlanSuggester.Build(3, null, 19, toi, 0);
        Assert.Equal(new DateTime(2026, 9, 14, 19, 0, 0), ds[0].WhenLocal);
    }

    [Fact]
    public void SatGio_VanDaySangNgayMai_KhongReoNgayLucVuaBam()
    {
        var satGio = new DateTime(2026, 9, 13, 18, 55, 0);
        var ds = PlanSuggester.Build(3, null, 19, satGio, 0);
        Assert.Equal(14, ds[0].WhenLocal.Day);
    }

    [Fact]
    public void KhongBietKhungGio_DungMacDinh20h()
        => Assert.Equal(PlanSuggester.DefaultHour, PlanSuggester.Build(1, null, null, TruaVn, 0)[0].WhenLocal.Hour);

    [Fact]
    public void ChuDeYeu_YeuNhatTruoc_VaGianRaTungNgay()
    {
        var ds = PlanSuggester.Build(0, new[] { T("A", 60), T("B", 20), T("C", 90) }, 19, TruaVn, 0);
        Assert.Equal(2, ds.Count);
        Assert.Contains("B", ds[0].Title);
        Assert.Contains("A", ds[1].Title);
        Assert.Equal(14, ds[0].WhenLocal.Day);
        Assert.Equal(15, ds[1].WhenLocal.Day);
    }

    [Fact]
    public void BoChuDeChiCoMotCau()
        => Assert.Empty(PlanSuggester.Build(0, new[] { T("A", 0, 1) }, 19, TruaVn, 5));

    [Fact]
    public void ToiDaBaDeNghi()
        => Assert.Equal(PlanSuggester.MaxSuggestions,
            PlanSuggester.Build(5, new[] { T("A", 10), T("B", 20), T("C", 30), T("D", 40) }, 19, TruaVn, 0).Count);

    [Fact]
    public void LichDaDay_KhongDeNghiGi()
        => Assert.Empty(PlanSuggester.Build(9, new[] { T("A", 10) }, 19, TruaVn, ReminderRules.MaxActivePerUser));

    [Fact]
    public void KhongTrungVoiLichDaCo()
    {
        var ds = PlanSuggester.Build(4, null, 19, TruaVn, 1, new[] { "Ôn 4 thẻ đến hạn" });
        Assert.Empty(ds);
    }

    [Fact]
    public void KhongCoViecGi_VaChuaCoLichNao_ThiDeNghiBuoiGiuNhip()
    {
        var ds = PlanSuggester.Build(0, null, null, TruaVn, 0);
        Assert.Single(ds);
        Assert.Equal(2, ds[0].Repeat);   // hằng tuần
    }

    [Fact]
    public void KhongCoViecGi_NhungDaCoLich_ThiIm()
        => Assert.Empty(PlanSuggester.Build(0, null, null, TruaVn, 2));

    // ── 🔧 (2026-09-28, đợt 18) Kết luận "yếu" theo CẬN TRÊN + IsConfident ───

    [Fact]
    public void ChungCuMongThiKhongDeNghiOnChuDeDo()
    {
        // Sinh viên trả lời 2 câu Đúng/Sai, sai cả hai ⇒ tỉ lệ 0%. Trang Phân tích hiện
        // "Chưa rõ" (xám). Trước đợt 18, lịch ôn lại nhắc "Bạn mới đúng 0% ở chủ đề này" —
        // hai màn hình khuyên hai chuyện khác nhau về cùng một người.
        var mong = new List<PlanSuggester.WeakTopic> { T("Khoá ngoại", 0, soCau: 2, canTren: 65, duChungCu: false) };

        Assert.Empty(PlanSuggester.Build(0, mong, null, TruaVn, 2));
    }

    [Fact]
    public void CanTrenVuotNguongThiKhongCoiLaYeu_DuTiLeThap()
    {
        // Tỉ lệ đang thấp nhưng khoảng tin cậy còn rộng tới trên ngưỡng: đến ước lượng lạc quan
        // nhất cũng chưa kết luận được là yếu, nên chưa nhắc.
        var rong = new List<PlanSuggester.WeakTopic> { T("Chỉ mục", 45, soCau: 6, canTren: 82) };

        Assert.Empty(PlanSuggester.Build(0, rong, null, TruaVn, 2));
    }

    [Fact]
    public void DuChungCuVaCanTrenDuoiNguong_ThiCoDeNghi()
    {
        var chac = new List<PlanSuggester.WeakTopic> { T("Chuẩn hoá", 38, soCau: 30, canTren: 52) };

        var ds = PlanSuggester.Build(0, chac, null, TruaVn, 2);

        Assert.NotEmpty(ds);
        // Và câu chữ KHÔNG được nói "đúng 38% câu hỏi" — con số đã trừ may rủi.
        Assert.All(ds, g => Assert.DoesNotContain("mới đúng", g.Reason));
    }
}
