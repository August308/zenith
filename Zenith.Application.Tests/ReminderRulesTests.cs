using Xunit;
using Zenith.Application.Common;
using Zenith.Application.Features.Notifications;
using Zenith.Application.Features.Reminders;

namespace Zenith.Application.Tests;

/// <summary>
/// 🆕 (2026-09-11, đợt 9) Test cho lịch học. Trọng tâm là phép lặp — lỗi ở đó không thấy khi
/// thử một lần, chỉ lộ ra sau vài ngày lịch trôi giờ hoặc réo bù hàng loạt.
/// </summary>
public class ReminderRulesTests
{
    private static readonly DateTime Now = new(2026, 9, 11, 13, 0, 0, DateTimeKind.Utc);   // 20:00 giờ VN
    private static DateTime VN(DateTime utc) => utc.AddHours(7);

    [Fact]
    public void LapHangNgay_HocTre_VanGiuDungGioCu()
    {
        // Lịch 20:00 hằng ngày, hôm nay học trễ lúc 21:30 ⇒ lần sau vẫn 20:00 mai, không trôi thành 21:30.
        var hen = Now;
        var ke = ReminderRules.NextOccurrence(hen, (int)ReminderRules.Repeat.Daily, Now.AddMinutes(90));
        Assert.Equal(Now.AddDays(1), ke);
    }

    [Fact]
    public void LapHangNgay_BoNhieuNgay_NhayToiLanGanNhatTrongTuongLai()
    {
        var hen = Now.AddDays(-5);
        var ke = ReminderRules.NextOccurrence(hen, (int)ReminderRules.Repeat.Daily, Now.AddMinutes(1));
        Assert.Equal(Now.AddDays(1), ke);   // không réo bù 5 lần đã lỡ
    }

    [Fact]
    public void LapHangNgay_DanhDauXongTruocGio_VanDoiSangLanSau()
    {
        var hen = Now.AddHours(2);
        Assert.Equal(hen.AddDays(1), ReminderRules.NextOccurrence(hen, (int)ReminderRules.Repeat.Daily, Now));
    }

    [Fact]
    public void LapHangTuan_CongBayNgay()
        => Assert.Equal(Now.AddDays(7), ReminderRules.NextOccurrence(Now, (int)ReminderRules.Repeat.Weekly, Now.AddMinutes(5)));

    [Fact]
    public void MotLan_KhongCoLanSau()
        => Assert.Null(ReminderRules.NextOccurrence(Now, (int)ReminderRules.Repeat.None, Now));

    [Fact]
    public void KetQuaLap_LuonSauThoiDiemHienTai()
    {
        // Ca biên: đúng khít một bước ⇒ phải sang bước kế, không được trả đúng "bây giờ".
        var hen = Now.AddDays(-1);
        var ke = ReminderRules.NextOccurrence(hen, (int)ReminderRules.Repeat.Daily, Now);
        Assert.True(ke > Now);
    }

    [Fact]
    public void Validate_HopLe_KhongLoi()
        => Assert.Empty(ReminderRules.Validate("Ôn CSDL", "flashcards", Now.AddHours(1), 1, null, 0, Now));

    [Fact]
    public void Validate_BatDuocMoiLoi()
    {
        var loi = ReminderRules.Validate(" ", "hack", Now.AddDays(-1), 9, new string('x', 600), ReminderRules.MaxActivePerUser, Now);
        Assert.Equal(6, loi.Count);
    }

    [Fact]
    public void Validate_ChoLuiVaiPhut()
        => Assert.Empty(ReminderRules.Validate("Học", "custom", Now.AddMinutes(-5), 0, null, 0, Now));

    [Theory]
    [InlineData("/quiz/take/1", true)]
    [InlineData("/", true)]
    [InlineData("//evil.com", false)]
    [InlineData("/\\evil.com", false)]
    [InlineData("https://evil.com", false)]
    [InlineData("javascript:alert(1)", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void UrlNoiBo_ChiNhanDuongDanTrongTrang(string? url, bool mongDoi)
        => Assert.Equal(mongDoi, ReminderRules.IsSafeLocalUrl(url));

    [Fact]
    public void ThongBao_DenGio_UuTienCaoNhat_VaSapToiUuTienThap()
    {
        var ds = new[]
        {
            new ReminderRules.ReminderInfo(Guid.NewGuid(), "Ôn thẻ", "/flashcard/review", Now.AddMinutes(-3), 1),
            new ReminderRules.ReminderInfo(Guid.NewGuid(), "Làm quiz", "/quiz/take/x", Now.AddHours(2), 0),
            new ReminderRules.ReminderInfo(Guid.NewGuid(), "Xa", "/", Now.AddHours(10), 0),
        };
        var tb = ReminderRules.ToNotifications(ds, Now, VN);
        Assert.Equal(2, tb.Count);
        Assert.Equal(NotificationRules.Kind.Reminder, tb[0].Kind);
        Assert.Contains("19:57", tb[0].Body);   // giờ hiển thị là giờ VN, không phải UTC

        // Gộp vào chuông: "Đến giờ học" đứng TRÊN cả thẻ đến hạn
        var tatCa = NotificationRules.Build(20, null, false, null, null, Now, VN(Now), tb);
        Assert.Equal(NotificationRules.Kind.Reminder, tatCa[0].Kind);
    }

    [Fact]
    public void ThongBao_IdDoiKhiLichLapDoiSangLanSau()
    {
        var id = Guid.NewGuid();
        var a = ReminderRules.ToNotifications(new[] { new ReminderRules.ReminderInfo(id, "x", "/", Now, 1) }, Now, VN)[0].Id;
        var b = ReminderRules.ToNotifications(new[] { new ReminderRules.ReminderInfo(id, "x", "/", Now.AddDays(1), 1) }, Now.AddDays(1), VN)[0].Id;
        Assert.NotEqual(a, b);   // hôm sau phải hiện chấm đỏ lại dù hôm nay đã đọc
    }

    [Fact]
    public void GioVietNam_DoiDiDoiLai_KhongLech()
    {
        var local = new DateTime(2026, 9, 11, 20, 0, 0);
        var utc = VietnamTime.ToUtc(local);
        Assert.Equal(new DateTime(2026, 9, 11, 13, 0, 0), utc);
        Assert.Equal(local, VietnamTime.FromUtc(utc));
    }
}
