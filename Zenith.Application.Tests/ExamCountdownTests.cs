using Xunit;
using Zenith.Application.Features.Reminders;

namespace Zenith.Application.Tests;

/// <summary>
/// 🆕 (2026-09-15, đợt 14) Kiểm lịch ôn ngược từ ngày thi.
///
/// Trọng tâm không phải "có sinh ra buổi nào không" mà là ba tính chất dễ hỏng nhất khi ai đó
/// sửa thuật toán về sau: buổi cuối luôn DÍNH SÁT ngày thi, không buổi nào rơi vào quá khứ, và
/// số buổi không bao giờ vượt số chỗ trống trong hộp lời nhắc.
/// </summary>
public class ExamCountdownTests
{
    private static readonly DateTime BayGio = new(2026, 9, 15, 9, 0, 0);   // 09:00 sáng 15/09

    // 🔧 (2026-09-28, đợt 18) WeakTopic thêm UpperBound + IsConfident.
    //
    // Hàm phụ đặt cận trên bằng chính tỉ lệ — nhờ vậy mọi ca test cũ giữ NGUYÊN ý nghĩa: chúng
    // kiểm chuyện xếp lịch, không kiểm chuyện đủ chứng cứ.
    //
    // 🔧 (2026-09-28) duChungCu suy ra từ SỐ CÂU, không mặc định true cứng: với dữ liệu thật
    // MasteryEstimate đặt IsConfident = false khi chỉ có 1 câu. Đặt true cứng làm ca
    // ChuDeChiCoMotCauKhongTinhLaYeu thất bại — chủ đề 1 câu lọt qua cổng chứng cứ.
    private static PlanSuggester.WeakTopic T(string ten, double pct, int tong = 10,
        double? canTren = null, bool? duChungCu = null)
        => new(ten, pct, tong, canTren ?? pct, duChungCu ?? tong >= 2);

    private static readonly List<PlanSuggester.WeakTopic> BaChuDe = new()
    {
        T("Chuẩn hoá", 40), T("Khoá ngoại", 55), T("Truy vấn con", 65)
    };

    [Fact]
    public void NgayThiDaQua_BaoLoi_KhongXepBuoiNao()
    {
        var kh = ExamCountdown.Build(new DateTime(2026, 9, 10), BayGio, BaChuDe, 0, null, 20, 0);
        Assert.Empty(kh.Sessions);
        Assert.NotEmpty(kh.Problems);
    }

    [Fact]
    public void ThiHomNay_KhongXepLich()
    {
        var kh = ExamCountdown.Build(new DateTime(2026, 9, 15), BayGio, BaChuDe, 0, null, 20, 0);
        Assert.Empty(kh.Sessions);
        Assert.Equal(0, kh.DaysLeft);
    }

    [Fact]
    public void HopThuNhacDay_TuChoiXepLich()
    {
        var kh = ExamCountdown.Build(new DateTime(2026, 10, 1), BayGio, BaChuDe, 5, null, 20,
            ReminderRules.MaxActivePerUser);
        Assert.Empty(kh.Sessions);
        Assert.Contains(kh.Problems, p => p.Contains("lời nhắc"));
    }

    [Fact]
    public void BuoiCuoiCungLuonLaNgayTruocNgayThi()
    {
        var ngayThi = new DateTime(2026, 9, 30);
        var kh = ExamCountdown.Build(ngayThi, BayGio, BaChuDe, 3, null, 20, 0);

        var cuoi = kh.Sessions[^1];
        Assert.Equal(ngayThi.AddDays(-1).Date, cuoi.WhenLocal.Date);
        Assert.Equal("Chốt", cuoi.Phase);
    }

    [Fact]
    public void KhongBuoiNaoRoiVaoQuaKhu()
    {
        // Ngày thi kề ngay mai, mà giờ học mặc định (20:00) của HÔM NAY thì vẫn còn ở tương lai.
        var kh = ExamCountdown.Build(new DateTime(2026, 9, 16), BayGio, BaChuDe, 0, null, 20, 0);
        Assert.All(kh.Sessions, b => Assert.True(b.WhenLocal > BayGio));
    }

