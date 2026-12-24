using Zenith.Application.Common;
using Zenith.Application.Features.Dashboard;
using Xunit;

namespace Zenith.Application.Tests;

/// <summary>🆕 (2026-12-24, đợt 61) Công tắc nhóm mục phụ và phần Tổng quan đi theo công tắc đó.</summary>
public class Dot61Tests
{
    [Theory]
    [InlineData(null, false)]      // thiếu khoá ⇒ ẩn: quên đặt biến trên Render thì vẫn ra đúng bản gọn
    [InlineData("", false)]
    [InlineData("false", false)]
    [InlineData("linh tinh", false)]
    [InlineData("true", true)]
    [InlineData("True", true)]
    public void MucPhu_ChiBat_KhiGhiRoTrue(string? giaTri, bool kyVong)
        => Assert.Equal(kyVong, FeatureFlags.FromConfig(null, giaTri).Extras);

    [Fact]
    public void HaiCongTac_DocLapNhau()
    {
        Assert.Equal(new FeatureFlags(true, false), FeatureFlags.FromConfig("true", "false"));
        Assert.Equal(new FeatureFlags(false, true), FeatureFlags.FromConfig("false", "true"));
        Assert.Equal("Features:Extras", FeatureFlags.ExtrasKey);
    }

    private static TodaySession.Input Vao(bool mucPhu) => new(
        TotalDocuments: 2, ReadyDocuments: 2, HasAskedAi: true, TotalAttempts: 5, DueCards: 0,
        WeakTopic: "Đệ quy", WeakPercent: 40, WeakIsDim: true, WeakDaysSince: 0,
        HasDailyChallenge: false, DailyChallengeUrl: null,
        ReminderDue: true, ReminderTitle: "Ôn chương 2", ReminderUrl: "/reminder",
        LatestReadyDocumentId: Guid.NewGuid(), LatestReadyDocumentTitle: "Giáo trình",
        IncludeExtras: mucPhu);

    [Fact]
    public void ViecHomNay_MucPhuTat_KhongDanSangTrangDaAn()
    {
        var kq = TodaySession.Build(Vao(mucPhu: false));
        Assert.NotEmpty(kq.Steps);
        Assert.DoesNotContain(kq.Steps, b => b.Url.StartsWith("/reminder", StringComparison.Ordinal));
        Assert.DoesNotContain(kq.Steps, b => b.Url.StartsWith("/tutor?", StringComparison.Ordinal));
        // Chủ đề yếu không được biến mất theo Gia sư: nó dẫn về trang Điểm yếu, nơi mở ca chữa.
        var yeu = Assert.Single(kq.Steps, b => b.Kind == TodaySession.StepKind.WeakTopic);
        Assert.Equal("/analysis", yeu.Url);
        Assert.Contains("Đệ quy", yeu.Title);
    }

    [Fact]
    public void ViecHomNay_MucPhuBat_NhuCu()
    {
        var kq = TodaySession.Build(Vao(mucPhu: true));
        Assert.Contains(kq.Steps, b => b.Url.StartsWith("/reminder", StringComparison.Ordinal));
        Assert.Contains(kq.Steps, b => b.Url.StartsWith("/tutor?topic=", StringComparison.Ordinal));
    }
}
