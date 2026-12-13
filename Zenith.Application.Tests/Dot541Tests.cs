using Xunit;
using Zenith.Application.Features.Notifications;
using Zenith.Application.Features.Quizzes;

namespace Zenith.Application.Tests;

/// <summary>
/// 🆕 (2026-12-13, đợt 54.1) Luật chung "bài thử thách có hiện trong danh sách không" và luật chuông "quiz chưa làm".
/// Đợt 54 chỉ lọc bài thử thách ở trang /quiz; bản rà đợt 54.1 tìm ra chuông, con số đếm, ô tìm kiếm và bốn bộ chọn vẫn
/// đọc danh sách đầy đủ. Các test ở đây giữ phần THUẦN của luật; phần nối vào từng màn hình nằm ở HoiQuyDot541Tests.
/// </summary>
public class Dot541Tests
{
    private static readonly DateTime Now = new(2026, 12, 13, 3, 0, 0, DateTimeKind.Utc);   // 10:00 giờ Việt Nam

    // ── Nhận diện bài thử thách ─────────────────────────────────────────────────────────────────

    [Fact]
    public void IsChallengeTitle_NhanDungTieuDeDoJobSinh()
    {
        // BuildTitle là nơi DUY NHẤT tạo tiêu đề thử thách — luật nhận diện phải khớp nó với mọi ngày.
        Assert.True(DailyChallengeRules.IsChallengeTitle(DailyChallengeRules.BuildTitle(new DateTime(2026, 12, 1))));
        Assert.True(DailyChallengeRules.IsChallengeTitle(DailyChallengeRules.BuildTitle(new DateTime(2027, 1, 31))));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Chương 3 — Thử thách ngày")]          // có chữ nhưng không đứng đầu
    [InlineData("Thử thách ngày 12/12")]               // thiếu emoji: người dùng tự đặt tên, không phải bài của job
    [InlineData("🎯 thử thách ngày 12/12")]            // khác hoa thường: so Ordinal
    public void IsChallengeTitle_KhongNhanNhamQuizThuong(string? tieuDe)
        => Assert.False(DailyChallengeRules.IsChallengeTitle(tieuDe));

    [Fact]
    public void HiddenFromLists_ChiAnKhiNhomGameTat_VaChiAnBaiThuThach()
    {
        var thuThach = DailyChallengeRules.BuildTitle(new DateTime(2026, 12, 12));
        Assert.True(DailyChallengeRules.HiddenFromLists(gamificationOn: false, thuThach));
        Assert.False(DailyChallengeRules.HiddenFromLists(gamificationOn: true, thuThach));       // bật: hiện như mọi quiz
        Assert.False(DailyChallengeRules.HiddenFromLists(gamificationOn: false, "Quiz chương 2")); // quiz thật không bao giờ ẩn
        Assert.False(DailyChallengeRules.HiddenFromLists(gamificationOn: false, null));
    }

    // ── Chuông: "quiz chưa làm" ─────────────────────────────────────────────────────────────────

    private static NotificationRules.QuizInfo Quiz(string tieuDe, int gioTruoc, bool daLam = false)
        => new(Guid.NewGuid(), tieuDe, Now.AddHours(-gioTruoc), daLam);

    [Fact]
    public void Chuong_KhongNhacThuThachNgayCu_DuKhongCoThuThachHomNay()
    {
        // challengeQuizId = null: đúng trạng thái khi nhóm game tắt, hoặc khi job sáng nay chưa chạy.
        var quizThat = Quiz("Quiz chương 2", 30);
        var ds = new[] { Quiz(DailyChallengeRules.BuildTitle(new DateTime(2026, 12, 12)), 26), Quiz(DailyChallengeRules.BuildTitle(new DateTime(2026, 12, 11)), 50), quizThat };

        var tb = NotificationRules.Build(0, null, false, null, ds, Now, Now.AddHours(7));

        var chuaLam = Assert.Single(tb, i => i.Kind == NotificationRules.Kind.QuizUntried);
        Assert.Equal($"quiz:{quizThat.Id}", chuaLam.Id);
    }

    [Fact]
    public void Chuong_ThuThachHomNay_VanCoMucRieng_NhungThuThachHomQuaThiKhong()
    {
        // Bật nhóm game: bài HÔM NAY có mục "Thử thách hôm nay đang chờ"; bài HÔM QUA (hết hiệu lực) trước đợt 54.1 lại hiện
        // thêm thành "quiz chưa làm".
        var homNay = Quiz(DailyChallengeRules.BuildTitle(new DateTime(2026, 12, 13)), 2);
        var homQua = Quiz(DailyChallengeRules.BuildTitle(new DateTime(2026, 12, 12)), 26);

        var tb = NotificationRules.Build(0, homNay.Id, false, null, new[] { homNay, homQua }, Now, Now.AddHours(7));

        Assert.Single(tb, i => i.Kind == NotificationRules.Kind.Challenge);
        Assert.DoesNotContain(tb, i => i.Kind == NotificationRules.Kind.QuizUntried);
    }
}