    [Fact]
    public void GioHocDaTroiQua_ThiBuoiCuaHomNayBiBo()
    {
        // 21:00 rồi mà giờ học là 20:00 ⇒ buổi của hôm nay phải bị loại, không được đẩy sang mai
        // (đẩy sang mai sẽ chèn lên buổi của ngày mai và làm lệch cả lịch).
        var toi = new DateTime(2026, 9, 15, 21, 0, 0);
        var kh = ExamCountdown.Build(new DateTime(2026, 9, 25), toi, BaChuDe, 0, null, 20, 0);
        Assert.All(kh.Sessions, b => Assert.True(b.WhenLocal > toi));
        Assert.DoesNotContain(kh.Sessions, b => b.WhenLocal.Date == toi.Date);
    }

    [Fact]
    public void ChuDeYeuNhatDuocXepTruoc()
    {
        var kh = ExamCountdown.Build(new DateTime(2026, 9, 25), BayGio, BaChuDe, 0, null, 20, 0);
        var hoc = kh.Sessions.Where(b => b.Phase == "Học").ToList();
        Assert.Contains("Chuẩn hoá", hoc[0].Title);
    }

    [Fact]
    public void DuNgay_ThiChuDeDuocLapLai()
    {
        // 3 chủ đề, còn nhiều ngày ⇒ phải có ít nhất một buổi "Ôn lại:".
        var kh = ExamCountdown.Build(new DateTime(2026, 9, 29), BayGio, BaChuDe, 0, null, 20, 0);
        Assert.Contains(kh.Sessions, b => b.Phase == "Lặp lại" && b.Title.StartsWith("Ôn lại:"));
    }

    [Fact]
    public void KhongVuotSoChoConLaiTrongHopNhac()
    {
        var conCho = 3;
        var kh = ExamCountdown.Build(new DateTime(2026, 11, 1), BayGio, BaChuDe, 9, null, 20,
            ReminderRules.MaxActivePerUser - conCho);
        Assert.True(kh.Sessions.Count <= conCho);
    }

    [Fact]
    public void ChiCon1Cho_ThiBuoiDuocGiuPhaiLaBuoiTongON()
    {
        // 🔧 Ca hồi quy: bản đầu dựng chặng chốt mà KHÔNG kẹp theo trần, nên người còn đúng một
        // chỗ trống nhận hai buổi; buổi quét thẻ lưu được còn buổi TỔNG ÔN bị luật từ chối —
        // mất đúng buổi quan trọng nhất, và mất một cách im lặng.
        var kh = ExamCountdown.Build(new DateTime(2026, 10, 20), BayGio, BaChuDe, 9, null, 20,
            ReminderRules.MaxActivePerUser - 1);
        Assert.Single(kh.Sessions);
        Assert.Equal("Tổng ôn trước ngày thi", kh.Sessions[0].Title);
    }

    [Fact]
    public void ChiCon2Cho_ThiDuGiuCaHaiBuoiChot()
    {
        var kh = ExamCountdown.Build(new DateTime(2026, 10, 20), BayGio, BaChuDe, 9, null, 20,
            ReminderRules.MaxActivePerUser - 2);
        Assert.Equal(2, kh.Sessions.Count);
        Assert.All(kh.Sessions, b => Assert.Equal("Chốt", b.Phase));
    }

    [Fact]
    public void KhongVuotTranMaxSessions()
    {
        var kh = ExamCountdown.Build(new DateTime(2026, 11, 1), BayGio, BaChuDe, 9, null, 20, 0);
        Assert.True(kh.Sessions.Count <= ExamCountdown.MaxSessions);
    }

    [Fact]
    public void ThiQuaXa_VanXepDuocNhungCoCanhBao()
    {
        var kh = ExamCountdown.Build(BayGio.Date.AddDays(120), BayGio, BaChuDe, 0, null, 20, 0);
        Assert.NotEmpty(kh.Sessions);
        Assert.Contains(kh.Problems, p => p.Contains("khá xa"));
    }

