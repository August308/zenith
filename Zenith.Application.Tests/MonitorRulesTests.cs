using Xunit;
using Zenith.Application.Common.DTOs.Analysis;
using Zenith.Application.Features.Admin;
using Zenith.Application.Features.Notifications;

namespace Zenith.Application.Tests;

/// <summary>🆕 (2026-09-12, đợt 10) Bảng giám sát + cảnh báo của Admin.</summary>
public class MonitorRulesTests
{
    private static readonly DateTime Now = new(2026, 9, 12, 5, 0, 0, DateTimeKind.Utc);

    [Theory]
    [InlineData(0, MonitorRules.Attendance.Active)]
    [InlineData(48, MonitorRules.Attendance.Active)]      // đúng 2 ngày vẫn là đang học
    [InlineData(49, MonitorRules.Attendance.Slipping)]
    [InlineData(168, MonitorRules.Attendance.Slipping)]   // đúng 7 ngày
    [InlineData(169, MonitorRules.Attendance.Absent)]
    public void ChuyenCan_TheoSoGioVang(int gio, MonitorRules.Attendance mongDoi)
        => Assert.Equal(mongDoi, MonitorRules.AttendanceOf(Now.AddHours(-gio), Now));

    [Fact] public void ChuaTungHoatDong_LaVang() => Assert.Equal(MonitorRules.Attendance.Absent, MonitorRules.AttendanceOf(null, Now));

    // 🔧 (2026-09-28, đợt 18) VIẾT LẠI theo luật của dự án: kết luận "yếu" dùng CẬN TRÊN +
    // IsConfident, không dùng tỉ lệ thô.
    //
    // Bản test cũ đặt AccuracyPercent/TotalQuestions và kỳ vọng lọc theo hai trường đó. Nó XANH,
    // nhưng chốt cứng đúng hành vi sai: một sinh viên trả lời 2 câu Đúng/Sai và sai cả hai sẽ bị
    // bảng giám sát xếp yếu nhất lớp, trong khi trang Phân tích của em ấy hiện "Chưa rõ".
    //
    // Vì test cũ xanh nên nếu ai vá MonitorRules trước mà không sửa test, test sẽ đỏ và bản vá
    // đúng trông như đang làm hỏng mọi thứ. Hai chỗ phải sửa cùng lúc.

    [Fact]
    public void ChuDeYeu_ChiKetLuanKhiDuChungCu_SapYeuNhatTruoc()
    {
        var r = new WeaknessReportDto { TopicStats = new()
        {
            new TopicStatDto { Topic = "A", IsConfident = true,  UpperBound = 60, TotalQuestions = 5 },
            new TopicStatDto { Topic = "B", IsConfident = false, UpperBound = 30, TotalQuestions = 1 },   // chứng cứ mỏng ⇒ bỏ
            new TopicStatDto { Topic = "C", IsConfident = true,  UpperBound = 20, TotalQuestions = 4 },
            new TopicStatDto { Topic = "D", IsConfident = true,  UpperBound = 90, TotalQuestions = 9 },   // tốt ⇒ bỏ
        }};
        Assert.Equal(new[] { "C", "A" }, MonitorRules.WeakTopics(r).Select(t => t.Topic));
    }

    [Fact]
    public void ChuDeYeu_HaiCauSaiCaHai_KHONG_BiGoiLaYeu()
    {
        // Ca thật mà bản cũ kết luận sai: tỉ lệ thô 0%, nhưng chứng cứ chưa đủ để nói gì.
        // Đây là chỗ giảng viên từng gửi cảnh báo oan cho người mới trả lời hai câu.
        var r = new WeaknessReportDto { TopicStats = new()
        {
            new TopicStatDto
            {
                Topic = "Khoá ngoại",
                AccuracyPercent = 0,      // thô: 0/2
                AdjustedPercent = 0,
                UpperBound = 65,          // cận trên vẫn dưới 70…
                IsConfident = false,      // …nhưng chứng cứ chưa đủ ⇒ không kết luận
                TotalQuestions = 2
            }
        }};

        Assert.Empty(MonitorRules.WeakTopics(r));
    }

    [Fact]
    public void DiemTrungBinh_LayDiemCaoNhatMoiNguoi()
    {
        var a = Guid.NewGuid(); var b = Guid.NewGuid();
        // a làm 3 lần (40, 50, 100), b làm 1 lần (60) ⇒ (100 + 60) / 2 = 80, không phải (40+50+100+60)/4
        Assert.Equal((double?)80, MonitorRules.AverageBestScore(new[] { (a, 40), (a, 50), (a, 100), (b, 60) }));
    }

    [Fact] public void DiemTrungBinh_ChuaAiLam_LaNull() => Assert.Null(MonitorRules.AverageBestScore(Array.Empty<(Guid, int)>()));

    [Theory]
    [InlineData("https://lua-dao.com")]
    [InlineData("//lua-dao.com")]
    public void CanhBao_LienKetNgoai_BiChan(string url)
        => Assert.Single(MonitorRules.ValidateAlert("Làm lại quiz", "Bạn sai nhiều câu", url));

    [Fact] public void CanhBao_HopLe() => Assert.Empty(MonitorRules.ValidateAlert("Làm lại", "Chương 3", "/quiz/take/1"));
    [Fact] public void CanhBao_Trong_BaoHaiLoi() => Assert.Equal(2, MonitorRules.ValidateAlert("", " ", null).Count);

    [Fact]
    public void CanhBaoChuaDoc_DungDauChuong_KeCaTrenDenGioHoc()
    {
        var canhBao = MonitorRules.AlertsToNotifications(new[]
        {
            new MonitorRules.AlertInfo(Guid.NewGuid(), "Làm lại quiz 2", "Sai 7/10 câu", "/quiz/take/x", Now.AddHours(-1), false),
            new MonitorRules.AlertInfo(Guid.NewGuid(), "Cũ", "Quá 7 ngày", null, Now.AddDays(-8), false),
        }, Now);
        Assert.Single(canhBao);   // cái quá 7 ngày bị bỏ
        var nhacLich = new NotificationRules.Item("remind:x", NotificationRules.Kind.Reminder, "⏰", "t", "b", "/", Now, -1);
        var tatCa = NotificationRules.Build(3, null, false, null, null, Now, Now.AddHours(7), canhBao.Append(nhacLich).ToList());
        Assert.Equal(NotificationRules.Kind.AdminAlert, tatCa[0].Kind);
    }

    [Fact]
    public void CanhBao_LienKetHong_TroVeTrangKhoaHoc()
        => Assert.Equal("/course", MonitorRules.AlertsToNotifications(new[] { new MonitorRules.AlertInfo(Guid.NewGuid(), "t", "b", "javascript:x", Now, false) }, Now)[0].Url);
}
