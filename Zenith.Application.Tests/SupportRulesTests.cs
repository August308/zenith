using Xunit;
using Zenith.Application.Features.Support;
using S = Zenith.Application.Features.Support.SupportRules.Status;

namespace Zenith.Application.Tests;

/// <summary>🆕 (2026-09-12, đợt 10) Hộp thư hỗ trợ / góp ý.</summary>
public class SupportRulesTests
{
    [Theory]
    [InlineData(S.New, true, S.InProgress)]     // Admin nhận thư mới
    [InlineData(S.InProgress, true, S.InProgress)]
    [InlineData(S.Done, true, S.Done)]          // Admin nhắn thêm không tự mở lại
    [InlineData(S.Done, false, S.New)]          // sinh viên nhắn tiếp ⇒ mở lại
    [InlineData(S.New, false, S.New)]
    [InlineData(S.InProgress, false, S.InProgress)]
    public void TrangThai_SauTinNhan(S hienTai, bool tuAdmin, S mongDoi)
        => Assert.Equal(mongDoi, SupportRules.NextStatusOnMessage(hienTai, tuAdmin));

    [Fact] public void ThuMoi_ThieuTieuDe_BaoLoi() => Assert.Single(SupportRules.Validate("", "Xin chào", true));
    [Fact] public void TraLoi_KhongCanTieuDe() => Assert.Empty(SupportRules.Validate(null, "Ok", false));
    [Fact] public void TinQuaDai_BaoLoi() => Assert.Single(SupportRules.Validate(null, new string('x', SupportRules.MaxBody + 1), false));

    [Fact]
    public void ChuongThongBao_IdDoiKhiCoTinMoi_VaDuongDanDungPhia()
    {
        var id = Guid.NewGuid(); var t = new DateTime(2026, 9, 12, 1, 0, 0, DateTimeKind.Utc);
        var a = SupportRules.UnreadToNotifications(new[] { new SupportRules.ThreadInfo(id, "Lỗi PDF", 0, t) }, false)[0];
        var b = SupportRules.UnreadToNotifications(new[] { new SupportRules.ThreadInfo(id, "Lỗi PDF", 0, t.AddMinutes(5)) }, true)[0];
        Assert.NotEqual(a.Id, b.Id);
        Assert.StartsWith("/support/thread/", a.Url);
        Assert.StartsWith("/admin/support/", b.Url);
    }

    [Fact] public void NhanLoai() { Assert.Equal("Góp ý", SupportRules.KindLabel(1)); Assert.Equal("Hỗ trợ", SupportRules.KindLabel(0)); }
}