    [Fact]
    public void ChuaCoDiemYeu_XepLuyenDeVaNoiRoLyDo()
    {
        var kh = ExamCountdown.Build(new DateTime(2026, 9, 25), BayGio, new List<PlanSuggester.WeakTopic>(),
            0, "/quiz/take/abc", 20, 0);
        Assert.NotEmpty(kh.Sessions);
        Assert.All(kh.Sessions, b => Assert.Equal("quiz", b.Kind));
        Assert.Contains(kh.Problems, p => p.Contains("Chưa đủ dữ liệu"));
    }

    [Fact]
    public void ChuDeChiCoMotCauKhongTinhLaYeu()
    {
        // 0% nhưng chỉ trên 1 câu ⇒ không đủ bằng chứng, phải rơi vào nhánh "chưa đủ dữ liệu".
        var kh = ExamCountdown.Build(new DateTime(2026, 9, 25), BayGio,
            new[] { T("Ngẫu nhiên", 0, 1) }, 0, null, 20, 0);
        Assert.Contains(kh.Problems, p => p.Contains("Chưa đủ dữ liệu"));
    }

    [Fact]
    public void CoTheDenHan_ThiCoBuoiQuetThe()
    {
        var kh = ExamCountdown.Build(new DateTime(2026, 9, 25), BayGio, BaChuDe, 12, null, 20, 0);
        Assert.Contains(kh.Sessions, b => b.Kind == "flashcards" && b.Title.Contains("12"));
    }

    [Fact]
    public void KhongCoTheDenHan_ThiKhongCoBuoiQuetThe()
    {
        var kh = ExamCountdown.Build(new DateTime(2026, 9, 25), BayGio, BaChuDe, 0, null, 20, 0);
        Assert.DoesNotContain(kh.Sessions, b => b.Kind == "flashcards");
    }

    [Fact]
    public void GioHocRieng_DuocTonTrong()
    {
        var kh = ExamCountdown.Build(new DateTime(2026, 9, 25), BayGio, BaChuDe, 0, null, 6, 0);
        Assert.All(kh.Sessions, b => Assert.Equal(6, b.WhenLocal.Hour));
    }

    [Fact]
    public void MoiUrlDeuLaDuongDanNoiBoAnToan()
    {
        var kh = ExamCountdown.Build(new DateTime(2026, 9, 25), BayGio, BaChuDe, 5, "/quiz/take/abc", 20, 0);
        Assert.All(kh.Sessions, b => Assert.True(ReminderRules.IsSafeLocalUrl(b.Url)));
    }

    [Fact]
    public void MoiKindDeuNamTrongDanhSachHopLe()
    {
        var kh = ExamCountdown.Build(new DateTime(2026, 9, 25), BayGio, BaChuDe, 5, null, 20, 0);
        Assert.All(kh.Sessions, b => Assert.Contains(b.Kind, ReminderRules.Kinds));
    }

    [Fact]
    public void LichSapXepTangDanTheoThoiGian()
    {
        var kh = ExamCountdown.Build(new DateTime(2026, 10, 5), BayGio, BaChuDe, 4, null, 20, 0);
        var ds = kh.Sessions.Select(b => b.WhenLocal).ToList();
        Assert.Equal(ds.OrderBy(x => x).ToList(), ds);
    }

    [Fact]
    public void TieuDeKhongTrungNhau_VeCungMotNgay()
    {
        // Trùng tiêu đề trong cùng một lịch sẽ tạo hai lời nhắc y hệt nhau — người dùng không
        // phân biệt được và sẽ coi cả tính năng là hỏng.
        var kh = ExamCountdown.Build(new DateTime(2026, 10, 5), BayGio, BaChuDe, 4, null, 20, 0);
        var theoNgay = kh.Sessions.GroupBy(b => (b.WhenLocal.Date, b.Title));
        Assert.All(theoNgay, g => Assert.Single(g));
    }
}
