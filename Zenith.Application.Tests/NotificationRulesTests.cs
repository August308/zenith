using Xunit;
using Zenith.Application.Features.Notifications;
using static Zenith.Application.Features.Notifications.NotificationRules;

namespace Zenith.Application.Tests;

/// <summary>
/// 🆕 (2026-09-11, đợt 9) Test cho luật chuông thông báo. Trọng tâm là Id: sai Id thì chấm đỏ
/// hoặc không bao giờ tắt, hoặc tắt vĩnh viễn — cả hai đều không thấy được khi đọc mã.
/// </summary>
public class NotificationRulesTests
{
    private static readonly DateTime Now = new(2026, 9, 11, 5, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime HomNay = new(2026, 9, 11, 12, 0, 0);

    [Fact]
    public void KhongCoGi_TraDanhSachRong()
        => Assert.Empty(Build(0, null, false, null, null, Now, HomNay));

    [Fact]
    public void IdTheDenHan_DoiTheoNgayVaSoThe()
    {
        var a = Build(20, null, false, null, null, Now, HomNay).Single().Id;
        var b = Build(21, null, false, null, null, Now, HomNay).Single().Id;
        var c = Build(20, null, false, null, null, Now, HomNay.AddDays(1)).Single().Id;
        var a2 = Build(20, null, false, null, null, Now.AddHours(1), HomNay).Single().Id;

        Assert.NotEqual(a, b);   // thêm thẻ đến hạn ⇒ báo lại
        Assert.NotEqual(a, c);   // sang ngày mới ⇒ báo lại
        Assert.Equal(a, a2);     // cùng ngày, cùng số ⇒ đã đọc thì im
    }

    [Fact]
    public void ThuThachDaLam_KhongBao()
    {
        var id = Guid.NewGuid();
        Assert.Empty(Build(0, id, true, null, null, Now, HomNay));
        Assert.Equal(Kind.Challenge, Build(0, id, false, null, null, Now, HomNay).Single().Kind);
    }

    [Fact]
    public void QuizThuThach_KhongBaoTrungHaiLan()
    {
        var id = Guid.NewGuid();
        var quiz = new[] { new QuizInfo(id, "Thử thách", Now, false) };
        var ra = Build(0, id, false, null, quiz, Now, HomNay);
        Assert.Single(ra);
        Assert.Equal(Kind.Challenge, ra[0].Kind);
    }

    [Fact]
    public void TaiLieuLoi_UuTienHonTaiLieuSanSang_VaNeuLyDo()
    {
        var docs = new[]
        {
            new DocInfo(Guid.NewGuid(), "rgr", StatusReady, null, Now.AddHours(-1)),
            new DocInfo(Guid.NewGuid(), "Sample", StatusFailed, "PDF chỉ chứa ảnh", Now.AddDays(-3)),
        };
        var ra = Build(0, null, false, docs, null, Now, HomNay);
        Assert.Equal(Kind.DocFailed, ra[0].Kind);
        Assert.Contains("PDF chỉ chứa ảnh", ra[0].Body);
        Assert.Equal(Kind.DocReady, ra[1].Kind);
    }

    [Fact]
    public void TaiLieuSanSangQuaLau_KhongBao()
    {
        var docs = new[] { new DocInfo(Guid.NewGuid(), "rgr", StatusReady, null, Now - ReadyWindow - TimeSpan.FromMinutes(1)) };
        Assert.Empty(Build(0, null, false, docs, null, Now, HomNay));
    }

    [Fact]
    public void QuizChuaLam_ChiBaoTrongCuaSo_VaBoQuaQuizDaLam()
    {
        var quizzes = new[]
        {
            new QuizInfo(Guid.NewGuid(), "moi", Now.AddDays(-1), false),
            new QuizInfo(Guid.NewGuid(), "cu", Now - UntriedQuizWindow - TimeSpan.FromDays(1), false),
            new QuizInfo(Guid.NewGuid(), "da lam", Now.AddDays(-1), true),
        };
        var ra = Build(0, null, false, null, quizzes, Now, HomNay);
        Assert.Single(ra);
        Assert.Contains("moi", ra[0].Title);
    }

    [Fact]
    public void KhongVuotQuaMaxItems()
    {
        var docs = Enumerable.Range(0, 20)
            .Select(i => new DocInfo(Guid.NewGuid(), "d" + i, StatusFailed, null, Now)).ToList();
        Assert.Equal(MaxItems, Build(5, null, false, docs, null, Now, HomNay).Count);
    }
}
